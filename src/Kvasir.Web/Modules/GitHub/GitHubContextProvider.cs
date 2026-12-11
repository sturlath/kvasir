using System.Globalization;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.GitHub;

/// <summary>
/// Files and conversations on github.com as context: a repository's README, one file, the text
/// files of a folder, or an issue or pull request with its comments. They are read with the user's
/// own token, only when they press Add or Refresh. The pasted link is never requested; the
/// request is built from its checked parts.
/// </summary>
public sealed class GitHubContextProvider(IGitHubClient github, GitHubConnection connection) : ILinkContextProvider
{
    public const string ReadmeKind = "github-readme";
    public const string FileKind = "github-file";
    public const string FolderKind = "github-folder";
    public const string IssueKind = "github-issue";
    public const string PullKind = "github-pull";

    /// <summary>The files of a folder that are read: text that people write, then code.</summary>
    private static readonly string[] TextExtensions = [".md", ".markdown", ".txt"];

    public string Id => GitHubConnection.ModuleId;

    public string Name => "GitHub";

    public string LinkLabel => T["Link to a repository, file, folder, issue or pull request on github.com"];

    public string? ChildrenLabel => null;

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Owns(string kind) => kind is ReadmeKind or FileKind or FolderKind or IssueKind or PullKind;

    public string KindName(string kind) => kind switch
    {
        ReadmeKind => T["GitHub README"],
        FolderKind => T["GitHub folder"],
        IssueKind => T["GitHub issue"],
        PullKind => T["GitHub pull request"],
        _ => T["GitHub file"],
    };

    public bool WithChildren(SourceItem item) => false;

