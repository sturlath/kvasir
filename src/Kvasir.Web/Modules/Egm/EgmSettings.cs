using Kvasir.Core.Settings;

namespace Kvasir.Web.Modules.Egm;

/// <summary>The name the EGM module's one value is kept under in the user's settings.</summary>
public static class EgmSettings
{
    /// <summary>
    /// "false" when the user switched the EGM concept brief off. The file is on by default, so the
    /// hand-over to developers shows in every Export step; an earlier version wrote "true" for on.
    /// </summary>
    public const string FileKey = "egmFile";

    public static bool FileOn(KvasirSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return !bool.TryParse(settings.Get(FileKey), out var on) || on;
    }

    public static void SetFile(KvasirSettings settings, bool on)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Set(FileKey, on ? null : "false");
    }
}
