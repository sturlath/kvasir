using Kvasir.Core.Publish;

namespace Kvasir.Web.Modules.Egm;

/// <summary>
/// The Elephant-Goldfish Model (https://egm.dev), as a module: a switch in Settings and a file with
/// each feature. EGM runs in the developers' coding agent, not in Kvasir, so there is no client and
/// no key, and nothing is ever sent. The file's text is built in <c>Kvasir.Core/Publish/Egm</c>.
/// </summary>
public static class EgmModule
{
    public static KvasirModule Definition { get; } = new(
        EgmConnection.ModuleId,
        "Egm",
        ["(?<![A-Za-z])(?:EGM|Egm|egm)(?![a-z])", "[Gg]oldfish"],
        Register);

    private static void Register(IServiceCollection services)
    {
        services.AddScoped<EgmConnection>();
        services.AddScoped<IToolConnection>(sp => sp.GetRequiredService<EgmConnection>());
        services.AddSingleton<IBriefFile, EgmConceptBriefFile>();
        services.AddScoped<IExportHandover, EgmHandover>();
    }
}
