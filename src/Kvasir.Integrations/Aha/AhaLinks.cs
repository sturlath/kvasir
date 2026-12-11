using System.Diagnostics.CodeAnalysis;

namespace Kvasir.Integrations;

/// <summary>What a pasted Aha link or key points at.</summary>
/// <param name="Site">The site name the link is on, or null when only a key was pasted.</param>
/// <param name="Key">The feature key, upper-cased, such as <c>APP-123</c>.</param>
public sealed record AhaLink(string? Site, string Key);

/// <summary>Reads the feature key out of what a user pasted: the key itself or a link to the feature.</summary>
public static class AhaLinks
{
    /// <summary>
    /// Accepts a feature key (<c>APP-123</c>) or an https link on a <c>*.aha.io</c> site that holds
    /// <c>/features/{KEY}</c>. Whoever reads from it must check the site against the one the user is
    /// connected to. The link is only read, never requested.
    /// </summary>
    public static bool TryParse(string? input, [NotNullWhen(true)] out AhaLink? link)
    {
        link = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim();
        if (AhaClient.TryNormalizeFeatureKey(text, out var bareKey))
        {
            link = new AhaLink(null, bareKey);
            return true;
        }

        // The same host check as for requests: https, exactly <site>.aha.io.
        if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || !SiteNames.TryNormalize(text, AhaSite.Suffix, out var site)
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < segments.Length; i++)
        {
            if (segments[i] == "features" && AhaClient.TryNormalizeFeatureKey(segments[i + 1], out var key))
            {
                link = new AhaLink(site, key);
                return true;
            }
        }

        return false;
    }
}
