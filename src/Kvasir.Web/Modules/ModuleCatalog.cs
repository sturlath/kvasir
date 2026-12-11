using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.AzureDevOps;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Modules.Egm;
using Kvasir.Web.Modules.GitHub;
using Kvasir.Web.Modules.GitLab;

namespace Kvasir.Web.Modules;

/// <summary>The one list of the tools Kvasir can work with. To add a tool, add its module here.</summary>
public static class ModuleCatalog
{
    /// <summary>
    /// Where a copy of Kvasir says which tools it offers: <c>Kvasir:Modules:{id}</c> set to
    /// <c>false</c> leaves that tool out. A tool that is not mentioned is offered.
    /// </summary>
    public const string SwitchSection = "Kvasir:Modules";

    public static IReadOnlyList<KvasirModule> All { get; } = [AhaModule.Definition, AdoModule.Definition, ConfluenceModule.Definition, EgmModule.Definition, GitHubModule.Definition, GitLabModule.Definition];

    /// <summary>
    /// The modules this copy of Kvasir offers. A switch that is not <c>true</c> or <c>false</c>, or
    /// that names no module, stops the app: a typing mistake must not leave a tool on that someone
    /// meant to turn off.
    /// </summary>
    public static IReadOnlyList<KvasirModule> Enabled(IConfiguration? configuration)
    {
        if (configuration is null)
        {
            return All;
        }

        var known = string.Join(", ", All.Select(m => m.Id));
        var off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in configuration.GetSection(SwitchSection).GetChildren())
        {
            if (!All.Any(m => string.Equals(m.Id, entry.Key, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"'{SwitchSection}:{entry.Key}' names no module. The modules are: {known}.");
            }

            if (string.IsNullOrWhiteSpace(entry.Value))
            {
                continue;
            }

            if (!bool.TryParse(entry.Value.Trim(), out var on))
            {
                throw new InvalidOperationException($"'{SwitchSection}:{entry.Key}' must be true or false, not '{entry.Value}'.");
            }

            if (!on)
            {
                off.Add(entry.Key);
            }
        }

        return [.. All.Where(m => !off.Contains(m.Id))];
    }

    /// <summary>Adds the services of every module this copy of Kvasir offers. A module that is off adds nothing.</summary>
    public static IServiceCollection AddKvasirModules(this IServiceCollection services, IConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        foreach (var module in Enabled(configuration))
        {
            module.Register(services);
        }

        return services;
    }
}
