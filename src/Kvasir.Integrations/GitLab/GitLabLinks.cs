using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Kvasir.Integrations;

/// <summary>What a GitLab link points at.</summary>
public enum GitLabLinkKind
{
    /// <summary>A project; it is read through its README.</summary>
    Project,

    /// <summary>An issue.</summary>
    Issue,

    /// <summary>A merge request.</summary>
    MergeRequest,

    /// <summary>One file at a branch, tag or commit.</summary>
    File,

    /// <summary>A folder at a branch, tag or commit; empty path for the top of the project.</summary>
    Folder,
}

/// <summary>What a pasted GitLab link points at. Every part has been checked, and none of it is a link.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Project">The project's full path: its group, any subgroups and its own name, with forward slashes.</param>
/// <param name="Number">The issue or merge request number in the project.</param>
/// <param name="Ref">The branch, tag or commit of a file or folder.</param>
/// <param name="Path">The path of a file or folder inside the project, with forward slashes.</param>
public sealed record GitLabLink(GitLabLinkKind Kind, string Project, int? Number = null, string? Ref = null, string? Path = null)
{
    /// <summary>How GitLab writes the reference: <c>group/project#12</c> for an issue, <c>group/project!3</c> for a merge request.</summary>
    public string Reference => Kind switch
    {
        GitLabLinkKind.Issue => $"{Project}#{Number!.Value.ToString(CultureInfo.InvariantCulture)}",
        GitLabLinkKind.MergeRequest => $"{Project}!{Number!.Value.ToString(CultureInfo.InvariantCulture)}",
        _ => Project,
    };
}

/// <summary>
/// Reads a link to gitlab.com that a user pasted. The link is only read: whoever reads from GitLab
/// builds the request from the checked parts, on GitLab's own API.
/// </summary>
public static partial class GitLabLinks
{
    /// <summary>The site the links are on, and the host the API is on.</summary>
    public const string Site = "gitlab.com";

    private const int MaxLength = 2048;
    private const int MaxNumberDigits = 9;
    private const int MaxProjectSegments = 20;
    private const int MaxProjectChars = 1024;

    // Words that come first in a gitlab.com path but are pages of GitLab's own, not groups or users.
    private static readonly HashSet<string> NotGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        "-", "abuse_reports", "admin", "api", "assets", "dashboard", "explore", "groups", "help", "import", "jwt",
        "login", "oauth", "profile", "projects", "public", "s", "search", "sitemap", "snippets", "unsubscribes",
        "uploads", "users",
    };

    /// <summary>
    /// Accepts an https link on gitlab.com to a project, an issue (<c>/-/issues/{n}</c> or
    /// <c>/-/work_items/{n}</c>), a merge request (<c>/-/merge_requests/{n}</c>), a file
    /// (<c>/-/blob/{ref}/{path}</c>) or a folder (<c>/-/tree/{ref}/{path}</c>). A branch with a
    /// slash in its name can't be told apart from a path, so the first part after blob or tree is
    /// taken as the branch.
    /// </summary>
    public static bool TryParse(string? input, [NotNullWhen(true)] out GitLabLink? link)
    {
        link = null;
        var text = input?.Trim() ?? "";
        if (text.Length is 0 or > MaxLength
            || !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || !IsGitLab(uri))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var dash = Array.IndexOf(segments, "-");
        var projectEnd = dash < 0 ? segments.Length : dash;
        if (projectEnd < 2 || NotGroups.Contains(segments[0]))
        {
            return false;
        }

        var parts = segments[..projectEnd];
        if (parts[^1].EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            parts[^1] = parts[^1][..^4];
        }

        var project = string.Join('/', parts);
        if (!IsProject(project))
        {
            return false;
        }

        if (dash < 0)
        {
            link = new GitLabLink(GitLabLinkKind.Project, project);
            return true;
        }

        var rest = segments[(dash + 1)..];
        if (rest.Length < 2)
        {
            return false;
        }

        switch (rest[0].ToLowerInvariant())
        {
            case "issues" or "work_items" when TryNumber(rest[1], out var issue):
                link = new GitLabLink(GitLabLinkKind.Issue, project, issue);
                return true;
            case "merge_requests" when TryNumber(rest[1], out var merge):
                link = new GitLabLink(GitLabLinkKind.MergeRequest, project, merge);
                return true;
            case "blob" when rest.Length >= 3 && IsRef(rest[1]) && RepositoryText.TryPath(rest[2..], out var file):
                link = new GitLabLink(GitLabLinkKind.File, project, Ref: rest[1], Path: file);
                return true;
            case "tree" when IsRef(rest[1]) && RepositoryText.TryPath(rest[2..], out var folder):
                link = new GitLabLink(GitLabLinkKind.Folder, project, Ref: rest[1], Path: folder);
                return true;
            default:
                return false;
        }
    }

    /// <summary>True when the link is on gitlab.com, whatever it points at.</summary>
    public static bool IsOnSite(string? input) =>
        input is not null
        && input.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(input.Trim(), UriKind.Absolute, out var uri)
        && IsGitLab(uri);

    /// <summary>The gitlab.com link for what a link points at, built from its checked parts.</summary>
    public static Uri LinkFor(GitLabLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var number = link.Number?.ToString(CultureInfo.InvariantCulture);
        var path = link.Path is { Length: > 0 } p ? "/" + RepositoryText.Escape(p) : "";
        var tail = link.Kind switch
        {
            GitLabLinkKind.Issue => $"/-/issues/{number}",
            GitLabLinkKind.MergeRequest => $"/-/merge_requests/{number}",
            GitLabLinkKind.File => $"/-/blob/{Uri.EscapeDataString(link.Ref!)}{path}",
            GitLabLinkKind.Folder => $"/-/tree/{Uri.EscapeDataString(link.Ref!)}{path}",
            _ => "",
        };
        return new Uri($"https://{Site}/{link.Project}{tail}");
    }

    /// <summary>
    /// A project's full path: two to twenty names joined by '/', each of letters, digits, '_', '-'
    /// and '.', not starting with '-' or '.', and not ending with '.'; the first is not one of
    /// GitLab's own pages.
    /// </summary>
    public static bool IsProject(string? text)
    {
        if (text is not { Length: > 0 and <= MaxProjectChars })
        {
            return false;
        }

        var parts = text.Split('/');
        return parts.Length is >= 2 and <= MaxProjectSegments
            && !NotGroups.Contains(parts[0])
            && parts.All(part => part.Length <= 255 && NamePattern().IsMatch(part));
    }

    /// <summary>A branch, tag or commit as one path segment.</summary>
    public static bool IsRef(string? text) =>
        text is { Length: > 0 and <= 200 } && !text.Contains("..", StringComparison.Ordinal) && RefPattern().IsMatch(text);

    /// <summary>
    /// A path inside a project: segments without '.' or '..', control characters or
    /// backslashes. Empty is the top of the project.
    /// </summary>
    public static bool IsPath(string? path) => RepositoryText.IsPath(path);

    private static bool IsGitLab(Uri uri) =>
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

    [GeneratedRegex("^[A-Za-z0-9_](?:[A-Za-z0-9_.-]*[A-Za-z0-9_-])?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NamePattern();

    [GeneratedRegex("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RefPattern();
}
