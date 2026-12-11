using System.Diagnostics.CodeAnalysis;

namespace Kvasir.Integrations;

/// <summary>What a pasted Confluence link points at.</summary>
/// <param name="Site">The site name the link is on, or null when only an id was pasted.</param>
/// <param name="Id">The page or folder id: digits only.</param>
/// <param name="Link">The link again, without a title, query or fragment, or null when only an id was pasted.</param>
public sealed record ConfluenceLink(string? Site, string Id, string? Link);

/// <summary>Reads the page or folder id out of what a user pasted: the id itself or a Confluence link.</summary>
public static class ConfluenceLinks
{
    private const int MaxIdLength = 20;

    /// <summary>
    /// Accepts a bare numeric id, or an https link on a <c>*.atlassian.net</c> site that contains
    /// <c>/pages/{id}</c>, <c>/folder/{id}</c> or <c>?pageId={id}</c>. Returns the digits only.
    /// The link is only read, never requested.
    /// </summary>
    public static bool TryParseContentId(string? input, out string id)
    {
        var found = TryParse(input, out var link);
        id = found ? link!.Id : string.Empty;
        return found;
    }

    /// <summary>
    /// The same as <see cref="TryParseContentId"/>, and also says which site the link is on. Whoever
    /// reads from a link must check that site against the one the user is connected to: an id means
    /// a different page on every site. The link is only read, never requested.
    /// </summary>
    public static bool TryParse(string? input, [NotNullWhen(true)] out ConfluenceLink? link)
    {
        link = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim();
        if (IsContentId(text))
        {
            link = new ConfluenceLink(null, text, null);
            return true;
        }

        // The same host check as for requests: https, exactly <site>.atlassian.net.
        if (!SiteNames.TryNormalize(text, ConfluenceSite.Suffix, out var site))
        {
            return false;
        }

        if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < segments.Length; i++)
        {
            if (segments[i] is "pages" or "folder" && IsContentId(segments[i + 1]))
            {
                // Rebuilt from parts that were checked: the site, plain path segments and the id.
                var path = segments[..(i + 2)];
                link = new ConfluenceLink(
                    site,
                    segments[i + 1],
                    Array.TrueForAll(path, IsPlainSegment) ? $"https://{site}.{ConfluenceSite.Suffix}/{string.Join('/', path)}" : LinkFor(site, segments[i + 1]));
                return true;
            }
        }

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            const string Key = "pageId=";
            if (pair.StartsWith(Key, StringComparison.Ordinal) && IsContentId(pair[Key.Length..]))
            {
                link = new ConfluenceLink(site, pair[Key.Length..], LinkFor(site, pair[Key.Length..]));
                return true;
            }
        }

        return false;
    }

    /// <summary>A link to a page by its id alone. Kvasir reads it back with <see cref="TryParse"/>.</summary>
    public static string LinkFor(string site, string id)
    {
        if (!SiteNames.TryNormalize(site, ConfluenceSite.Suffix, out var name) || !IsContentId(id))
        {
            throw new ArgumentException("A link needs a site name and a numeric id.", nameof(id));
        }

        return $"https://{name}.{ConfluenceSite.Suffix}/wiki/pages/viewpage.action?pageId={id}";
    }

    /// <summary>True for a Confluence content id: ASCII digits only, so it is safe to put in a URL path.</summary>
    internal static bool IsContentId([NotNullWhen(true)] string? value)
    {
        if (value is null || value.Length is 0 or > MaxIdLength)
        {
            return false;
        }

        foreach (var c in value)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A path segment that needs no escaping: letters, digits, and <c>. _ ~ -</c>.</summary>
    private static bool IsPlainSegment(string segment)
    {
        if (segment.Length is 0 or > 100)
        {
            return false;
        }

        foreach (var c in segment)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '~' or '-'))
            {
                return false;
            }
        }

        return segment is not ("." or "..");
    }
}
