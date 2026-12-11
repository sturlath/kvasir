using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Kvasir.Integrations;

/// <summary>
/// Reads issues, pull requests and files from GitHub over its REST API. It only ever sends GET
/// requests, and only to <c>https://api.github.com</c>. A request is built from parts of a link
/// that <see cref="GitHubLinks"/> checked, never from the link itself, and a link in an answer is
/// never requested.
/// </summary>
/// <param name="http">A client built on <see cref="IntegrationHttp.CreateHandler"/>, which never follows redirects.</param>
public sealed class GitHubClient(HttpClient http) : IGitHubClient
{
    /// <summary>The one host requests go to.</summary>
    public const string ApiHost = "api.github.com";

    internal const int MaxComments = 30;

    private const int MaxTokenLength = 255;

    private static readonly ProviderProfile Profile = new(
        Name: "GitHub",
        HostSuffix: ApiHost,
        NotSetUpMessage: "GitHub isn't connected yet. Open Settings and enter a GitHub token.",
        BadSiteMessage: "Kvasir only reads from github.com.",
        UnauthorizedMessage: "GitHub didn't accept the token. Create a new one on github.com under Settings → Developer settings → Personal access tokens, and enter it in Settings.")
    {
        RedirectMessage = "GitHub says that has moved, for example because the repository was renamed. Open it on github.com and paste the link from there.",
    };

    // GitHub refuses a request without a user agent, and asks callers to name the API version.
    private static readonly IReadOnlyList<KeyValuePair<string, string>> Headers =
    [
        new("User-Agent", "Kvasir"),
        new("X-GitHub-Api-Version", "2022-11-28"),
    ];

    private readonly HttpClient _http = http ?? throw new ArgumentNullException(nameof(http));

    /// <summary>How long one request may take. Shortened in tests.</summary>
    internal TimeSpan RequestTimeout { get; set; } = ProviderHttp.DefaultTimeout;

    /// <inheritdoc />
    public async Task<GitHubUser> GetCurrentUserAsync(GitHubCredential credential, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        using var document = await GetAsync(target, "/user", null, cancellationToken).ConfigureAwait(false);
        return Json.String(document.RootElement, "login") is { Length: > 0 } login
            ? new GitHubUser(login)
            : throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
    }

    /// <inheritdoc />
    public async Task<GitHubIssue> GetIssueAsync(GitHubCredential credential, string owner, string repository, int number, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        var repo = Repo(owner, repository);
        if (number <= 0)
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That doesn't look like an issue or pull request number.");
        }

