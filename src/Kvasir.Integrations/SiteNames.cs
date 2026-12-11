namespace Kvasir.Integrations;

/// <summary>
/// The fixed part of a tool's host name: <c>example.com</c> in <c>site.example.com</c>. Only code
/// in this project can make one, so the host of a request can never be built from a suffix that
/// came from a user, a page or a file.
/// </summary>
public sealed class SiteSuffix
{
    internal SiteSuffix(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var labels = value.Split('.');
        if (labels.Length < 2 || !Array.TrueForAll(labels, SiteNames.IsLabel))
        {
            throw new ArgumentException($"'{value}' is not a host suffix: it needs two or more lower-case labels.", nameof(value));
        }

        Value = value;
    }

    public string Value { get; }

    public override string ToString() => Value;
}

/// <summary>
/// Turns what a user typed for their site in a tool into the bare site name, and refuses anything
/// else. Every outbound request host is built from this name and the tool's own
/// <see cref="SiteSuffix"/>, so this is what keeps requests on the tool's own hosts.
/// </summary>
public static class SiteNames
{
    private const int MaxInputLength = 2048;
    private const int MaxLabelLength = 63;

    /// <summary>
    /// Accepts "acme", "acme.example.com" or "https://acme.example.com/anything" and returns "acme".
    /// Returns false for any input whose host is not exactly one label followed by the suffix.
    /// </summary>
    /// <param name="input">What the user typed.</param>
    /// <param name="suffix">The tool's host suffix.</param>
    /// <param name="site">The lower-case site name, or an empty string.</param>
    public static bool TryNormalize(string? input, SiteSuffix suffix, out string site)
    {
        site = string.Empty;
        if (input is null || suffix is null)
        {
            return false;
        }

        var text = input.Trim();
        if (text.Length is 0 or > MaxInputLength)
        {
            return false;
        }

        foreach (var c in text)
        {
            // No spaces, control characters, backslashes or non-ASCII letters: none belong in a
            // site name, and each has been used to confuse URL parsers.
            if (c <= ' ' || c >= 0x7F || c == '\\')
            {
                return false;
            }
        }

        text = text.ToLowerInvariant();

        var hasScheme = false;
        var firstSlash = text.IndexOf('/', StringComparison.Ordinal);
        if (firstSlash > 0 && text[firstSlash - 1] == ':' && text.AsSpan(firstSlash).StartsWith("//", StringComparison.Ordinal))
        {
            if (!text.AsSpan(0, firstSlash - 1).SequenceEqual("https"))
            {
                return false;
            }

            text = text[(firstSlash + 2)..];
            hasScheme = true;
        }

        var end = text.AsSpan().IndexOfAny('/', '?', '#');
        var authority = end < 0 ? text : text[..end];
        var hasMore = end >= 0;

        var dotSuffix = "." + suffix.Value;
        string label;
        if (authority.EndsWith(dotSuffix + ":443", StringComparison.Ordinal))
        {
            label = authority[..^(dotSuffix.Length + 4)];
        }
        else if (authority.EndsWith(dotSuffix, StringComparison.Ordinal))
        {
            label = authority[..^dotSuffix.Length];
        }
        else if (!hasScheme && !hasMore)
        {
            label = authority;
        }
        else
        {
            return false;
        }

        if (!IsLabel(label) || label == "localhost")
        {
            return false;
        }

        site = label;
        return true;
    }

    /// <summary>One DNS label: a-z, 0-9 and hyphens, not starting or ending with a hyphen.</summary>
    internal static bool IsLabel(string label)
    {
        if (label.Length is 0 or > MaxLabelLength || label[0] == '-' || label[^1] == '-')
        {
            return false;
        }

        foreach (var c in label)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
