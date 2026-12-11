using Kvasir.Core.Settings;

namespace Kvasir.Web.Modules.Aha;

/// <summary>
/// The names Aha's values are kept under: in the user's settings, in their browser and with a
/// feature. They are the names Kvasir has always used, so what was saved before keeps working.
/// </summary>
public static class AhaSettings
{
    /// <summary>In the settings: the account name, the first part of <c>name.aha.io</c>.</summary>
    public const string SiteKey = "ahaSite";

    /// <summary>In the browser: the API key.</summary>
    public const string ApiKeySecret = "aha-api-key";

    /// <summary>With a feature: the key of the Aha feature it was imported from.</summary>
    public const string FeatureKeyExtra = "ahaKey";

    /// <summary>In the settings: "true" when the user wants the Aha fields as a file with each feature. Left out when off.</summary>
    public const string FileKey = "ahaFile";

    public static string? Site(KvasirSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Get(SiteKey);
    }

    /// <summary>True when the user wants <c>aha-feature.md</c> with each feature. It needs no connection.</summary>
    public static bool FileOn(KvasirSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return bool.TryParse(settings.Get(FileKey), out var on) && on;
    }

    public static void SetFile(KvasirSettings settings, bool on)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Set(FileKey, on ? "true" : null);
    }
}
