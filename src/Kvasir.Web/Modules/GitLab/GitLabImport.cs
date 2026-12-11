using System.Globalization;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.GitLab;

/// <summary>
/// Reads an existing issue or merge request, by a link to it, to start a Kvasir feature from. What
/// it read is handed over as text to cite, never as brief lines. Kvasir only reads from GitLab,
/// and it never requests the link that was pasted.
/// </summary>
public sealed class GitLabImport(IGitLabClient gitlab, GitLabConnection connection) : IIdeaImport
{
    public string Id => GitLabConnection.ModuleId;

    public string Name => "GitLab";

    /// <summary>Reading needs a readable token.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Recognises(string input) => GitLabLinks.IsOnSite(input);

    public async Task<IdeaRead> ReadAsync(string input, CancellationToken cancellationToken)
    {
        if (!GitLabLinks.TryParse(input, out var link) || link.Kind is not (GitLabLinkKind.Issue or GitLabLinkKind.MergeRequest))
        {
            return IdeaRead.Failed(T["That doesn't look like a link to an issue or a merge request. Open it on gitlab.com and copy the link from the address bar."]);
        }

        var credential = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (credential.Credential is null)
        {
            return IdeaRead.Failed(credential.Problem!);
        }

        try
        {
            var issue = await gitlab.GetIssueAsync(
                credential.Credential, link.Project, link.Number!.Value, link.Kind == GitLabLinkKind.MergeRequest, cancellationToken).ConfigureAwait(false);
            return new IdeaRead(ToIdea(issue), null);
        }
        catch (IntegrationException ex)
        {
            return IdeaRead.Failed(ex.Message);
        }
    }

    /// <summary>What Kvasir starts the feature from: the title, the description, the comments and the link.</summary>
    public static ImportedIdea ToIdea(GitLabIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        var number = issue.Number.ToString(CultureInfo.InvariantCulture);
        var kind = issue.IsMergeRequest ? "Merge request" : "Issue";
        var mark = issue.IsMergeRequest ? "!" : "#";
        var reference = $"{issue.Project}{mark}{number}";
        var origin = $"GitLab {reference}";

        var heading = $"{kind} {mark}{number}: {issue.Title}";
        var texts = new List<ImportedText>
        {
            new(kind, origin, string.IsNullOrWhiteSpace(issue.State) ? heading : $"{heading}\nState: {issue.State}"),
            new("Description", origin, issue.Body),
        };
        for (var i = 0; i < issue.Comments.Count; i++)
        {
            texts.Add(new ImportedText($"Comment {(i + 1).ToString(CultureInfo.InvariantCulture)}", origin, issue.Comments[i]));
        }

        return new ImportedIdea(
            string.IsNullOrWhiteSpace(issue.Title) ? $"{kind} {reference}" : issue.Title.Trim(),
            $"{kind.ToLowerInvariant()} {reference} from GitLab",
            texts,
            issue.Url.ToString(),
            new Dictionary<string, string> { [GitLabSettings.IssueExtra] = reference });
    }
}
