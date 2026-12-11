using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Kvasir.Integrations;

/// <summary>What a GitHub link points at.</summary>
public enum GitHubLinkKind
{
    /// <summary>A repository; it is read through its README.</summary>
    Repository,

    /// <summary>An issue.</summary>
    Issue,

    /// <summary>A pull request.</summary>
    PullRequest,

    /// <summary>One file at a branch, tag or commit.</summary>
    File,

    /// <summary>A folder at a branch, tag or commit; empty path for the top of the repository.</summary>
    Folder,
}

/// <summary>What a pasted GitHub link points at. Every part has been checked, and none of it is a link.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Owner">The user or organisation the repository belongs to.</param>
/// <param name="Repository">The repository's name.</param>
/// <param name="Number">The issue or pull request number.</param>
/// <param name="Ref">The branch, tag or commit of a file or folder.</param>
/// <param name="Path">The path of a file or folder inside the repository, with forward slashes.</param>
public sealed record GitHubLink(GitHubLinkKind Kind, string Owner, string Repository, int? Number = null, string? Ref = null, string? Path = null)
{
    /// <summary>"owner/repository".</summary>
    public string FullName => $"{Owner}/{Repository}";
}

/// <summary>
/// Reads a link to github.com that a user pasted. The link is only read: whoever reads from GitHub
/// builds the request from the checked parts, on GitHub's own API host.
/// </summary>
public static partial class GitHubLinks
{
    /// <summary>The site the links are on.</summary>
    public const string Site = "github.com";

    private const int MaxLength = 2048;
    private const int MaxNumberDigits = 9;

    // Words that come first in a github.com path but are pages of GitHub's own, not users.
    private static readonly HashSet<string> NotOwners = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "apps", "codespaces", "collections", "contact", "customer-stories", "enterprise", "events", "explore",
        "features", "issues", "login", "marketplace", "new", "notifications", "orgs", "organizations", "pricing",
        "pulls", "search", "security", "settings", "sponsors", "topics", "trending", "users",
    };

    /// <summary>
    /// Accepts an https link on github.com to a repository, an issue (<c>/issues/{n}</c>), a pull
    /// request (<c>/pull/{n}</c>), a file (<c>/blob/{ref}/{path}</c>) or a folder
    /// (<c>/tree/{ref}/{path}</c>). A branch with a slash in its name can't be told apart from a
    /// path, so the first part after blob or tree is taken as the branch.
    /// </summary>
    public static bool TryParse(string? input, [NotNullWhen(true)] out GitHubLink? link)
    {
        link = null;
        var text = input?.Trim() ?? "";
        if (text.Length is 0 or > MaxLength
            || !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || !IsGitHub(uri))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !IsOwner(segments[0]) || NotOwners.Contains(segments[0]))
        {
            return false;
        }

        var repository = segments[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? segments[1][..^4] : segments[1];
        if (!IsRepository(repository))
        {
            return false;
        }

        var owner = segments[0];
        if (segments.Length == 2)
        {
            link = new GitHubLink(GitHubLinkKind.Repository, owner, repository);
            return true;
        }

        switch (segments[2].ToLowerInvariant())
        {
            case "issues" when segments.Length >= 4 && TryNumber(segments[3], out var issue):
                link = new GitHubLink(GitHubLinkKind.Issue, owner, repository, issue);
                return true;
            case "pull" when segments.Length >= 4 && TryNumber(segments[3], out var pull):
                link = new GitHubLink(GitHubLinkKind.PullRequest, owner, repository, pull);
                return true;
            case "blob" when segments.Length >= 5 && IsRef(segments[3]) && RepositoryText.TryPath(segments[4..], out var file):
                link = new GitHubLink(GitHubLinkKind.File, owner, repository, Ref: segments[3], Path: file);
                return true;
            case "tree" when segments.Length >= 4 && IsRef(segments[3]) && RepositoryText.TryPath(segments[4..], out var folder):
                link = new GitHubLink(GitHubLinkKind.Folder, owner, repository, Ref: segments[3], Path: folder);
                return true;
            default:
                return false;
        }
    }

    /// <summary>True when the link is on github.com, whatever it points at.</summary>
    public static bool IsOnSite(string? input) =>
        input is not null
        && input.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(input.Trim(), UriKind.Absolute, out var uri)
        && IsGitHub(uri);

    /// <summary>The github.com link for what a link points at, built from its checked parts.</summary>
    public static Uri LinkFor(GitHubLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var number = link.Number?.ToString(CultureInfo.InvariantCulture);
        var path = link.Path is { Length: > 0 } p ? "/" + string.Join('/', p.Split('/').Select(Uri.EscapeDataString)) : "";
        var tail = link.Kind switch
        {
            GitHubLinkKind.Issue => $"/issues/{number}",
            GitHubLinkKind.PullRequest => $"/pull/{number}",
            GitHubLinkKind.File => $"/blob/{Uri.EscapeDataString(link.Ref!)}{path}",
            GitHubLinkKind.Folder => $"/tree/{Uri.EscapeDataString(link.Ref!)}{path}",
            _ => "",
        };
        return new Uri($"https://{Site}/{link.Owner}/{link.Repository}{tail}");
    }

    /// <summary>A user or organisation name: letters, digits and single hyphens, at most 39 characters.</summary>
    public static bool IsOwner(string? text) => text is { Length: > 0 and <= 39 } && OwnerPattern().IsMatch(text);

    /// <summary>A repository name: letters, digits, '.', '_' and '-', at most 100 characters, not "." or "..".</summary>
    public static bool IsRepository(string? text) =>
        text is { Length: > 0 and <= 100 } && text is not "." and not ".." && RepositoryPattern().IsMatch(text);

    /// <summary>A branch, tag or commit as one path segment.</summary>
    public static bool IsRef(string? text) =>
        text is { Length: > 0 and <= 200 } && !text.Contains("..", StringComparison.Ordinal) && RefPattern().IsMatch(text);

    /// <summary>
    /// A path inside a repository: segments without '.' or '..', control characters or
    /// backslashes. Empty is the top of the repository.
    /// </summary>
    public static bool IsPath(string? path) => RepositoryText.IsPath(path);

    private static bool IsGitHub(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && uri.UserInfo.Length == 0
        && (string.Equals(uri.Host, Site, StringComparison.OrdinalIgnoreCase) || string.Equals(uri.Host, "www." + Site, StringComparison.OrdinalIgnoreCase));

    private static bool TryNumber(string text, out int number)
    {
        number = 0;
        return text.Length is > 0 and <= MaxNumberDigits
            && text.All(char.IsAsciiDigit)
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number)
            && number > 0;
    }

    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9]))*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OwnerPattern();

    [GeneratedRegex("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RepositoryPattern();

    [GeneratedRegex("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RefPattern();
}
