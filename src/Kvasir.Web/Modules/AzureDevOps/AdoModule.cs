using Kvasir.Core.Context;
using Kvasir.Integrations;

namespace Kvasir.Web.Modules.AzureDevOps;

/// <summary>
/// Azure DevOps, as a module: a connection in Settings, reading a work item by its link when a
/// feature is picked up, and work items as context. It only reads. The client that calls Azure DevOps is in
/// <c>Kvasir.Integrations/AzureDevOps</c>.
/// </summary>
public static class AdoModule
{
    public static KvasirModule Definition { get; } = new(
        AdoConnection.ModuleId,
        "AzureDevOps",
        [@"[Aa]zure ?[Dd]ev[Oo]ps", @"\bADO\b", @"\b[Aa]do(?=[A-Z])", @"dev\.azure\.com", @"visualstudio\.com"],
        Register);

    private static void Register(IServiceCollection services)
    {
        services.AddToolClient<IAdoClient, AdoClient>();
        services.AddScoped<AdoConnection>();
        services.AddScoped<IToolConnection>(sp => sp.GetRequiredService<AdoConnection>());
        services.AddScoped<AdoImport>();
        services.AddScoped<IIdeaImport>(sp => sp.GetRequiredService<AdoImport>());
        services.AddScoped<ILinkContextProvider, AdoContextProvider>();
    }
}
