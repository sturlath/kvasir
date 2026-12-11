using Kvasir.Core.Context;
using Kvasir.Integrations;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// Confluence, as a module: a connection in Settings, a page created in the Export step, pages
/// read as context, and a page read to pick up a feature. The client that calls Confluence is in <c>Kvasir.Integrations/Confluence</c>,
/// and the page is built in <c>Kvasir.Core/Publish/Confluence</c>.
/// </summary>
public static class ConfluenceModule
{
    public static KvasirModule Definition { get; } = new(
        ConfluenceConnection.ModuleId,
        "Confluence",
        ["(?i)confluence", "(?i)atlassian"],
        Register);

    private static void Register(IServiceCollection services)
    {
        services.AddToolClient<IConfluenceClient, ConfluenceClient>();
        services.AddScoped<ConfluenceConnection>();
        services.AddScoped<IToolConnection>(sp => sp.GetRequiredService<ConfluenceConnection>());
        services.AddScoped<ConfluencePictures>();
        services.AddScoped<ConfluencePublisher>();
        services.AddScoped<ConfluencePageUpdater>();
        services.AddScoped<ConfluenceDesignPublisher>();
        services.AddScoped<IDesignShare, ConfluenceDesignShare>();
        services.AddScoped<IExportDestination, ConfluenceDestination>();
        services.AddScoped<ILinkContextProvider, ConfluenceContextProvider>();
        services.AddScoped<IIdeaImport, ConfluenceImport>();
    }
}
