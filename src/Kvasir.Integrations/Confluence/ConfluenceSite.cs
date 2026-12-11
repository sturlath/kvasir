namespace Kvasir.Integrations;

/// <summary>Where Confluence Cloud sites live: <c>name.atlassian.net</c>.</summary>
public static class ConfluenceSite
{
    public static SiteSuffix Suffix { get; } = new("atlassian.net");
}
