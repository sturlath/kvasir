using System.Globalization;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.GitLab;

/// <summary>
/// Files and conversations on gitlab.com as context: a project's README, one file, the text files
/// of a folder, or an issue or merge request with its comments. They are read with the user's own
/// token, only when they press Add or Refresh. The pasted link is never requested; the request is
/// built from its checked parts.
/// </summary>
public sealed class GitLabContextProvider(IGitLabClient gitlab, GitLabConnection connection) : ILinkContextProvider
{
    public const string ReadmeKind = "gitlab-readme";
    public const string FileKind = "gitlab-file";
    public const string FolderKind = "gitlab-folder";
    public const string IssueKind = "gitlab-issue";
    public const string MergeKind = "gitlab-merge";

    /// <summary>The files of a folder that are read: text that people write, then code.</summary>
    private static readonly string[] TextExtensions = [".md", ".markdown", ".txt"];

    public string Id => GitLabConnection.ModuleId;

    public string Name => "GitLab";

    public string LinkLabel => T["Link to a project, file, folder, issue or merge request on gitlab.com"];

    public string? ChildrenLabel => null;

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Owns(string kind) => kind is ReadmeKind or FileKind or FolderKind or IssueKind or MergeKind;

    public string KindName(string kind) => kind switch
    {
        ReadmeKind => T["GitLab README"],
        FolderKind => T["GitLab folder"],
        IssueKind => T["GitLab issue"],
        MergeKind => T["GitLab merge request"],
        _ => T["GitLab file"],
    };

    public bool WithChildren(SourceItem item) => false;

