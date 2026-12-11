using System.Text;

namespace Kvasir.Integrations;

/// <summary>
/// What the tools that host code repositories have in common: a path inside a repository, checked
/// segment by segment, and a file's text sent as base64.
/// </summary>
internal static class RepositoryText
{
    private const int MaxPathChars = 1024;

    /// <summary>
    /// A path inside a repository: segments without '.' or '..', control characters or
    /// backslashes. Empty is the top of the repository.
    /// </summary>
    public static bool IsPath(string? path) =>
        path is not null && TryPath(path.Length == 0 ? [] : path.Split('/'), out var normal) && normal == path;

    /// <summary>Joins the URL-escaped segments of a link into a checked path.</summary>
    public static bool TryPath(IReadOnlyList<string> segments, out string path)
    {
        path = "";
        var parts = new List<string>(segments.Count);
        foreach (var raw in segments)
        {
            string part;
            try
            {
                part = Uri.UnescapeDataString(raw);
            }
            catch (UriFormatException)
            {
                return false;
            }

            if (part.Length is 0 or > 255 || part is "." or ".." || part.Any(c => char.IsControl(c) || c is '/' or '\\'))
            {
                return false;
            }

            parts.Add(part);
        }

        path = string.Join('/', parts);
        return path.Length <= MaxPathChars;
    }

    /// <summary>A path with each segment escaped, for a request.</summary>
    public static string Escape(string path) =>
        string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));

    /// <summary>
    /// The text of a file sent as base64, or null when it holds a NUL byte and so isn't text.
    /// Throws <see cref="FormatException"/> when it isn't base64.
    /// </summary>
    public static string? DecodeText(string encoded)
    {
        var bytes = Convert.FromBase64String(encoded.Replace("\n", "", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal));
        return Array.IndexOf(bytes, (byte)0) >= 0 ? null : Encoding.UTF8.GetString(bytes);
    }
}
