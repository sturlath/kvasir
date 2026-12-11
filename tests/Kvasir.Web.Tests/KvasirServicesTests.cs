using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Context;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Kvasir.Web.Hosting;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.AzureDevOps;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Modules.GitHub;
using Kvasir.Web.Modules.GitLab;
using Kvasir.Web.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.JSInterop;
using Shouldly;

namespace Kvasir.Web.Tests;

public sealed class KvasirServicesTests
{
    private static IConfiguration Configuration(string? mode) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [KvasirServices.ModeKey] = mode })
            .Build();

    [Theory]
    [InlineData(null, KvasirMode.Local)]
    [InlineData("", KvasirMode.Local)]
    [InlineData("  ", KvasirMode.Local)]
    [InlineData("Local", KvasirMode.Local)]
    [InlineData("hosted", KvasirMode.Hosted)]
    [InlineData("Hosted", KvasirMode.Hosted)]
    public void The_mode_is_read_from_configuration_and_is_local_when_missing(string? value, KvasirMode expected) =>
        KvasirServices.ReadMode(Configuration(value)).ShouldBe(expected);

    [Theory]
    [InlineData("cloud")]
    [InlineData("yes")]
    public void A_mode_that_is_neither_local_nor_hosted_stops_the_app(string value) =>
        Should.Throw<InvalidOperationException>(() => KvasirServices.ReadMode(Configuration(value)))
            .Message.ShouldContain(value);

    [Fact]
    public void The_local_set_gives_one_user_their_folders_and_their_own_AI()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKvasirCore();
        services.AddKvasirLocal();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IFeatureStore>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<IUserSettingsStore>().ShouldBeOfType<SettingsStore>();
        scope.ServiceProvider.GetRequiredService<IContextSourceStore>().ShouldBeOfType<FolderContextSourceStore>();
        scope.ServiceProvider.GetRequiredService<IModelProviderFactory>().ShouldNotBeNull();
        var user = scope.ServiceProvider.GetRequiredService<IUserContext>();
        user.ShouldBeOfType<LocalUserContext>();
        user.IsHosted.ShouldBeFalse();
    }

    [Fact]
    public void A_second_copy_keeps_its_settings_and_context_in_a_folder_of_its_own()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [KvasirServices.DataFolderKey] = folder }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKvasirCore();
        services.AddKvasirLocal(configuration);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        provider.GetRequiredService<SettingsStore>().Path.ShouldBe(Path.Combine(folder, "settings.json"));
        KvasirServices.DataFolder(null).ShouldBeNull();
        var relative = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [KvasirServices.DataFolderKey] = "somewhere" }).Build();
        Should.Throw<InvalidOperationException>(() => KvasirServices.DataFolder(relative)).Message.ShouldContain("must be a full path");
    }

    // ---- Modules

    /// <summary>The local set, with a stand-in for the browser so that what reads browser storage can be built.</summary>
    private static ServiceProvider LocalProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(A.Fake<IJSRuntime>());
        services.AddKvasirCore();
        services.AddKvasirLocal();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Fact]
    public void A_file_to_download_is_always_a_place_and_comes_first()
    {
        using var provider = LocalProvider();
        using var scope = provider.CreateScope();

        var places = scope.ServiceProvider.GetServices<IExportDestination>().ToList();

        places.Select(p => p.Id).ShouldBe(["download", "aha", "confluence"]);
        places[0].ShouldBeOfType<DownloadDestination>();
        places.Select(p => p.Id).ShouldBeUnique();
    }

    [Fact]
    public void Every_part_a_module_adds_shows_a_component_of_the_kind_the_page_expects()
    {
        using var provider = LocalProvider();
        using var scope = provider.CreateScope();
        var moduleIds = ModuleCatalog.All.Select(m => m.Id).ToList();

        var places = scope.ServiceProvider.GetServices<IExportDestination>().ToList();
        var connections = scope.ServiceProvider.GetServices<IToolConnection>().ToList();
        var imports = scope.ServiceProvider.GetServices<IIdeaImport>().ToList();

        places.ShouldAllBe(p => typeof(ExportTabBase).IsAssignableFrom(p.Tab));
        connections.ShouldAllBe(c => typeof(ConnectionPanelBase).IsAssignableFrom(c.Panel));

        connections.Select(c => c.Id).ShouldBe(moduleIds, "every module has one row under Connections, and nothing else has one");
        places.Select(p => p.Id).Where(id => id != DownloadDestination.DestinationId).ShouldBeSubsetOf(moduleIds);
        imports.Select(i => i.Id).Where(id => id != WebPageImport.ImportId).ShouldBeSubsetOf(moduleIds);
        imports.Select(i => i.Id).ShouldBe(["aha", "azure-devops", "confluence", "github", "gitlab", WebPageImport.ImportId], "the web page reader comes last, so a tool reads its own links");
    }

    [Fact]
    public void A_modules_connection_is_one_object_whichever_way_it_is_asked_for()
    {
        using var provider = LocalProvider();
        using var scope = provider.CreateScope();
        var connections = scope.ServiceProvider.GetServices<IToolConnection>().ToList();

        connections.ShouldContain(scope.ServiceProvider.GetRequiredService<AhaConnection>());
        connections.ShouldContain(scope.ServiceProvider.GetRequiredService<ConfluenceConnection>());
        connections.ShouldContain(scope.ServiceProvider.GetRequiredService<AdoConnection>());
        scope.ServiceProvider.GetServices<IIdeaImport>().ShouldContain(scope.ServiceProvider.GetRequiredService<AhaImport>());
        scope.ServiceProvider.GetServices<IIdeaImport>().ShouldContain(scope.ServiceProvider.GetRequiredService<AdoImport>());
        connections.ShouldContain(scope.ServiceProvider.GetRequiredService<GitHubConnection>());
        scope.ServiceProvider.GetServices<IIdeaImport>().ShouldContain(scope.ServiceProvider.GetRequiredService<GitHubImport>());
        connections.ShouldContain(scope.ServiceProvider.GetRequiredService<GitLabConnection>());
        scope.ServiceProvider.GetServices<IIdeaImport>().ShouldContain(scope.ServiceProvider.GetRequiredService<GitLabImport>());
        scope.ServiceProvider.GetServices<IIdeaImport>().OfType<ConfluenceImport>().ShouldHaveSingleItem();
        scope.ServiceProvider.GetServices<ILinkContextProvider>().Select(p => p.Id).ShouldBe(["aha", "azure-devops", "confluence", "github", "gitlab", "web"], "the web reader comes last, so a tool reads its own links");
        scope.ServiceProvider.GetRequiredService<ConfluencePublisher>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<IdeaImporter>().ShouldNotBeNull();
    }

    // ---- Hosted

    private static WebApplicationBuilder HostedBuilder(string environment)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [KvasirServices.ModeKey] = "Hosted",
            ["Kvasir:Auth:Mode"] = "Dev",
            ["ConnectionStrings:kvasir"] = "Server=localhost;Database=KvasirTests;Integrated Security=true;TrustServerCertificate=true",
        });
        return builder;
    }

    [Fact]
    public void The_hosted_set_keeps_each_users_data_in_SQL_and_reads_no_settings_file()
    {
        var builder = HostedBuilder(Environments.Development);

        builder.Services.AddKvasirCore();
        builder.AddKvasirHosted();

        var services = builder.Services;
        services.ShouldNotContain(d => d.ServiceType == typeof(SettingsStore));
        services.ShouldNotContain(d => d.ImplementationType == typeof(SettingsStore));
        Only(services, typeof(IUserSettingsStore)).ShouldBe((ServiceLifetime.Scoped, "SqlUserSettingsStore"));
        Only(services, typeof(IFeatureStore)).ShouldBe((ServiceLifetime.Scoped, "SqlFeatureStore"));
        Only(services, typeof(IContextSourceStore)).ShouldBe((ServiceLifetime.Scoped, "SqlContextSourceStore"));
        Only(services, typeof(IModelProviderFactory)).ShouldBe((ServiceLifetime.Scoped, "ConfiguredProviderFactory"));
        Only(services, typeof(IUserContext)).ShouldBe((ServiceLifetime.Scoped, "HostedUserContext"));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void The_fake_sign_in_refuses_to_start_outside_development(string environment)
    {
        var builder = HostedBuilder(environment);
        builder.Services.AddKvasirCore();

        Should.Throw<InvalidOperationException>(() => builder.AddKvasirHosted())
            .Message.ShouldContain("Development");
    }

    [Fact]
    public void The_hosted_set_needs_its_database()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:kvasir"] = "" });

        Should.Throw<InvalidOperationException>(() => builder.AddKvasirHosted())
            .Message.ShouldContain("ConnectionStrings:kvasir");
    }

    /// <summary>The one registration of a service: its lifetime and the name of the type that implements it.</summary>
    private static (ServiceLifetime Lifetime, string? Implementation) Only(IServiceCollection services, Type service)
    {
        var descriptor = services.Where(d => d.ServiceType == service).ShouldHaveSingleItem();
        return (descriptor.Lifetime, descriptor.ImplementationType?.Name);
    }
}
