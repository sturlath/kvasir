using AngleSharp.Dom;
using Bunit;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Settings;
using Kvasir.Integrations;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Hosting;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.AzureDevOps;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Modules.Egm;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

public sealed class SettingsPageTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly IModelProviderFactory _providers = A.Fake<IModelProviderFactory>();

    private IRenderedComponent<Settings> Render(KvasirMode mode = KvasirMode.Local)
    {
        H.UseModules(Context.Services);
        Context.Services.AddSingleton(_providers);
        Context.Services.AddSingleton(new KvasirRuntime(mode));
        var cut = Context.Render<Settings>();
        cut.WaitForAssertion(() => cut.Find("#connections").TextContent.ShouldNotContain("Checking…"), Patience);
        return cut;
    }

    private static List<string> Headings(IRenderedComponent<Settings> cut) => [.. cut.FindAll("h2").Select(h => h.TextContent)];

    private static IElement Row(IRenderedComponent<Settings> cut, string toolId) => cut.Find($"#connection-{toolId}");

    private static string HeadOf(IRenderedComponent<Settings> cut, string toolId) =>
        string.Join(" ", Row(cut, toolId).QuerySelector(".connection-head")!.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static Task OpenAsync(IRenderedComponent<Settings> cut, string toolId) =>
        ClickAsync(Row(cut, toolId).QuerySelector(".connection-head button")!);

    private static IElement Field(IRenderedComponent<Settings> cut, string toolId, string label) =>
        Row(cut, toolId).QuerySelectorAll("label").Single(l => l.TextContent.Trim().StartsWith(label, StringComparison.Ordinal)).QuerySelector("input")!;

    private static IElement FeaturesFolder(IRenderedComponent<Settings> cut) =>
        cut.FindAll("label").Single(l => l.TextContent.Trim().StartsWith("Features folder", StringComparison.Ordinal)).QuerySelector("input")!;

    private static IElement RowButton(IRenderedComponent<Settings> cut, string toolId, string text) =>
        Row(cut, toolId).QuerySelectorAll("button").Single(b => b.TextContent.Trim() == text);

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public void The_page_opens_with_what_leaves_the_computer_set_apart(KvasirMode mode)
    {
        var cut = Render(mode);

        var note = cut.Find("#privacy");
        note.ClassList.ShouldContain("privacy-note");
        note.PreviousElementSibling!.ClassName.ShouldBe("settings-welcome", "it comes first, before any choice on the page");
        var lines = note.QuerySelectorAll("li").Select(l => l.TextContent).ToList();
        if (mode == KvasirMode.Local)
        {
            note.QuerySelector(".callout-lead")!.TextContent.ShouldBe("What leaves this computer.");
            lines.ShouldContain("Your features, your answers and the context you add stay on this computer.");
            lines.ShouldContain("The AI provider you choose receives the interview and the context the feature reads, to write Kvasir's questions and suggestions. Nothing else gets them.");
        }
        else
        {
            note.QuerySelector(".callout-lead")!.TextContent.ShouldBe("Who sees your work.");
            lines.ShouldContain("Your features, sources and settings are saved to your own account, and no other user can open them.");
            lines.ShouldContain("The AI this copy of Kvasir uses receives the interview and the context the feature reads, to write Kvasir's questions and suggestions.");
        }

        lines.ShouldContain("A tool is used only if you connect it. Kvasir reads from it with your own access, and writes to it only when you press a button for it, and then only to a page it created itself.");
        lines.ShouldContain("Keys and tokens are kept encrypted in this browser, never in a file, a database or a log.");
        lines[^1].ShouldBe("Kvasir sends nothing to the people who make it: no usage data and no reports.");
    }

    [Fact]
    public void On_your_own_computer_you_choose_the_AI_and_the_features_folder()
    {
        var cut = Render(KvasirMode.Local);

        Headings(cut).ShouldBe(["AI provider", "Where features are saved", "Connections", "Language", "Appearance", "About"]);
        cut.FindAll(".provider-card").Count.ShouldBe(3);
    }

    [Fact]
    public void In_the_shared_service_the_AI_and_the_folder_are_not_yours_to_choose()
    {
        var cut = Render(KvasirMode.Hosted);

        Headings(cut).ShouldBe(["Connections", "Language", "Appearance", "About"]);
        cut.FindAll(".provider-card").ShouldBeEmpty();
        cut.Markup.ShouldNotContain("Features folder");
        cut.Markup.ShouldContain("kept encrypted in this browser");
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public void With_nothing_connected_every_tool_is_one_closed_row_that_says_so(KvasirMode mode)
    {
        var cut = Render(mode);

        HeadOf(cut, "aha").ShouldBe("Aha · Not connected Connect");
        HeadOf(cut, "azure-devops").ShouldBe("Azure DevOps · Not connected Connect");
        HeadOf(cut, "confluence").ShouldBe("Confluence · Not connected Connect");
        HeadOf(cut, "egm").ShouldBe("Elephant-Goldfish Model (EGM) · On: concepts_brief.md is kept with each feature Change", "the hand-over file is on until the user switches it off");
        cut.Find("#connections").TextContent.ShouldContain("Kvasir works on its own");
        cut.FindAll("#connections input").ShouldBeEmpty("no panel is open until the user asks for one");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
        A.CallTo(_providers).MustNotHaveHappened();
        H.Settings.Saves.ShouldBe(0);
    }

    // ---- About and Appearance ----

    [Theory]
    [InlineData(KvasirMode.Local, "On this computer.")]
    [InlineData(KvasirMode.Hosted, "Hosted: your work is saved to your account.")]
    public void About_is_the_last_part_and_says_which_Kvasir_this_is(KvasirMode mode, string runs)
    {
        var cut = Render(mode);

        var about = cut.Find("#about");
        cut.FindAll("section")[^1].Id.ShouldBe("about");
        about.QuerySelector("#about-version")!.TextContent.ShouldBe("Kvasir 9.8.7 (build abc1234)");
        about.TextContent.ShouldContain(runs);
        about.TextContent.ShouldContain($"Format {Kvasir.Core.Sharing.KvasirFile.Format}.");
        about.QuerySelectorAll("a").ShouldBeEmpty("this build names no place for its source");
        ShouldNameNoTool(about.TextContent, "About");
    }

    [Fact]
    public void About_links_to_the_source_when_the_build_names_it_and_shows_no_commit_it_does_not_know()
    {
        Context.Services.AddSingleton(AppInfo.From("0.1.0", "https://example.org/someone/kvasir"));

        var cut = Render();

        cut.Find("#about-version").TextContent.ShouldBe("Kvasir 0.1.0");
        var link = cut.Find("#about-source");
        link.GetAttribute("href").ShouldBe("https://example.org/someone/kvasir");
        link.GetAttribute("target").ShouldBe("_blank");
        link.GetAttribute("rel").ShouldBe("noopener noreferrer");
        link.TextContent.ShouldBe("Source code and issues");
    }

    [Fact]
    public async Task The_look_is_read_from_the_browser_and_a_choice_is_applied_there_at_once()
    {
        Context.JSInterop.Setup<string?>("kvasir.theme.get").SetResult("dark");

        var cut = Render();

        IElement Choice(string value) => cut.Find($"#appearance input[value={value}]");
        cut.WaitForAssertion(() => Choice("dark").HasAttribute("checked").ShouldBeTrue(), Patience);
        cut.FindAll("#appearance label").Select(l => l.TextContent.Trim()).ShouldBe(["Same as this computer", "Light", "Dark"]);
        Context.JSInterop.Invocations.ShouldNotContain(i => i.Identifier == "kvasir.theme.set", "looking changes nothing");

        await Choice("light").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "light" });

        Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.theme.set").Arguments.ShouldBe(["light"]);
        Choice("light").HasAttribute("checked").ShouldBeTrue();
        H.Settings.Saves.ShouldBe(0, "the look is kept in the browser, not in the settings");
    }

    [Fact]
    public void Outside_the_connections_section_the_page_names_no_tool()
    {
        H.ConnectAha().ConnectConfluence();

        var cut = Render();

        var outside = string.Join(" ", cut.FindAll("h1, #privacy, .setup-section, .setup-actions, .about")
            .Where(e => e.Closest("#connections") is null).Select(e => e.TextContent));
        outside.ShouldContain("AI provider");
        ShouldNameNoTool(outside, "Settings, outside Connections,");
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public async Task Opening_settings_and_a_panel_checks_nothing_and_shows_no_secret(KvasirMode mode)
    {
        H.ConnectAha().ConnectConfluence();

        var cut = Render(mode);

        HeadOf(cut, "aha").ShouldBe("Aha · Connected Change");
        HeadOf(cut, "confluence").ShouldBe("Confluence · Connected Change");

        await OpenAsync(cut, "aha");
        await OpenAsync(cut, "confluence");

        cut.FindAll("#connection-aha input").ShouldBeEmpty("one panel is open at a time");
        Field(cut, "confluence", "Confluence site").GetAttribute("value").ShouldBe("acme");
        Field(cut, "confluence", "Your Atlassian email").GetAttribute("value").ShouldBe("requester@example.com");
        cut.WaitForAssertion(
            () => Field(cut, "confluence", "API token").GetAttribute("placeholder").ShouldBe("A token is saved. Type a new one to replace it."), Patience);
        Field(cut, "confluence", "API token").GetAttribute("value").ShouldBeNullOrEmpty();
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
        A.CallTo(_providers).MustNotHaveHappened();
        cut.Markup.ShouldNotContain(KvasirHarness.AhaKey);
        cut.Markup.ShouldNotContain(KvasirHarness.ConfluenceToken);
        H.Settings.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task An_account_name_alone_connects_Aha_for_copying_and_calls_nobody()
    {
        var cut = Render();
        await OpenAsync(cut, "aha");

        Field(cut, "aha", "Aha account name").Change("https://Acme.aha.io/products");
        await ClickAsync(RowButton(cut, "aha", "Save and check"));

        cut.WaitForAssertion(() => HeadOf(cut, "aha").ShouldBe("Aha · Connected Close"), Patience);
        AhaSettings.Site(H.Settings.Current).ShouldBe("acme");
        Row(cut, "aha").QuerySelector(".check-result")!.TextContent.ShouldContain("The Export step now has a tab for acme.aha.io.");
        Row(cut, "aha").TextContent.ShouldContain("No API key is saved, so importing from Aha is off.");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(() => H.Secrets.SetAsync(A<string>._, A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_aha_fields_can_be_kept_as_a_file_without_connecting_and_nothing_is_sent()
    {
        var cut = Render();
        await OpenAsync(cut, "aha");

        Field(cut, "aha", "Keep the Aha fields as a file").Change(true);

        cut.WaitForAssertion(() => AhaSettings.FileOn(H.Settings.Current).ShouldBeTrue(), Patience);
        H.Settings.Saves.ShouldBe(1);
        AhaSettings.Site(H.Settings.Current).ShouldBeNull("the file needs no account name");
        cut.WaitForAssertion(() => Row(cut, "aha").TextContent.ShouldContain("The fields are kept as a file (aha-feature.md) with each feature."), Patience);
        HeadOf(cut, "aha").ShouldStartWith("Aha · Not connected");

        Field(cut, "aha", "Keep the Aha fields as a file").Change(false);

        cut.WaitForAssertion(() => AhaSettings.FileOn(H.Settings.Current).ShouldBeFalse(), Patience);
        (H.Settings.Current.More ?? []).Keys.ShouldNotContain(AhaSettings.FileKey, "a switch that is off leaves nothing in the settings file");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(() => H.Secrets.SetAsync(A<string>._, A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void The_egm_switch_an_earlier_version_wrote_keeps_its_meaning(string? stored, bool on)
    {
        var settings = new Kvasir.Core.Settings.KvasirSettings();
        settings.Set(EgmSettings.FileKey, stored);

        EgmSettings.FileOn(settings).ShouldBe(on);
    }

    [Fact]
    public async Task The_egm_concept_brief_is_on_by_default_switched_off_and_on_and_nothing_is_sent()
    {
        EgmSettings.FileOn(H.Settings.Current).ShouldBeTrue("the hand-over to developers is on until the user switches it off");
        var cut = Render();
        await OpenAsync(cut, "egm");
        Row(cut, "egm").TextContent.ShouldContain("/egm:egm-draft concepts_brief.md");

        Field(cut, "egm", "Keep an EGM concept brief").Change(false);

        cut.WaitForAssertion(() => EgmSettings.FileOn(H.Settings.Current).ShouldBeFalse(), Patience);
        H.Settings.Saves.ShouldBe(1);
        cut.WaitForAssertion(() => HeadOf(cut, "egm").ShouldBe("Elephant-Goldfish Model (EGM) · Off Close"), Patience);

        Field(cut, "egm", "Keep an EGM concept brief").Change(true);

        cut.WaitForAssertion(() => EgmSettings.FileOn(H.Settings.Current).ShouldBeTrue(), Patience);
        (H.Settings.Current.More ?? []).Keys.ShouldNotContain(EgmSettings.FileKey, "the default leaves nothing in the settings file");
        cut.WaitForAssertion(() => HeadOf(cut, "egm").ShouldBe("Elephant-Goldfish Model (EGM) · On: concepts_brief.md is kept with each feature Close"), Patience);
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
        A.CallTo(() => H.Secrets.SetAsync(A<string>._, A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_key_is_saved_in_the_browser_only_and_checked_against_Aha_once()
    {
        const string typed = "typed-key-000";
        A.CallTo(() => H.Secrets.SetAsync(AhaSettings.ApiKeySecret, typed, A<CancellationToken>._))
            .Invokes(() => TestSecrets.Set(H.Secrets, AhaSettings.ApiKeySecret, new SecretRead(typed)));
        A.CallTo(() => H.Aha.GetCurrentUserAsync(new AhaCredential("acme", typed), A<CancellationToken>._))
            .Returns(new AhaUser("Requester A", "requester@example.com"));
        var cut = Render();
        await OpenAsync(cut, "aha");

        Field(cut, "aha", "Aha account name").Change("acme");
        Field(cut, "aha", "API key").Change(typed);
        await ClickAsync(RowButton(cut, "aha", "Save and check"));

        cut.WaitForAssertion(() => Row(cut, "aha").QuerySelector(".check-result")!.TextContent.ShouldContain("Connected to acme.aha.io as Requester A."), Patience);
        A.CallTo(() => H.Aha.GetCurrentUserAsync(A<AhaCredential>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        cut.Markup.ShouldNotContain(typed);
        System.Text.Json.JsonSerializer.Serialize(H.Settings.Current, Kvasir.Core.Storage.SessionJson.Options).ShouldNotContain(typed);
    }

    [Fact]
    public async Task What_a_panel_saved_is_still_there_after_the_rest_of_the_page_is_saved()
    {
        var cut = Render();
        await OpenAsync(cut, "aha");
        Field(cut, "aha", "Aha account name").Change("acme");
        await ClickAsync(RowButton(cut, "aha", "Save and check"));
        cut.WaitForAssertion(() => AhaSettings.Site(H.Settings.Current).ShouldBe("acme"), Patience);

        FeaturesFolder(cut).Change(@"C:\Work\Features");
        await ClickAsync(cut.FindAll(".setup-actions button").Single(b => b.TextContent.Trim() == "Save"));

        H.Settings.Current.FeaturesFolder.ShouldBe(@"C:\Work\Features");
        AhaSettings.Site(H.Settings.Current).ShouldBe("acme", "saving the page's own settings does not undo what a panel saved");
    }

    [Fact]
    public async Task What_the_page_changed_is_still_there_after_a_panel_saves()
    {
        var cut = Render();
        FeaturesFolder(cut).Change(@"C:\Work\Features");
        await OpenAsync(cut, "confluence");

        Field(cut, "confluence", "Confluence site").Change("acme");
        Field(cut, "confluence", "Your Atlassian email").Change(" requester@example.com ");
        await ClickAsync(RowButton(cut, "confluence", "Save and check"));

        cut.WaitForAssertion(() => ConfluenceSettings.Site(H.Settings.Current).ShouldBe("acme"), Patience);
        ConfluenceSettings.Email(H.Settings.Current).ShouldBe("requester@example.com");
        H.Settings.Current.FeaturesFolder.ShouldBe(@"C:\Work\Features");
        Row(cut, "confluence").QuerySelector(".check-result")!.TextContent.ShouldContain("There is no Confluence API token in this browser.");
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Disconnecting_removes_the_tools_settings_and_its_secret_and_nothing_else()
    {
        H.ConnectAha().ConnectConfluence();
        H.Settings.Current.FeaturesFolder = @"C:\Work\Features";
        var cut = Render();
        await OpenAsync(cut, "confluence");
        cut.WaitForAssertion(() => RowButton(cut, "confluence", "Disconnect").ShouldNotBeNull(), Patience);

        await ClickAsync(RowButton(cut, "confluence", "Disconnect"));

        cut.WaitForAssertion(() => HeadOf(cut, "confluence").ShouldBe("Confluence · Not connected Close"), Patience);
        ConfluenceSettings.Site(H.Settings.Current).ShouldBeNull();
        ConfluenceSettings.Email(H.Settings.Current).ShouldBeNull();
        ConfluenceSettings.Parent(H.Settings.Current).ShouldBeNull();
        A.CallTo(() => H.Secrets.RemoveAsync(ConfluenceSettings.ApiTokenSecret, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => H.Secrets.RemoveAsync(AhaSettings.ApiKeySecret, A<CancellationToken>._)).MustNotHaveHappened();
        AhaSettings.Site(H.Settings.Current).ShouldBe("acme");
        H.Settings.Current.FeaturesFolder.ShouldBe(@"C:\Work\Features");
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task When_the_settings_cannot_be_saved_the_panel_says_so_and_the_page_stays_open()
    {
        var cut = Render();
        await OpenAsync(cut, "aha");
        H.Settings.FailNextSaveWith = new IOException("The disk is full.");

        Field(cut, "aha", "Aha account name").Change("acme");
        await ClickAsync(RowButton(cut, "aha", "Save and check"));

        cut.WaitForAssertion(
            () => Row(cut, "aha").QuerySelector(".check-result")!.TextContent.ShouldContain("Kvasir couldn't save that: The disk is full."), Patience);
        RowButton(cut, "aha", "Save and check").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public async Task An_azure_devops_token_is_saved_in_the_browser_only_and_checked_once()
    {
        const string typed = "typed-token-000";
        A.CallTo(() => H.Secrets.SetAsync(AdoSettings.TokenSecret, typed, A<CancellationToken>._))
            .Invokes(() => TestSecrets.Set(H.Secrets, AdoSettings.TokenSecret, new SecretRead(typed)));
        A.CallTo(() => H.Ado.GetCurrentUserAsync(new AdoCredential("acme", typed), A<CancellationToken>._))
            .Returns(new AdoUser("Requester A"));
        var cut = Render();
        await OpenAsync(cut, "azure-devops");

        Field(cut, "azure-devops", "Organisation").Change("https://dev.azure.com/Acme/Parcels");
        Field(cut, "azure-devops", "Personal access token").Change(typed);
        await ClickAsync(RowButton(cut, "azure-devops", "Save and check"));

        cut.WaitForAssertion(
            () => Row(cut, "azure-devops").QuerySelector(".check-result")!.TextContent.ShouldContain("Connected to dev.azure.com/acme as Requester A."), Patience);
        AdoSettings.Organization(H.Settings.Current).ShouldBe("acme");
        A.CallTo(() => H.Ado.GetCurrentUserAsync(A<AdoCredential>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        cut.Markup.ShouldNotContain(typed);
        System.Text.Json.JsonSerializer.Serialize(H.Settings.Current, Kvasir.Core.Storage.SessionJson.Options).ShouldNotContain(typed);
    }

    [Fact]
    public async Task An_azure_devops_organisation_without_a_token_asks_for_one_and_calls_nobody()
    {
        var cut = Render();
        await OpenAsync(cut, "azure-devops");

        Field(cut, "azure-devops", "Organisation").Change("acme");
        await ClickAsync(RowButton(cut, "azure-devops", "Save and check"));

        cut.WaitForAssertion(
            () => Row(cut, "azure-devops").QuerySelector(".check-result")!.TextContent.ShouldContain("There is no Azure DevOps token in this browser."), Patience);
        A.CallTo(H.Ado).MustNotHaveHappened();
    }

    [Fact]
    public async Task Disconnecting_azure_devops_removes_its_organisation_and_its_token_only()
    {
        H.ConnectAha().ConnectAdo();
        var cut = Render();
        HeadOf(cut, "azure-devops").ShouldBe("Azure DevOps · Connected Change");
        await OpenAsync(cut, "azure-devops");
        cut.WaitForAssertion(() => RowButton(cut, "azure-devops", "Disconnect").ShouldNotBeNull(), Patience);

        await ClickAsync(RowButton(cut, "azure-devops", "Disconnect"));

        cut.WaitForAssertion(() => HeadOf(cut, "azure-devops").ShouldBe("Azure DevOps · Not connected Close"), Patience);
        AdoSettings.Organization(H.Settings.Current).ShouldBeNull();
        A.CallTo(() => H.Secrets.RemoveAsync(AdoSettings.TokenSecret, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => H.Secrets.RemoveAsync(AhaSettings.ApiKeySecret, A<CancellationToken>._)).MustNotHaveHappened();
        AhaSettings.Site(H.Settings.Current).ShouldBe("acme");
        A.CallTo(H.Ado).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_language_of_the_screens_is_switched_by_a_new_page_load_that_comes_back_here()
    {
        var cut = Render();

        cut.Find("#language [aria-current=true]").TextContent.ShouldBe("English");
        var icelandic = cut.FindAll("#language button").ShouldHaveSingleItem();
        icelandic.TextContent.ShouldBe("Íslenska");
        icelandic.GetAttribute("lang").ShouldBe("is");

        await ClickAsync(icelandic);

        var nav = (Bunit.TestDoubles.BunitNavigationManager)Context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.Uri.ShouldEndWith("/language/is?back=%2Fsettings");
        nav.History.First().Options.ForceLoad.ShouldBeTrue("the language is read when a page opens, so the page opens again");
        H.Settings.Saves.ShouldBe(0, "the language is kept in the browser, not in the settings");
    }
}
