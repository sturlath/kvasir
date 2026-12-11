using System.Text.RegularExpressions;
using Bunit;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Integrations.Web;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Hosting;
using Kvasir.Web.Modules;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// A copy of Kvasir can leave a tool out with <c>Kvasir:Modules:{id}</c> set to false. A module that
/// is off adds no service, and Kvasir still does everything it does on its own.
/// </summary>
public sealed class ModuleSwitchTests
{
    internal static IConfiguration Switches(params (string Id, string? Value)[] switches) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(switches.Select(s => KeyValuePair.Create($"{ModuleCatalog.SwitchSection}:{s.Id}", s.Value)))
            .Build();

    internal static IConfiguration EveryModuleOff() => Switches([.. ModuleCatalog.All.Select(m => (m.Id, (string?)"false"))]);

    private static ServiceCollection LocalServices(IConfiguration? configuration)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(A.Fake<IJSRuntime>());
        services.AddKvasirCore(configuration);
        services.AddKvasirLocal();
        return services;
    }

    /// <summary>The services that carry a module's name: its own types, and the client that calls its tool.</summary>
    private static List<string> ServicesOf(IServiceCollection services, KvasirModule module)
    {
        var words = module.Words.Select(w => new Regex(w, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5))).ToList();
        return [.. services
            .SelectMany(d => new[] { d.ServiceType.FullName, d.ImplementationType?.FullName })
            .Where(name => name is not null && words.Exists(w => w.IsMatch(name)))
            .Select(name => name!)
            .Distinct()];
    }

    [Fact]
    public void Every_module_is_offered_unless_it_is_switched_off()
    {
        var ids = ModuleCatalog.All.Select(m => m.Id).ToList();
        ids.Count.ShouldBeGreaterThan(1);

        ModuleCatalog.Enabled(null).ShouldBe(ModuleCatalog.All);
        ModuleCatalog.Enabled(Switches()).ShouldBe(ModuleCatalog.All);
        ModuleCatalog.Enabled(Switches((ids[0], "true"), (ids[1], ""))).ShouldBe(ModuleCatalog.All);
        ModuleCatalog.Enabled(Switches((ids[0], "false"))).Select(m => m.Id).ShouldBe(ids.Skip(1));
        ModuleCatalog.Enabled(Switches((ids[0].ToUpperInvariant(), " False "))).Select(m => m.Id).ShouldBe(ids.Skip(1), "names and values are read in any casing");
        ModuleCatalog.Enabled(EveryModuleOff()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("no")]
    [InlineData("0")]
    [InlineData("off")]
    [InlineData("flase")]
    public void A_switch_that_is_neither_true_nor_false_stops_the_app(string value)
    {
        var id = ModuleCatalog.All[0].Id;

        var error = Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddKvasirCore(Switches((id, value))));

        error.Message.ShouldBe($"'Kvasir:Modules:{id}' must be true or false, not '{value}'.");
    }

    [Fact]
    public void A_switch_for_a_module_that_does_not_exist_stops_the_app()
    {
        var error = Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddKvasirCore(Switches(("no-such-tool", "false"))));

        error.Message.ShouldStartWith("'Kvasir:Modules:no-such-tool' names no module. The modules are: ");
        foreach (var module in ModuleCatalog.All)
        {
            error.Message.ShouldContain(module.Id);
        }
    }

    [Fact]
    public void A_module_that_is_off_adds_no_service_and_the_others_stay()
    {
        foreach (var off in ModuleCatalog.All)
        {
            var services = LocalServices(Switches((off.Id, "false")));

            ServicesOf(services, off).ShouldBeEmpty($"{off.Name} is switched off");
            foreach (var other in ModuleCatalog.All.Where(m => m.Id != off.Id))
            {
                ServicesOf(services, other).ShouldNotBeEmpty($"{other.Name} is still on");
            }

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            using var scope = provider.CreateScope();
            scope.ServiceProvider.GetServices<IToolConnection>().Select(c => c.Id)
                .ShouldBe(ModuleCatalog.All.Where(m => m.Id != off.Id).Select(m => m.Id));
            scope.ServiceProvider.GetServices<IExportDestination>().Select(d => d.Id).ShouldNotContain(off.Id);
            scope.ServiceProvider.GetServices<IIdeaImport>().Select(i => i.Id).ShouldNotContain(off.Id);
            scope.ServiceProvider.GetServices<ILinkContextProvider>().Select(p => p.Id).ShouldNotContain(off.Id);
            scope.ServiceProvider.GetServices<IExportHandover>().Select(h => h.Id).ShouldNotContain(off.Id);
        }
    }

    [Fact]
    public void With_every_module_off_Kvasir_still_builds_all_it_needs_and_offers_the_download()
    {
        var services = LocalServices(EveryModuleOff());
        foreach (var module in ModuleCatalog.All)
        {
            ServicesOf(services, module).ShouldBeEmpty();
        }

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetServices<IToolConnection>().ShouldBeEmpty();
        scope.ServiceProvider.GetServices<IIdeaImport>().ShouldHaveSingleItem().ShouldBeOfType<WebPageImport>("a public web page needs no tool");
        scope.ServiceProvider.GetServices<ILinkContextProvider>().ShouldHaveSingleItem().ShouldBeOfType<WebContextProvider>("public web pages need no tool");
        scope.ServiceProvider.GetServices<IExportHandover>().ShouldBeEmpty();
        scope.ServiceProvider.GetServices<IExportDestination>().ShouldHaveSingleItem().ShouldBeOfType<DownloadDestination>();
        scope.ServiceProvider.GetRequiredService<FeatureWorkspace>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<FeatureStarter>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<IdeaImporter>().ShouldNotBeNull();
        scope.ServiceProvider.GetRequiredService<ContextSourceService>().HasLinkProviders.ShouldBeTrue();
    }

    [Fact]
    public void Reading_public_web_pages_can_be_switched_off()
    {
        var off = new ConfigurationBuilder().AddInMemoryCollection([KeyValuePair.Create(KvasirServices.WebPagesSwitch, (string?)"false")]).Build();

        var services = LocalServices(off);
        services.Where(d => d.ServiceType == typeof(ILinkContextProvider)).Select(d => d.ImplementationType).ShouldNotContain(typeof(WebContextProvider));
        services.Where(d => d.ServiceType == typeof(IWebPageClient)).ShouldBeEmpty();

        new ServiceCollection().AddWebPages(null)
            .Where(d => d.ServiceType == typeof(ILinkContextProvider)).ShouldHaveSingleItem().ImplementationType.ShouldBe(typeof(WebContextProvider));
    }

    [Fact]
    public void A_web_pages_switch_that_is_neither_true_nor_false_stops_Kvasir_from_starting()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([KeyValuePair.Create(KvasirServices.WebPagesSwitch, (string?)"no")]).Build();

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddWebPages(configuration))
            .Message.ShouldBe("Kvasir:Context:WebPages must be true or false, not \"no\".");
    }
}