    public async Task<LinkReading> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken)
    {
        if (!GitHubLinks.IsOnSite(link))
        {
            return LinkReading.NotMine;
        }

        if (!GitHubLinks.TryParse(link, out var parsed))
        {
            return new LinkReading(null, T["Kvasir can't read that GitHub link. Paste a link to a repository, a file, a folder, an issue or a pull request."]);
        }

        if ((await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Problem is { } problem)
        {
            return new LinkReading(null, problem);
        }

        return new LinkReading(new LinkTarget(KindOf(parsed.Kind), Reference(parsed), GitHubLinks.Site, GitHubLinks.LinkFor(parsed).ToString()), null);
    }

    public string? ShareLink(SourceItem item, IReadOnlyList<string> knownOrigins)
    {
        ArgumentNullException.ThrowIfNull(item);
        return TryLink(item, out var link) ? GitHubLinks.LinkFor(link).ToString() : null;
    }

    public async Task<FetchOutcome> FetchAsync(
        SourceItem item, IReadOnlyList<string> knownOrigins, int maxDocuments, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!TryLink(item, out var link))
        {
            return FetchOutcome.Failed(T["Kvasir can't read this item from GitHub. Remove it and add it again."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return FetchOutcome.Failed(connected.Problem ?? T["GitHub isn't connected yet."]);
        }

        var limit = Math.Max(Math.Min(ContextLimits.MaxTreePages, maxDocuments), 0);
        if (limit == 0)
        {
            return FetchOutcome.Failed(T["This source has no room for more documents."]);
        }

        try
        {
            return link.Kind switch
            {
                GitHubLinkKind.Issue or GitHubLinkKind.PullRequest => await IssueAsync(credential, link, maxChars, cancellationToken).ConfigureAwait(false),
                GitHubLinkKind.Folder => await FolderAsync(credential, link, limit, maxChars, cancellationToken).ConfigureAwait(false),
                GitHubLinkKind.File => OneFile(await github.GetFileAsync(credential, link.Owner, link.Repository, link.Ref!, link.Path!, cancellationToken).ConfigureAwait(false), maxChars, null),
                _ => OneFile(await github.GetReadmeAsync(credential, link.Owner, link.Repository, cancellationToken).ConfigureAwait(false), maxChars, $"{link.FullName} README"),
            };
        }
        catch (IntegrationException ex)
        {
            return FetchOutcome.Failed(ex.Message);
        }
    }

    private async Task<FetchOutcome> IssueAsync(GitHubCredential credential, GitHubLink link, int maxChars, CancellationToken cancellationToken)
    {
        var issue = await github.GetIssueAsync(credential, link.Owner, link.Repository, link.Number!.Value, cancellationToken).ConfigureAwait(false);
        var number = issue.Number.ToString(CultureInfo.InvariantCulture);
        var heading = $"{(issue.IsPullRequest ? "Pull request" : "Issue")} #{number}: {issue.Title}";
        var parts = new List<string> { issue.State.Length > 0 ? $"{heading}\nState: {issue.State}" : heading };
        if (issue.Body.Length > 0)
        {
            parts.Add(issue.Body);
        }

        for (var i = 0; i < issue.Comments.Count; i++)
        {
            parts.Add($"Comment {(i + 1).ToString(CultureInfo.InvariantCulture)}:\n{issue.Comments[i]}");
        }

        var title = $"#{number} {issue.Title}";
        return new FetchOutcome([Document(title, issue.Url, string.Join("\n\n", parts), maxChars)], title);
    }

    private async Task<FetchOutcome> FolderAsync(GitHubCredential credential, GitHubLink link, int limit, int maxChars, CancellationToken cancellationToken)
    {
        var entries = (await github.ListFolderAsync(credential, link.Owner, link.Repository, link.Ref!, link.Path ?? "", cancellationToken).ConfigureAwait(false))
            .Where(e => TextExtensions.Any(x => e.Name.EndsWith(x, StringComparison.OrdinalIgnoreCase)) || CodeFiles.IsCode(e.Name))
            // Text first: when a folder has more files than Kvasir reads, what people wrote is kept.
            .OrderBy(e => CodeFiles.IsCode(e.Name))
            .ToList();
        var documents = new List<FetchedDocument>();
        foreach (var entry in entries.Take(limit))
        {
            var file = await github.GetFileAsync(credential, link.Owner, link.Repository, link.Ref!, entry.Path, cancellationToken).ConfigureAwait(false);
            if (!file.TooLarge && !string.IsNullOrWhiteSpace(file.Text))
            {
                documents.Add(Document(file.Path, file.Url, file.Text, maxChars));
            }
        }

        if (documents.Count == 0)
        {
            return FetchOutcome.Failed(T["That folder has no Markdown, text or code files Kvasir can read. Link to a file instead, or upload it."]);
        }

        var where = string.IsNullOrEmpty(link.Path) ? link.FullName : $"{link.FullName}/{link.Path}";
        return new FetchOutcome(documents, $"{where} ({link.Ref})", Capped: entries.Count > limit);
    }

    private static FetchOutcome OneFile(GitHubFile file, int maxChars, string? label)
    {
        if (file.TooLarge)
        {
            return FetchOutcome.Failed(T.Format("{0} is too large to read from GitHub. Download it and upload it as a file instead.", file.Path));
        }

        if (string.IsNullOrWhiteSpace(file.Text))
        {
            return FetchOutcome.Failed(T.Format("{0} has no text.", file.Path));
        }

        var title = label ?? file.Path;
        return new FetchOutcome([Document(title, file.Url, file.Text, maxChars)], title);
    }

    private static FetchedDocument Document(string title, Uri url, string text, int maxChars)
    {
        var cut = text.Length > maxChars;
        return new FetchedDocument(title, url.ToString(), cut ? text[..maxChars] : text, cut);
    }

    private static string KindOf(GitHubLinkKind kind) => kind switch
    {
        GitHubLinkKind.Issue => IssueKind,
        GitHubLinkKind.PullRequest => PullKind,
        GitHubLinkKind.File => FileKind,
        GitHubLinkKind.Folder => FolderKind,
        _ => ReadmeKind,
    };

    /// <summary>
    /// What is stored to find the item again, never a link: <c>owner/repository</c>, then
    /// <c>#number</c> for an issue or pull request, or <c>@ref:path</c> for a file or folder.
    /// A ref holds no '@' or ':', so the parts can be told apart.
    /// </summary>
    internal static string Reference(GitHubLink link) => link.Kind switch
    {
        GitHubLinkKind.Issue or GitHubLinkKind.PullRequest => $"{link.FullName}#{link.Number!.Value.ToString(CultureInfo.InvariantCulture)}",
        GitHubLinkKind.File or GitHubLinkKind.Folder => $"{link.FullName}@{link.Ref}:{link.Path}",
        _ => link.FullName,
    };

    /// <summary>Reads a stored item back into checked parts.</summary>
    internal bool TryLink(SourceItem item, out GitHubLink link)
    {
        link = null!;
        if (!Owns(item.Kind))
        {
            return false;
        }

        var reference = item.Reference;
        var slash = reference.IndexOf('/', StringComparison.Ordinal);
        if (slash <= 0)
        {
            return false;
        }

        var owner = reference[..slash];
        var rest = reference[(slash + 1)..];
        GitHubLink? parsed = null;
        switch (item.Kind)
        {
            case ReadmeKind:
                parsed = new GitHubLink(GitHubLinkKind.Repository, owner, rest);
                break;
            case IssueKind or PullKind:
                var hash = rest.IndexOf('#', StringComparison.Ordinal);
                if (hash > 0 && int.TryParse(rest[(hash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
                {
                    parsed = new GitHubLink(item.Kind == IssueKind ? GitHubLinkKind.Issue : GitHubLinkKind.PullRequest, owner, rest[..hash], number);
                }

                break;
            default:
                var at = rest.IndexOf('@', StringComparison.Ordinal);
                var colon = at < 0 ? -1 : rest.IndexOf(':', at);
                if (at > 0 && colon > at)
                {
                    var kind = item.Kind == FolderKind ? GitHubLinkKind.Folder : GitHubLinkKind.File;
                    var path = rest[(colon + 1)..];
                    if (GitHubLinks.IsPath(path) && (kind == GitHubLinkKind.Folder || path.Length > 0))
                    {
                        parsed = new GitHubLink(kind, owner, rest[..at], Ref: rest[(at + 1)..colon], Path: path);
                    }
                }

                break;
        }

        if (parsed is null
            || !GitHubLinks.IsOwner(parsed.Owner)
            || !GitHubLinks.IsRepository(parsed.Repository)
            || (parsed.Ref is not null && !GitHubLinks.IsRef(parsed.Ref)))
        {
            return false;
        }

        link = parsed;
        return true;
    }
}
