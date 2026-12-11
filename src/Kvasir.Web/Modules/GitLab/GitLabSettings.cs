namespace Kvasir.Web.Modules.GitLab;

/// <summary>The names GitLab's values are kept under: in the user's browser and with a feature.</summary>
public static class GitLabSettings
{
    /// <summary>In the browser: the user's personal access token.</summary>
    public const string TokenSecret = "gitlab-token";

    /// <summary>
    /// With a feature: the issue or merge request it was picked up from, as GitLab writes it:
    /// <c>group/project#number</c> or <c>group/project!number</c>.
    /// </summary>
    public const string IssueExtra = "gitlabIssue";
}
