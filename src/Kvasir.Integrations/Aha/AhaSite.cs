namespace Kvasir.Integrations;

/// <summary>Where Aha accounts live: <c>name.aha.io</c>.</summary>
public static class AhaSite
{
    public static SiteSuffix Suffix { get; } = new("aha.io");
}
