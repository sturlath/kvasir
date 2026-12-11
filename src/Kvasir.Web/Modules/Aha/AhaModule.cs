using Kvasir.Core.Context;
using Kvasir.Core.Publish;
using Kvasir.Integrations;

namespace Kvasir.Web.Modules.Aha;

/// <summary>
/// Aha, as a module: a connection in Settings, copy blocks in the Export step, an import on the
/// Features page, and features as context. The client that calls Aha is in <c>Kvasir.Integrations/Aha</c>, and the text
/// for the copy blocks is built in <c>Kvasir.Core/Publish/Aha</c>.
/// </summary>
public static class AhaModule
{
    public static KvasirModule Definition { get; } = new(
        AhaConnection.ModuleId,
        "Aha",
        ["Aha(?![a-z])", "(?<![A-Za-z])aha(?![a-z])"],
        Register);

    private static void Register(IServiceCollection services)
    {
        services.AddToolClient<IAhaClient, AhaClient>();
        services.AddScoped<AhaConnection>();
        services.AddScoped<IToolConnection>(sp => sp.GetRequiredService<AhaConnection>());
        services.AddScoped<IExportDestination, AhaDestination>();
        services.AddSingleton<IBriefFile, AhaFeatureFile>();
        services.AddScoped<AhaImport>();
        services.AddScoped<IIdeaImport>(sp => sp.GetRequiredService<AhaImport>());
        services.AddScoped<ILinkContextProvider, AhaContextProvider>();
    }
}
