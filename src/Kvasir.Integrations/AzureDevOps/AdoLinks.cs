using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Kvasir.Integrations;

/// <summary>What a pasted Azure DevOps link points at.</summary>
/// <param name="Organization">The organisation the link is in, lower-cased.</param>
/// <param name="Id">The work item's number.</param>
public sealed record AdoLink(string Organization, int Id);

/// <summary>Reads the organisation and the work item number out of a link a user pasted.</summary>
public static class AdoLinks
{
    private const int MaxIdDigits = 10;

    /// <summary>
    /// Accepts an https link to a work item on <c>dev.azure.com/{organisation}</c> or
    /// <c>{organisation}.visualstudio.com</c>: <c>…/_workitems/edit/{id}</c>, or a board or backlog
    /// link with <c>?workitem={id}</c>. Whoever reads from it must check the organisation against
    /// the one the user connected. The link is only read, never requested.
    /// </summary>
    public static bool TryParse(string? input, [NotNullWhen(true)] out AdoLink? link)
    {
        link = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var text = input.Trim();
        if (!text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || !AdoOrganization.TryNormalize(text, out var organization)
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 2 < segments.Length; i++)
        {
            if (string.Equals(segments[i], "_workitems", StringComparison.OrdinalIgnoreCase)
                && string.Equals(segments[i + 1], "edit", StringComparison.OrdinalIgnoreCase)
                && TryId(segments[i + 2], out var id))
            {
                link = new AdoLink(organization, id);
                return true;
            }
        }

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0
                && string.Equals(pair[..equals], "workitem", StringComparison.OrdinalIgnoreCase)
                && TryId(pair[(equals + 1)..], out var id))
            {
                link = new AdoLink(organization, id);
                return true;
            }
        }

        return false;
    }

    /// <summary>A work item number: 1 to 10 ASCII digits, above zero and within an int.</summary>
    internal static bool TryId(string? text, out int id)
    {
        id = 0;
        if (text is null || text.Length is 0 or > MaxIdDigits)
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    }
}