        var n = number.ToString(CultureInfo.InvariantCulture);
        using var document = await GetAsync(
            target,
            $"{repo}/issues/{n}",
            $"GitHub couldn't find #{n} in {owner}/{repository}. Check the link, and that your token can see the repository.",
            cancellationToken).ConfigureAwait(false);

        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || Json.String(root, "title") is not { } title)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        var isPull = Json.TryObject(root, "pull_request", out _);
        var comments = new List<string>();
        if (root.TryGetProperty("comments", out var count) && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out var commentCount) && commentCount > 0)
        {
            using var list = await GetAsync(target, $"{repo}/issues/{n}/comments?per_page={MaxComments}", null, cancellationToken).ConfigureAwait(false);
            if (list.RootElement.ValueKind == JsonValueKind.Array)
            {
                comments.AddRange(list.RootElement.EnumerateArray()
                    .Select(c => Json.String(c, "body"))
                    .Where(b => !string.IsNullOrWhiteSpace(b))
                    .Take(MaxComments)
                    .Select(b => b!.Trim()));
            }
        }

        var link = new GitHubLink(isPull ? GitHubLinkKind.PullRequest : GitHubLinkKind.Issue, owner, repository, number);
        return new GitHubIssue(
            owner,
            repository,
            number,
            isPull,
            title.Trim(),
            Json.String(root, "state") ?? string.Empty,
            Json.String(root, "body")?.Trim() ?? string.Empty,
            comments,
            GitHubLinks.LinkFor(link));
    }

    /// <inheritdoc />
    public async Task<GitHubFile> GetReadmeAsync(GitHubCredential credential, string owner, string repository, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        using var document = await GetAsync(
            target,
            $"{Repo(owner, repository)}/readme",
            $"GitHub found no README in {owner}/{repository}, or your token can't see the repository.",
            cancellationToken).ConfigureAwait(false);
        return ReadFile(document.RootElement, owner, repository, gitRef: null);
    }

    /// <inheritdoc />
    public async Task<GitHubFile> GetFileAsync(GitHubCredential credential, string owner, string repository, string gitRef, string path, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        if (string.IsNullOrEmpty(path))
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That link is to a folder, not a file.");
        }

        using var document = await GetAsync(
            target,
            Contents(owner, repository, gitRef, path),
            $"GitHub couldn't find {path} in {owner}/{repository}. Check the link, and that your token can see the repository.",
            cancellationToken).ConfigureAwait(false);
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That link is to a folder, not a file.");
        }

        return ReadFile(document.RootElement, owner, repository, gitRef);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GitHubFolderEntry>> ListFolderAsync(GitHubCredential credential, string owner, string repository, string gitRef, string path, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        using var document = await GetAsync(
            target,
            Contents(owner, repository, gitRef, path),
            $"GitHub couldn't find that folder in {owner}/{repository}. Check the link, and that your token can see the repository.",
            cancellationToken).ConfigureAwait(false);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That link is to a file, not a folder.");
        }

        var entries = new List<GitHubFolderEntry>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (Json.String(item, "type") == "file"
                && Json.String(item, "name") is { Length: > 0 } name
                && Json.String(item, "path") is { } itemPath
                && GitHubLinks.IsPath(itemPath))
            {
                var size = item.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt64() : 0;
                entries.Add(new GitHubFolderEntry(name, itemPath, size));
            }
        }

        return entries;
    }

    private static GitHubFile ReadFile(JsonElement root, string owner, string repository, string? gitRef)
    {
        if (root.ValueKind != JsonValueKind.Object || Json.String(root, "path") is not { } path || !GitHubLinks.IsPath(path))
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        if (Json.String(root, "type") is { } type && type != "file")
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That link isn't to a file Kvasir can read.");
        }

        // The ref of a README is the default branch, which GitHub's own link names; without it the link points at the repository.
        var link = gitRef is null
            ? GitHubLinks.LinkFor(new GitHubLink(GitHubLinkKind.Repository, owner, repository))
            : GitHubLinks.LinkFor(new GitHubLink(GitHubLinkKind.File, owner, repository, Ref: gitRef, Path: path));

        var encoded = Json.String(root, "content");
        if (Json.String(root, "encoding") != "base64" || string.IsNullOrEmpty(encoded))
        {
            // GitHub leaves the text out of a file between 1 and 100 MB.
            return new GitHubFile(path, string.Empty, TooLarge: true, link);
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
            ? throw new IntegrationException(IntegrationFailure.Failed, $"{path} isn't a text file, so Kvasir can't read it.")
            : new GitHubFile(path, text, TooLarge: false, link);
    }

    private static string Repo(string owner, string repository)
    {
        if (!GitHubLinks.IsOwner(owner) || !GitHubLinks.IsRepository(repository))
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That isn't a GitHub repository Kvasir can read.");
        }

        return $"/repos/{owner}/{repository}";
    }

    private static string Contents(string owner, string repository, string gitRef, string path)
    {
        if (!GitHubLinks.IsRef(gitRef) || !GitHubLinks.IsPath(path))
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That isn't a place in a GitHub repository Kvasir can read.");
        }

        var escaped = RepositoryText.Escape(path);
        return $"{Repo(owner, repository)}/contents/{escaped}?ref={Uri.EscapeDataString(gitRef)}";
    }

    private static Target Resolve(GitHubCredential credential)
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
                "The GitHub token doesn't look right. Copy it again from github.com and enter it in Settings.");
        }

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
            Accept = "application/vnd.github+json",
            Headers = Headers,
        };

        var document = await ProviderHttp.SendAsync(_http, Profile, call, RequestTimeout, cancellationToken).ConfigureAwait(false);
        return document ?? throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
    }

    private sealed record Target(AuthenticationHeaderValue Authorization, IReadOnlyList<string> Secrets);
}
