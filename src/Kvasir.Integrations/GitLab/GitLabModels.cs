namespace Kvasir.Integrations;

/// <summary>What is needed to read from GitLab: the user's own personal access token.</summary>
public sealed record GitLabCredential(string Token);

/// <summary>The GitLab account a token belongs to.</summary>
public sealed record GitLabUser(string Username);

/// <summary>An issue or a merge request, with its texts as GitLab has them (Markdown) and its comments.</summary>
/// <param name="Project">The project's full path.</param>
/// <param name="Number">The issue or merge request number in the project.</param>
/// <param name="Comments">The first comments people wrote, oldest first, without who wrote them.</param>
public sealed record GitLabIssue(
    string Project,
    int Number,
    bool IsMergeRequest,
    string Title,
    string State,
    string Body,
    IReadOnlyList<string> Comments,
    Uri Url);

/// <summary>A text file in a project.</summary>
/// <param name="Path">Its path in the project.</param>
/// <param name="Text">Its text, or empty when GitLab sent none.</param>
/// <param name="TooLarge">True when GitLab left the text out.</param>
public sealed record GitLabFile(string Path, string Text, bool TooLarge, Uri Url);

/// <summary>One file listed in a folder.</summary>
public sealed record GitLabFolderEntry(string Name, string Path);

/// <summary>Reads from GitLab. Kvasir never writes to GitLab.</summary>
public interface IGitLabClient
{
    /// <summary>Gets the account the token belongs to. Used to check that the token works.</summary>
    Task<GitLabUser> GetCurrentUserAsync(GitLabCredential credential, CancellationToken cancellationToken);

    /// <summary>Gets an issue or a merge request, with at most 30 of the comments people wrote on it.</summary>
    Task<GitLabIssue> GetIssueAsync(GitLabCredential credential, string project, int number, bool mergeRequest, CancellationToken cancellationToken);

    /// <summary>Gets the README at the top of a project, at its default branch.</summary>
    Task<GitLabFile> GetReadmeAsync(GitLabCredential credential, string project, CancellationToken cancellationToken);

    /// <summary>Gets one file at a branch, tag or commit.</summary>
    Task<GitLabFile> GetFileAsync(GitLabCredential credential, string project, string gitRef, string path, CancellationToken cancellationToken);

    /// <summary>Lists the files directly in a folder; folders inside it are left out.</summary>
    Task<IReadOnlyList<GitLabFolderEntry>> ListFolderAsync(GitLabCredential credential, string project, string gitRef, string path, CancellationToken cancellationToken);
}
