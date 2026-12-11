namespace Kvasir.Web.Services;

/// <summary>
/// Tells the parts of the page that show a setting, such as the AI provider in the top bar, that the
/// settings were saved. One per circuit; it holds no settings and no user data, only the event.
/// </summary>
public sealed class SettingsChanged
{
    public event Action? Saved;

    /// <summary>Called after the settings were saved.</summary>
    public void Raise() => Saved?.Invoke();
}
