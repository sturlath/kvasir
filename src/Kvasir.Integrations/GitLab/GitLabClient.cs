using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Kvasir.Integrations;

/// <summary>
/// Reads issues, merge requests and files from GitLab over its REST API (v4). It only ever sends
/// GET requests, and only to <c>https://gitlab.com/api/v4</c>. A request is built from parts of a
/// link that <see cref="GitLabLinks"/> checked, never from the link itself, and a link in an answer
/// is never requested.
/// </summary>
/// <param name="http">A client built on <see cref="IntegrationHttp.CreateHandler"/>, which never follows redirects.</param>
public sealed class GitLabClient(HttpClient http) : IGitLabClient
{
    /// <summary>The one host requests go to.</summary>
    public const string ApiHost = GitLabLinks.Site;

    internal const int MaxComments = 30;

    internal const int MaxFolderEntries = 100;

    private const string Api = "/api/v4";

    private const int MaxTokenLength = 255;

    // The names a README at the top of a project can have, the most likely first.
    private static readonly string[] ReadmeNames = ["README.md", "README.markdown", "README.txt", "README"];

    private static readonly ProviderProfile Profile = new(
        Name: "GitLab",
        HostSuffix: ApiHost,
        NotSetUpMessage: "GitLab isn't connected yet. Open Settings and enter a GitLab token.",
        BadSiteMessage: "Kvasir only reads from gitlab.com.",
        UnauthorizedMessage: "GitLab didn't accept the token. Create a new one on gitlab.com under Edit profile → Access tokens, with the read_api scope, and enter it in Settings.")
    {
        RedirectMessage = "GitLab says that has moved, for example because the project was renamed. Open it on gitlab.com and paste the link from there.",
    };

    private static readonly IReadOnlyList<KeyValuePair<string, string>> Headers =
    [
        new("User-Agent", "Kvasir"),
    ];

    private readonly HttpClient _http = http ?? throw new ArgumentNullException(nameof(http));

    /// <summary>How long one request may take. Shortened in tests.</summary>
    internal TimeSpan RequestTimeout { get; set; } = ProviderHttp.DefaultTimeout;

    /// <inheritdoc />
    public async Task<GitLabUser> GetCurrentUserAsync(GitLabCredential credential, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        using var document = await GetAsync(target, $"{Api}/user", null, cancellationToken).ConfigureAwait(false);
        return Json.String(document.RootElement, "username") is { Length: > 0 } username
            ? new GitLabUser(username)
            : throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
    }

    /// <inheritdoc />
    public async Task<GitLabIssue> GetIssueAsync(GitLabCredential credential, string project, int number, bool mergeRequest, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        var path = Project(project);
        if (number <= 0)
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That doesn't look like an issue or merge request number.");
        }