    public async Task<LinkReading> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken)
    {
        if (!GitLabLinks.IsOnSite(link))
        {
            return LinkReading.NotMine;
        }

        if (!GitLabLinks.TryParse(link, out var parsed))
        {
            return new LinkReading(null, T["Kvasir can't read that GitLab link. Paste a link to a project, a file, a folder, an issue or a merge request."]);
        }

        if ((await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Problem is { } problem)
        {
            return new LinkReading(null, problem);
        }

        return new LinkReading(new LinkTarget(KindOf(parsed.Kind), Reference(parsed), GitLabLinks.Site, GitLabLinks.LinkFor(parsed).ToString()), null);
    }

    public string? ShareLink(SourceItem item, IReadOnlyList<string> knownOrigins)
    {
        ArgumentNullException.ThrowIfNull(item);
        return TryLink(item, out var link) ? GitLabLinks.LinkFor(link).ToString() : null;
    }

    public async Task<FetchOutcome> FetchAsync(
        SourceItem item, IReadOnlyList<string> knownOrigins, int maxDocuments, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!TryLink(item, out var link))
        {
            return FetchOutcome.Failed(T["Kvasir can't read this item from GitLab. Remove it and add it again."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return FetchOutcome.Failed(connected.Problem ?? T["GitLab isn't connected yet."]);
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
                GitLabLinkKind.Issue or GitLabLinkKind.MergeRequest => await IssueAsync(credential, link, maxChars, cancellationToken).ConfigureAwait(false),
                GitLabLinkKind.Folder => await FolderAsync(credential, link, limit, maxChars, cancellationToken).ConfigureAwait(false),
                GitLabLinkKind.File => OneFile(await gitlab.GetFileAsync(credential, link.Project, link.Ref!, link.Path!, cancellationToken).ConfigureAwait(false), maxChars, null),
                _ => OneFile(await gitlab.GetReadmeAsync(credential, link.Project, cancellationToken).ConfigureAwait(false), maxChars, $"{link.Project} README"),
            };
        }
        catch (IntegrationException ex)
        {
            return FetchOutcome.Failed(ex.Message);
        }
    }

    private async Task<FetchOutcome> IssueAsync(GitLabCredential credential, GitLabLink link, int maxChars, CancellationToken cancellationToken)
    {
        var merge = link.Kind == GitLabLinkKind.MergeRequest;
        var issue = await gitlab.GetIssueAsync(credential, link.Project, link.Number!.Value, merge, cancellationToken).ConfigureAwait(false);
        var number = (merge ? "!" : "#") + issue.Number.ToString(CultureInfo.InvariantCulture);
        var heading = $"{(merge ? "Merge request" : "Issue")} {number}: {issue.Title}";
        var parts = new List<string> { issue.State.Length > 0 ? $"{heading}\nState: {issue.State}" : heading };
        if (issue.Body.Length > 0)
        {
            parts.Add(issue.Body);
        }

        for (var i = 0; i < issue.Comments.Count; i++)
        {
            parts.Add($"Comment {(i + 1).ToString(CultureInfo.InvariantCulture)}:\n{issue.Comments[i]}");
        }

        var title = $"{number} {issue.Title}";
        return new FetchOutcome([Document(title, issue.Url, string.Join("\n\n", parts), maxChars)], title);
    }

    private async Task<FetchOutcome> FolderAsync(GitLabCredential credential, GitLabLink link, int limit, int maxChars, CancellationToken cancellationToken)
    {
        var entries = (await gitlab.ListFolderAsync(credential, link.Project, link.Ref!, link.Path ?? "", cancellationToken).ConfigureAwait(false))
            .Where(e => TextExtensions.Any(x => e.Name.EndsWith(x, StringComparison.OrdinalIgnoreCase)) || CodeFiles.IsCode(e.Name))
            // Text first: when a folder has more files than Kvasir reads, what people wrote is kept.
            .OrderBy(e => CodeFiles.IsCode(e.Name))
            .ToList();
        var documents = new List<FetchedDocument>();
        foreach (var entry in entries.Take(limit))
        {
            var file = await gitlab.GetFileAsync(credential, link.Project, link.Ref!, entry.Path, cancellationToken).ConfigureAwait(false);
            if (!file.TooLarge && !string.IsNullOrWhiteSpace(file.Text))
            {
                documents.Add(Document(file.Path, file.Url, file.Text, maxChars));
            }
        }

        if (documents.Count == 0)
        {
            return FetchOutcome.Failed(T["That folder has no Markdown, text or code files Kvasir can read. Link to a file instead, or upload it."]);
        }

        var where = string.IsNullOrEmpty(link.Path) ? link.Project : $"{link.Project}/{link.Path}";
        return new FetchOutcome(documents, $"{where} ({link.Ref})", Capped: entries.Count > limit);
    }

    private static FetchOutcome OneFile(GitLabFile file, int maxChars, string? label)
    {
        if (file.TooLarge)
        {
            return FetchOutcome.Failed(T.Format("{0} is too large to read from GitLab. Download it and upload it as a file instead.", file.Path));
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

    private static string KindOf(GitLabLinkKind kind) => kind switch
    {
        GitLabLinkKind.Issue => IssueKind,
        GitLabLinkKind.MergeRequest => MergeKind,
        GitLabLinkKind.File => FileKind,
        GitLabLinkKind.Folder => FolderKind,
        _ => ReadmeKind,
    };

    /// <summary>
    /// What is stored to find the item again, never a link: the project's full path, then
    /// <c>#number</c> for an issue or merge request, or <c>@ref:path</c> for a file or folder.
    /// A project path and a ref hold no '#', '@' or ':', so the parts can be told apart.
    /// </summary>
    internal static string Reference(GitLabLink link) => link.Kind switch
    {
        GitLabLinkKind.Issue or GitLabLinkKind.MergeRequest => $"{link.Project}#{link.Number!.Value.ToString(CultureInfo.InvariantCulture)}",
        GitLabLinkKind.File or GitLabLinkKind.Folder => $"{link.Project}@{link.Ref}:{link.Path}",
        _ => link.Project,
    };

    /// <summary>Reads a stored item back into checked parts.</summary>
    internal bool TryLink(SourceItem item, out GitLabLink link)
    {
        link = null!;
        if (!Owns(item.Kind))
        {
            return false;
        }

        var reference = item.Reference;
        GitLabLink? parsed = null;
        switch (item.Kind)
        {
            case ReadmeKind:
                parsed = new GitLabLink(GitLabLinkKind.Project, reference);
                break;
            case IssueKind or MergeKind:
                var hash = reference.IndexOf('#', StringComparison.Ordinal);
                if (hash > 0 && int.TryParse(reference[(hash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
                {
                    parsed = new GitLabLink(item.Kind == IssueKind ? GitLabLinkKind.Issue : GitLabLinkKind.MergeRequest, reference[..hash], number);
                }

                break;
            default:
                var at = reference.IndexOf('@', StringComparison.Ordinal);
                var colon = at < 0 ? -1 : reference.IndexOf(':', at);
                if (at > 0 && colon > at)
                {
                    var kind = item.Kind == FolderKind ? GitLabLinkKind.Folder : GitLabLinkKind.File;
                    var path = reference[(colon + 1)..];
                    if (GitLabLinks.IsPath(path) && (kind == GitLabLinkKind.Folder || path.Length > 0))
                    {
                        parsed = new GitLabLink(kind, reference[..at], Ref: reference[(at + 1)..colon], Path: path);
                    }
                }

                break;
        }

        if (parsed is null
            || !GitLabLinks.IsProject(parsed.Project)
            || (parsed.Ref is not null && !GitLabLinks.IsRef(parsed.Ref)))
        {
            return false;
        }

        link = parsed;
        return true;
    }
}
