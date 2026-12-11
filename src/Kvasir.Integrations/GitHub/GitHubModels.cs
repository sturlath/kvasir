namespace Kvasir.Integrations;

/// <summary>What is needed to read from GitHub: the user's own token.</summary>
public sealed record GitHubCredential(string Token);

/// <summary>The GitHub account a token belongs to.</summary>
public sealed record GitHubUser(string Login);

/// <summary>An issue or a pull request, with its texts as GitHub has them (Markdown) and its comments.</summary>
/// <param name="Comments">The first comments, oldest first, without who wrote them.</param>
public sealed record GitHubIssue(
    string Owner,
    string Repository,
    int Number,
    bool IsPullRequest,
    string Title,
    string State,
    string Body,
    IReadOnlyList<string> Comments,
    Uri Url);

/// <summary>A text file in a repository.</summary>
/// <param name="Path">Its path in the repository.</param>
/// <param name="Text">Its text, or empty when it is too large for GitHub to send this way.</param>
/// <param name="TooLarge">True when GitHub left the text out because the file is large.</param>
public sealed record GitHubFile(string Path, string Text, bool TooLarge, Uri Url);

/// <summary>One file listed in a folder.</summary>
public sealed record GitHubFolderEntry(string Name, string Path, long Size);

/// <summary>Reads from GitHub. Kvasir never writes to GitHub.</summary>
public interface IGitHubClient
{
    /// <summary>Gets the account the token belongs to. Used to check that the token works.</summary>
    Task<GitHubUser> GetCurrentUserAsync(GitHubCredential credential, CancellationToken cancellationToken);

    /// <summary>Gets an issue or a pull request, with at most 30 of its comments.</summary>
    Task<GitHubIssue> GetIssueAsync(GitHubCredential credential, string owner, string repository, int number, CancellationToken cancellationToken);

    /// <summary>Gets the README of a repository, at its default branch.</summary>
    Task<GitHubFile> GetReadmeAsync(GitHubCredential credential, string owner, string repository, CancellationToken cancellationToken);

    /// <summary>Gets one file at a branch, tag or commit.</summary>
    Task<GitHubFile> GetFileAsync(GitHubCredential credential, string owner, string repository, string gitRef, string path, CancellationToken cancellationToken);

    /// <summary>Lists the files directly in a folder; folders inside it are left out.</summary>
    Task<IReadOnlyList<GitHubFolderEntry>> ListFolderAsync(GitHubCredential credential, string owner, string repository, string gitRef, string path, CancellationToken cancellationToken);
}