        var n = number.ToString(CultureInfo.InvariantCulture);
        var item = $"{path}/{(mergeRequest ? "merge_requests" : "issues")}/{n}";
        var reference = $"{project}{(mergeRequest ? "!" : "#")}{n}";
        using var document = await GetAsync(
            target,
            item,
            $"GitLab couldn't find {reference}. Check the link, and that your token can see the project.",
            cancellationToken).ConfigureAwait(false);

        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Json.String(root, "title") is not { } title)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        var comments = new List<string>();
        if (root.TryGetProperty("user_notes_count", out var count) && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out var noteCount) && noteCount > 0)
        {
            using var list = await GetAsync(target, $"{item}/notes?sort=asc&order_by=created_at&per_page={MaxComments}", null, cancellationToken).ConfigureAwait(false);
            if (list.RootElement.ValueKind == JsonValueKind.Array)
            {
                // A system note is GitLab's own record ("changed the label"), not something a person wrote.
                comments.AddRange(list.RootElement.EnumerateArray()
                    .Where(c => c.ValueKind == JsonValueKind.Object && !(c.TryGetProperty("system", out var system) && system.ValueKind == JsonValueKind.True))
                    .Select(c => Json.String(c, "body"))
                    .Where(b => !string.IsNullOrWhiteSpace(b))
                    .Take(MaxComments)
                    .Select(b => b!.Trim()));
            }
        }

        var link = new GitLabLink(mergeRequest ? GitLabLinkKind.MergeRequest : GitLabLinkKind.Issue, project, number);
        return new GitLabIssue(
            project,
            number,
            mergeRequest,
            title.Trim(),
            Json.String(root, "state") ?? string.Empty,
            Json.String(root, "description")?.Trim() ?? string.Empty,
            comments,
            GitLabLinks.LinkFor(link));
    }

    /// <inheritdoc />
    public async Task<GitLabFile> GetReadmeAsync(GitLabCredential credential, string project, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        var noReadme = $"GitLab found no README in {project}, or your token can't see the project.";
        string branch;
        using (var document = await GetAsync(target, Project(project), noReadme, cancellationToken).ConfigureAwait(false))
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
            }

            branch = Json.String(document.RootElement, "default_branch") is { } b && IsRefName(b)
                ? b
                : throw new IntegrationException(IntegrationFailure.NotFound, noReadme);
        }

        // The first page of the top folder finds a README however its name is written. A project
        // with more files at the top than one page holds is asked for each usual name in turn.
        var (files, full) = await ListAsync(target, project, branch, "", noReadme, cancellationToken).ConfigureAwait(false);
        var listed = ReadmeNames
            .Select(name => files.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(f => f is not null);
        GitLabFile? file = null;
        if (listed is not null)
        {
            file = await ReadFileAsync(target, project, branch, listed.Path, cancellationToken).ConfigureAwait(false);
        }
        else if (full)
        {
            foreach (var name in ReadmeNames)
            {
                try
                {
                    file = await ReadFileAsync(target, project, branch, name, cancellationToken).ConfigureAwait(false);
                    break;
                }
                catch (IntegrationException ex) when (ex.Failure == IntegrationFailure.NotFound)
                {
                    // Not under this name; try the next.
                }
            }
        }

        if (file is null)
        {
            throw new IntegrationException(IntegrationFailure.NotFound, noReadme);
        }

        // The README stands for the project, so its link is the project's.
        return file with { Url = GitLabLinks.LinkFor(new GitLabLink(GitLabLinkKind.Project, project)) };
    }

    /// <inheritdoc />
    public Task<GitLabFile> GetFileAsync(GitLabCredential credential, string project, string gitRef, string path, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        if (string.IsNullOrEmpty(path))
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That link is to a folder, not a file.");
        }

        return ReadFileAsync(target, project, gitRef, path, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GitLabFolderEntry>> ListFolderAsync(GitLabCredential credential, string project, string gitRef, string path, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        return (await ListAsync(
            target,
            project,
            gitRef,
            path,
            $"GitLab couldn't find that folder in {project}. Check the link, and that your token can see the project.",
            cancellationToken).ConfigureAwait(false)).Files;
    }

    private async Task<GitLabFile> ReadFileAsync(Target target, string project, string gitRef, string path, CancellationToken cancellationToken)
    {
        if (!IsRefName(gitRef) || !GitLabLinks.IsPath(path) || path.Length == 0)
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That isn't a place in a GitLab project Kvasir can read.");
        }

        using var document = await GetAsync(
            target,
            $"{Project(project)}/repository/files/{Uri.EscapeDataString(path)}?ref={Uri.EscapeDataString(gitRef)}",
            $"GitLab couldn't find {path} in {project}. Check the link, and that your token can see the project.",
            cancellationToken).ConfigureAwait(false);

        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Json.String(root, "file_path") is not { } filePath || !GitLabLinks.IsPath(filePath))
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        var link = GitLabLinks.LinkFor(new GitLabLink(GitLabLinkKind.File, project, Ref: gitRef, Path: filePath));
        var encoded = Json.String(root, "content");
        if (Json.String(root, "encoding") != "base64" || string.IsNullOrEmpty(encoded))
        {
            return new GitLabFile(filePath, string.Empty, TooLarge: true, link);
        }

        string? text;
        try
        {
            text = RepositoryText.DecodeText(encoded);
        }
        catch (FormatException ex)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false, ex);
        }

        return text is null
            ? throw new IntegrationException(IntegrationFailure.Failed, $"{filePath} isn't a text file, so Kvasir can't read it.")
            : new GitLabFile(filePath, text, TooLarge: false, link);
    }

    /// <summary>The files on the first page of a folder, and whether the page was full, so the folder may hold more.</summary>
    private async Task<(IReadOnlyList<GitLabFolderEntry> Files, bool Full)> ListAsync(Target target, string project, string gitRef, string path, string notFound, CancellationToken cancellationToken)
    {
        if (!IsRefName(gitRef) || !GitLabLinks.IsPath(path))
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That isn't a place in a GitLab project Kvasir can read.");
        }

        var where = path.Length == 0 ? "" : $"path={Uri.EscapeDataString(path)}&";
        using var document = await GetAsync(
            target,
            $"{Project(project)}/repository/tree?{where}ref={Uri.EscapeDataString(gitRef)}&per_page={MaxFolderEntries}",
            notFound,
            cancellationToken).ConfigureAwait(false);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        var entries = new List<GitLabFolderEntry>();
        var count = 0;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (Json.String(item, "type") == "blob"
                && Json.String(item, "name") is { Length: > 0 } name
                && Json.String(item, "path") is { Length: > 0 } itemPath
                && GitLabLinks.IsPath(itemPath))
            {
                entries.Add(new GitLabFolderEntry(name, itemPath));
            }

            count++;
        }

        return (entries, count >= MaxFolderEntries);
    }

    /// <summary>
    /// A default branch as GitLab names it. Unlike a branch in a link it may hold '/', as in
    /// <c>release/main</c>; it is escaped whole wherever it goes.
    /// </summary>
    private static bool IsRefName(string name) =>
        name.Length is > 0 and <= 200
        && !name.Contains("..", StringComparison.Ordinal)
        && name.Split('/').All(GitLabLinks.IsRef);

    private static string Project(string project)
    {
        if (!GitLabLinks.IsProject(project))
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That isn't a GitLab project Kvasir can read.");
        }

        // GitLab takes a project by its full path with each '/' escaped.
        return $"{Api}/projects/{Uri.EscapeDataString(project)}";
    }

    private static Target Resolve(GitLabCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        if (string.IsNullOrWhiteSpace(credential.Token))
        {
            throw new IntegrationException(IntegrationFailure.NotConfigured, Profile.NotSetUpMessage);
        }

        var token = credential.Token.Trim();
        if (token.Length > MaxTokenLength || token.Any(c => c <= ' ' || c >= 0x7F))
        {
            throw new IntegrationException(
                IntegrationFailure.NotConfigured,
                "The GitLab token doesn't look right. Copy it again from gitlab.com and enter it in Settings.");
        }

        // GitLab takes a personal access token as a bearer token, like an OAuth token.
        return new Target(new AuthenticationHeaderValue("Bearer", token), [token]);
    }

    private async Task<JsonDocument> GetAsync(Target target, string pathAndQuery, string? notFoundMessage, CancellationToken cancellationToken)
    {
        var call = new ProviderCall(
            HttpMethod.Get,
            ApiHost,
            ProviderHttp.BuildUri(Profile, ApiHost, pathAndQuery),
            target.Authorization,
            target.Secrets)
        {
            NotFoundMessage = notFoundMessage,
            Accept = "application/json",
            Headers = Headers,
        };

        var document = await ProviderHttp.SendAsync(_http, Profile, call, RequestTimeout, cancellationToken).ConfigureAwait(false);
        return document ?? throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
    }

    private sealed record Target(AuthenticationHeaderValue Authorization, IReadOnlyList<string> Secrets);
}