/// <summary>
/// The pages of a copy of Kvasir that offers no tool at all. The user had connected Aha, Azure DevOps, GitHub,
/// GitLab and Confluence and switched the EGM file on before the modules were switched off, so their settings
/// and keys are still there: nothing of it shows,
/// and no page tells them to connect something that cannot be connected.
/// </summary>
public sealed class PagesWithEveryModuleOffTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private void Wire(KvasirMode mode = KvasirMode.Local)
    {
        H.ConnectAha().ConnectConfluence().ConnectAdo().ConnectGitHub().ConnectGitLab();
        Kvasir.Web.Modules.Egm.EgmSettings.SetFile(H.Settings.Current, on: true);
        H.UseModules(Context.Services, ModuleSwitchTests.EveryModuleOff());
        Context.Services.AddSingleton(A.Fake<IModelProviderFactory>());
        Context.Services.AddSingleton(new KvasirRuntime(mode));
    }

    private void ShouldOfferNoTool(string markup, string where)
    {
        ShouldNameNoTool(markup, where);
        markup.ShouldNotContain("connect a tool", Case.Insensitive);
        markup.ShouldNotContain("connect that tool", Case.Insensitive);
        markup.ShouldNotContain("tool you connect", Case.Insensitive);
        markup.ShouldNotContain("Connections");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
        A.CallTo(H.Ado).MustNotHaveHappened();
        A.CallTo(H.GitHub).MustNotHaveHappened();
        A.CallTo(H.GitLab).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public void Settings_has_no_connections(KvasirMode mode)
    {
        Wire(mode);

        var cut = Context.Render<Settings>();

        cut.FindAll("#connections").ShouldBeEmpty();
        cut.FindAll("h2").Select(h => h.TextContent).ShouldBe(
            mode == KvasirMode.Hosted ? ["Language", "Appearance", "About"] : ["AI provider", "Where features are saved", "Language", "Appearance", "About"]);

        // The words on the page, without the folder path in a field (a path may hold any letters).
        ShouldOfferNoTool(string.Join(" ", cut.FindAll("h1, #privacy, section, .setup-actions").Select(e => e.TextContent)), "Settings");
        cut.Find("#privacy").TextContent.ShouldNotContain("A tool is used", Case.Sensitive, "with nothing to connect, the note says nothing about tools or keys");
        cut.Find("#privacy").TextContent.ShouldNotContain("Keys and tokens");
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public async Task The_features_page_starts_a_feature_and_picks_up_pasted_text_without_any_tool(KvasirMode mode)
    {
        Wire(mode);

        var cut = Context.Render<Board>();

        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Loading…"), Patience);
        ButtonTexts(cut.Find(".new-feature-col")).ShouldBe(["+ New feature", "or pick up an existing feature", "or open a brief someone shared"]);
        cut.FindAll(".import-panel").ShouldBeEmpty();

        await ClickAsync(Button(cut, "or pick up an existing feature"));
        cut.Find("label[for=pick-up-input]").TextContent.Trim().ShouldBe("or paste its text");
        cut.FindAll("#pick-up-link").ShouldHaveSingleItem("a link to a public page needs no tool");
        ShouldOfferNoTool(string.Join(" ", cut.FindAll(".new-feature-col, .import-panel, .empty, .board").Select(e => e.OuterHtml)), "The Features page");

        cut.Find("#pick-up-input").Input("Reminder texts for parcels\nRecipients forget to collect parcels.");
        await cut.Find("form.pick-up-text").SubmitAsync();
        cut.WaitForAssertion(() => cut.FindAll(".import-preview").ShouldHaveSingleItem(), Patience);
        cut.FindAll(".pick-up-role input")[0].Change(true);
        cut.WaitForAssertion(() => cut.Find(".new-context").TextContent.ShouldContain("Add files"), Patience);
        cut.Find(".new-context .link-hint").TextContent.ShouldStartWith("Kvasir reads public web pages (https links).", Case.Sensitive, "public web pages need no tool");
        ShouldOfferNoTool(cut.Find(".new-context").OuterHtml, "The context step");
        await CreateFeatureAsync(cut);

        var summary = (await H.Store.ListAsync(Ct)).ShouldHaveSingleItem();
        (await H.StoredAsync(summary.Slug)).Materials.ShouldHaveSingleItem().Title.ShouldBe("Pasted text");
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public void The_help_page_explains_Kvasir_without_any_tool(KvasirMode mode)
    {
        Wire(mode);

        var cut = Context.Render<HowItWorks>();

        var text = string.Join(" ", cut.Find("article.help").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        text.ShouldContain("At the end you export the brief: read, copy or download it as Markdown files.");
        text.ShouldContain("As files: the brief as Markdown files that you can read in Kvasir, copy or download:");
        text.ShouldContain("Each feature can have context of its own: documents you upload and links to public web pages. When you create a feature");
        cut.FindAll(".help-place, .help-import").ShouldBeEmpty();
        ShouldOfferNoTool(cut.Markup, "How it works");
    }

    [Fact]
    public async Task The_export_step_offers_the_download_and_nothing_else()
    {
        Wire();
        var workspace = await OpenAsync(session => H.Confirm(session, BriefSection.Goals, "Operators see the weight on screen."));

        var cut = Context.Render<ExportView>(p => p.Add(x => x.Workspace, workspace));

        cut.WaitForAssertion(() => cut.FindAll("li.brief-file code").Select(c => c.TextContent).ShouldBe(["brief.md", "planning-page.md"]), Patience);
        cut.FindAll("fieldset.share-choice").ShouldBeEmpty("files are the only way to share, so there is nothing to choose");
        cut.FindAll("[role=tab]").ShouldBeEmpty();
        cut.FindAll(".connect-hint").ShouldBeEmpty("there is no tool to connect");
        cut.FindAll("a[href='/settings']").ShouldBeEmpty();
        cut.FindAll("#handover").ShouldBeEmpty("no tool takes the brief on");
        cut.Find(".send-brief").ShouldNotBeNull("the file for someone who uses Kvasir goes with the files");
        ShouldOfferNoTool(cut.Markup, "The Export step");
    }

    [Fact]
    public async Task The_steps_bar_and_the_context_panel_say_nothing_about_tools()
    {
        Wire();

        var rail = Context.Render<StageRail>(p => p.Add(x => x.Current, Stage.Interview).Add(x => x.Viewing, Stage.Interview));
        var workspace = await OpenAsync();
        var context = Context.Render<FeatureContextPanel>(p => p.Add(x => x.Workspace, workspace));

        rail.FindAll("button.stage-btn").Select(b => b.GetAttribute("title")).Last().ShouldBe("Read or download the finished brief as files");
        rail.FindAll(".stage-end").ShouldBeEmpty();
        context.WaitForAssertion(() => context.FindAll("#import-source").ShouldNotBeEmpty(), Patience);
        context.WaitForAssertion(() => context.FindAll("#context-add .link-hint").ShouldNotBeEmpty(), Patience);
        ShouldOfferNoTool(rail.Markup + context.Markup, "The steps bar and the context panel");
    }

    [Fact]
    public async Task A_source_that_holds_links_from_a_tool_that_is_now_off_still_lists_them_and_reads_nothing()
    {
        Wire();
        var now = H.Clock.GetUtcNow();
        var source = new ContextSource { Id = Guid.NewGuid().ToString("N"), Name = "Plant handbook", CreatedAt = now, UpdatedAt = now };
        var item = new SourceItem { Id = source.NewItemId(), Kind = "some-tool-page", Reference = "111", Label = "Weighing", Site = "acme", AddedAt = now };
        source.Items.Add(item);
        var key = source.NewDocumentKey();
        source.Documents.Add(new SourceDocumentInfo { Key = key, ItemId = item.Id, Title = "Weighing", Origin = "somewhere", FetchedAt = now, Chars = 9 });
        await H.Sources.WriteDocumentAsync(source.Id, key, "Old text.", Ct);
        await H.Sources.SaveAsync(source, Ct);

        var workspace = await OpenAsync(s => s.ContextSourceIds = [source.Id]);
        var cut = Context.Render<FeatureContextPanel>(p => p.Add(x => x.Workspace, workspace));

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").Count.ShouldBe(1), Patience);
        var card = cut.Find("article.source-card");
        card.QuerySelector("ul.source-items li")!.TextContent.ShouldContain("Weighing");
        card.QuerySelector("ul.source-items .chip")!.TextContent.ShouldBe("Link");
        ButtonTexts(card).ShouldNotContain("Refresh", "nothing here can read the link again");
        card.QuerySelectorAll("form").ShouldBeEmpty("links are added below the cards");
        ShouldOfferNoTool(card.OuterHtml, "A source card");

        // The stored text is still context for a feature, as it was.
        var loaded = await H.Contexts.LoadAsync([source.Id], Ct);
        loaded.LookupDocuments.ShouldHaveSingleItem().Document.Title.ShouldBe("Weighing");
    }
}
