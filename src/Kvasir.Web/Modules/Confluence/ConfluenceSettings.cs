using Kvasir.Core.Settings;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// The names Confluence's values are kept under, in the user's settings and in their browser.
/// They are the names Kvasir has always used, so what was saved before keeps working.
/// </summary>
public static class ConfluenceSettings
{
    /// <summary>The site name: the first part of <c>name.atlassian.net</c>.</summary>
    public const string SiteKey = "confluenceSite";

    /// <summary>The Atlassian account email that goes with the API token.</summary>
    public const string EmailKey = "confluenceEmail";

    /// <summary>The page or folder new pages are created under: a link or an id.</summary>
    public const string ParentKey = "planningParent";

    /// <summary>In the browser: the API token.</summary>
    public const string ApiTokenSecret = "confluence-api-token";

    public static string? Site(KvasirSettings settings) => Get(settings, SiteKey);

    public static string? Email(KvasirSettings settings) => Get(settings, EmailKey);

    public static string? Parent(KvasirSettings settings) => Get(settings, ParentKey);

    private static string? Get(KvasirSettings settings, string name)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Get(name);
    }
}
