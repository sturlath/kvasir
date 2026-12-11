namespace Kvasir.Web.Modules.GitHub;

/// <summary>The names GitHub's values are kept under: in the user's browser and with a feature.</summary>
public static class GitHubSettings
{
    /// <summary>In the browser: the user's token.</summary>
    public const string TokenSecret = "github-token";

    /// <summary>With a feature: the issue or pull request it was picked up from, as <c>owner/repository#number</c>.</summary>
    public const string IssueExtra = "githubIssue";
}
