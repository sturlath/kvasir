using System.Diagnostics.CodeAnalysis;

namespace Kvasir.Integrations;

/// <summary>
/// Turns what a user typed for their Azure DevOps organisation into the bare organisation name,
/// and refuses anything else. Every request goes to <c>https://dev.azure.com/{organisation}</c>,
/// so this is what keeps requests on Azure DevOps.
/// </summary>
public static class AdoOrganization
{
    /// <summary>The one host Kvasir sends Azure DevOps requests to.</summary>
    public const string Host = "dev.azure.com";

    /// <summary>The suffix of the older organisation hosts (<c>{org}.visualstudio.com</c>). Links on them are read for the organisation name only.</summary>
    public const string OldHostSuffix = ".visualstudio.com";
    private const int MaxInputLength = 2048;
    private const int MaxNameLength = 50;

    /// <summary>
    /// Accepts "acme", "dev.azure.com/acme", "https://dev.azure.com/acme/anything",
    /// "acme.visualstudio.com" or "https://acme.visualstudio.com/anything", and returns "acme".
    /// </summary>
    /// <param name="input">What the user typed or pasted.</param>
    /// <param name="organization">The lower-case organisation name, or null.</param>
    public static bool TryNormalize(string? input, [NotNullWhen(true)] out string? organization)
    {
        organization = null;
        if (input is null)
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
            if (c <= ' ' || c >= 0x7F || c == '\\')
            {
                return false;
            }
        }

        if (IsName(text))
        {
            organization = text.ToLowerInvariant();
            return true;
        }

        if (text.Contains("://", StringComparison.Ordinal))
        {
            if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        else
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0
            || !uri.IsDefaultPort)
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        string name;
        if (host == Host)
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0)
            {
                return false;
            }

            name = segments[0];
        }
        else if (host.EndsWith(OldHostSuffix, StringComparison.Ordinal))
        {
            name = host[..^OldHostSuffix.Length];
        }
        else
        {
            return false;
        }

        if (!IsName(name))
        {
            return false;
        }

        organization = name.ToLowerInvariant();
        return true;
    }

    /// <summary>1 to 50 ASCII letters, digits and hyphens, with no hyphen at either end.</summary>
    internal static bool IsName(string name)
    {
        if (name.Length is 0 or > MaxNameLength || name[0] == '-' || name[^1] == '-')
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '-')
            {
                return false;
            }
        }

        return true;
    }
}
