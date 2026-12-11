using Kvasir.AI.Challenge;
using Kvasir.AI.Gaps;
using Kvasir.AI.Interview;
using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Kvasir.Core.Brief;
using Kvasir.Core.Context;
using Kvasir.Core.Knowledge;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Kvasir.Integrations.Web;
using Kvasir.Web.Modules;
using Kvasir.Web.Services;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kvasir.Web.Hosting;

/// <summary>How this copy of Kvasir runs.</summary>
public enum KvasirMode
{
    /// <summary>On one person's computer: no sign-in, features in a folder, the AI they chose.</summary>
    Local,

    /// <summary>As a shared service: sign-in, each user's data kept apart, one configured AI.</summary>
    Hosted,
}

/// <summary>The two service sets. Nothing in the hosted set reads a file from the server's own profile.</summary>
public static class KvasirServices
{
    public const string ModeKey = "Kvasir:Mode";

    public static KvasirMode ReadMode(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var value = configuration[ModeKey];
        return string.IsNullOrWhiteSpace(value)
            ? KvasirMode.Local
            : Enum.TryParse<KvasirMode>(value, ignoreCase: true, out var mode)
                ? mode
                : throw new InvalidOperationException($"'{ModeKey}' must be Local or Hosted, not '{value}'.");
    }

    /// <summary>Services both modes share. They hold no user data.</summary>
    /// <param name="services">The app's services.</param>
    /// <param name="configuration">Says which tool modules are off; without it every module is offered.</param>
    public static IServiceCollection AddKvasirCore(this IServiceCollection services, IConfiguration? configuration = null)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(AppInfo.From(typeof(AppInfo).Assembly));
        services.AddSingleton(_ => new ContentLibrary(AppContext.BaseDirectory));
        services.AddSingleton<BriefEditor>();

        services.AddScoped<FeatureContextLoader>();
        services.AddScoped<InterviewEngine>();
        services.AddScoped<GapsEngine>();
        services.AddScoped<ChallengeEngine>();
        services.AddScoped<IUploadContextProvider, FileContextProvider>();
        services.AddScoped<ContextSourceService>();
        services.AddScoped<FeatureStarter>();
        services.AddScoped<FeatureWorkspace>();
        services.AddScoped<SettingsChanged>();

        services.TryAddScoped<ProtectedLocalStorage>();
        services.AddScoped<IUserSecrets, BrowserUserSecrets>();

        // What works with no tool at all: a file to download, and the code that starts a feature from
        // an import. Then the tools, each through its module.
        services.AddScoped<IExportDestination, DownloadDestination>();
        services.AddSingleton<IBriefFile, BriefFile>();
        services.AddSingleton<IBriefFile, PlanningPageFile>();
        services.AddSingleton<IBriefFile, DeveloperPlanFile>();
        services.AddScoped<IdeaImporter>();
        services.AddScoped<ReceivedImporter>();
        services.AddKvasirModules(configuration);
        services.AddWebPages(configuration);
        return services;
    }

    /// <summary>
    /// Public web pages, read when the user adds a link or picks up a feature from one. Registered after the modules, so a tool the
    /// user connected still reads its own links. An operator can switch it off with <see cref="WebPagesSwitch"/>.
    /// </summary>
    public static IServiceCollection AddWebPages(this IServiceCollection services, IConfiguration? configuration)
    {
        if (!WebPagesOn(configuration))
        {
            return services;
        }

#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers is marked experimental; it is the supported way to opt a client out.
        services.AddHttpClient<IWebPageClient, WebPageClient>()
            .RemoveAllResilienceHandlers()
            .ConfigurePrimaryHttpMessageHandler(WebPageClient.CreateHandler);
#pragma warning restore EXTEXP0001
        services.AddScoped<ILinkContextProvider, WebContextProvider>();
        services.AddScoped<IIdeaImport, WebPageImport>();
        return services;
    }

    /// <summary>The switch that lets Kvasir read public web pages a user links to. On unless set to false.</summary>
    public const string WebPagesSwitch = "Kvasir:Context:WebPages";

    private static bool WebPagesOn(IConfiguration? configuration)
    {
        var value = configuration?[WebPagesSwitch];
        if (value is null)
        {
            return true;
        }

        return bool.TryParse(value, out var on)
            ? on
            : throw new InvalidOperationException($"{WebPagesSwitch} must be true or false, not \"{value}\".");
    }

    /// <summary>
    /// Local mode only, optional: a folder for this copy's settings and context, in place of the
    /// user's profile. For a second copy on the same computer, such as one to try things in.
    /// </summary>
    public const string DataFolderKey = "Kvasir:DataFolder";

    /// <summary>The folder <see cref="DataFolderKey"/> names, or null when it is not set.</summary>
    public static string? DataFolder(IConfiguration? configuration)
    {
        var value = configuration?[DataFolderKey];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Path.IsPathFullyQualified(value)
            ? Path.GetFullPath(value)
            : throw new InvalidOperationException($"'{DataFolderKey}' must be a full path to a folder, not '{value}'.");
    }

    /// <summary>One person on their own computer.</summary>
    public static IServiceCollection AddKvasirLocal(this IServiceCollection services, IConfiguration? configuration = null)
    {
        var data = DataFolder(configuration);
        services.AddSingleton(_ => new SettingsStore(data is null ? SettingsStore.DefaultPath : Path.Combine(data, "settings.json")));
        services.AddSingleton<IUserSettingsStore>(sp => sp.GetRequiredService<SettingsStore>());
        services.AddSingleton<IUserContext, LocalUserContext>();
        services.AddSingleton<IFeatureStore, SettingsFeatureStore>();
        services.AddSingleton<IContextSourceStore>(sp =>
            new FolderContextSourceStore(data is null ? FolderContextSourceStore.DefaultRoot : Path.Combine(data, "sources"), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IModelProviderFactory, ModelProviderFactory>();

        // The key ring that encrypts the browser-stored secrets. On Windows it is kept under the
        // user's profile and protected by their Windows account.
        services.AddDataProtection().SetApplicationName("Kvasir");
        return services;
    }
}
