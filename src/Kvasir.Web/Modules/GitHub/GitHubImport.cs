using System.Globalization;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.GitHub;

/// <summary>
/// Reads an existing issue or pull request, by a link to it, to start a Kvasir feature from. What
/// it read is handed over as text to cite, never as brief lines. Kvasir only reads from GitHub,
/// and it never requests the link that was pasted.
/// </summary>
public sealed class GitHubImport(IGitHubClient github, GitHubConnection connection) : IIdeaImport
{
    public string Id => GitHubConnection.ModuleId;

    public string Name => "GitHub";

    /// <summary>Reading needs a readable token.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Recognises(string input) => GitHubLinks.IsOnSite(input);

    public async Task<IdeaRead> ReadAsync(string input, CancellationToken cancellationToken)
    {
        if (!GitHubLinks.TryParse(input, out var link) || link.Kind is not (GitHubLinkKind.Issue or GitHubLinkKind.PullRequest))
        {
            return IdeaRead.Failed(T["That doesn't look like a link to an issue or a pull request. Open it on github.com and copy the link from the address bar."]);
        }

        var credential = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (credential.Credential is null)
        {
            return IdeaRead.Failed(credential.Problem!);
        }

        try
        {
            var issue = await github.GetIssueAsync(credential.Credential, link.Owner, link.Repository, link.Number!.Value, cancellationToken).ConfigureAwait(false);
            return new IdeaRead(ToIdea(issue), null);
        }
        catch (IntegrationException ex)
        {
            return IdeaRead.Failed(ex.Message);
        }
    }

    /// <summary>What Kvasir starts the feature from: the title, the description, the comments and the link.</summary>
    public static ImportedIdea ToIdea(GitHubIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        var number = issue.Number.ToString(CultureInfo.InvariantCulture);
        var kind = issue.IsPullRequest ? "Pull request" : "Issue";
        var reference = $"{issue.Owner}/{issue.Repository}#{number}";
        var origin = $"GitHub {reference}";

        var heading = $"{kind} #{number}: {issue.Title}";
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
            $"{kind.ToLowerInvariant()} {reference} from GitHub",
            texts,
            issue.Url.ToString(),
            new Dictionary<string, string> { [GitHubSettings.IssueExtra] = reference });
    }
}
