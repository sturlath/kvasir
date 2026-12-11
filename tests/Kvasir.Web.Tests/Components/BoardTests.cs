using AngleSharp.Dom;
using Bunit;
using FakeItEasy;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Integrations;
using Kvasir.Integrations.Web;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Hosting;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.AzureDevOps;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// The Features page starts a feature from a blank idea, or picks up one that already exists:
/// pasted text, which needs no tool, or a link a connected tool can read. Until a tool is
/// connected well enough to read from, the page names no tool and doesn't offer links.
/// </summary>
public sealed class BoardTests : ComponentTestBase
{
    private const string PickUpLink = "or pick up an existing feature";
    private const string AhaLink = "https://acme.aha.io/features/APP-123";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private IRenderedComponent<Board> Render(KvasirMode mode = KvasirMode.Local)
    {
        H.UseModules(Context.Services);
        Context.Services.AddSingleton(new KvasirRuntime(mode));
        var cut = Context.Render<Board>();
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Loading…"), Patience);
        return cut;
    }

    private static async Task OpenPickUpAsync(IRenderedComponent<Board> cut)
    {
        await ClickAsync(Button(cut, PickUpLink));
        cut.FindAll(".import-panel").ShouldHaveSingleItem();
    }

    /// <summary>The hint under the link field. Once Kvasir knows what this user can read, it says so.</summary>
    private static string Hint(IRenderedComponent<Board> cut) =>
        string.Join(" ", cut.Find(".pick-up-hint").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private const string HintStart = "A link to a work item, issue, page or feature.";

    /// <summary>A link goes in the link field, anything else in the text box.</summary>
    private static async Task ReadAsync(IRenderedComponent<Board> cut, string pasted)
    {
        if (Kvasir.Web.Modules.IdeaLinks.IsLink(pasted))
        {
            cut.Find("#pick-up-link").Input(pasted);
            await cut.Find("form.pick-up-link").SubmitAsync();
        }
        else
        {
            cut.Find("#pick-up-input").Input(pasted);
            await cut.Find("form.pick-up-text").SubmitAsync();
        }
    }

    private static IElement Role(IRenderedComponent<Board> cut, string label) =>
        cut.FindAll(".pick-up-role label").Single(l => l.TextContent.Trim() == label).QuerySelector("input")!;

    /// <summary>What the page says, without the folder path (a path may hold any letters).</summary>
    private static string PageText(IRenderedComponent<Board> cut)
    {
        var text = string.Join(" ", cut.FindAll(".page-head, .import-panel, .empty, .board").Select(e => e.TextContent));
        var paths = cut.FindAll(".page-head code");
        var path = paths.Count > 0 ? paths[0].TextContent : null;
        return string.IsNullOrEmpty(path) ? text : text.Replace(path, "", StringComparison.Ordinal);
    }

    private void AhaReturns(string name = "IMPORTED-NAME parcel weight") =>
        A.CallTo(() => H.Aha.GetFeatureAsync(A<AhaCredential>._, "APP-123", A<CancellationToken>._))
            .Returns(new AhaFeature("APP-123", name, "IMPORTED-DESCRIPTION couriers weigh twice.", new Uri(AhaLink), []));

    [Fact]
    public async Task A_new_feature_needs_no_tool_at_all_and_its_title_is_asked_in_the_step_that_opens()
    {
        var cut = Render();

        cut.FindAll("#new-title").ShouldBeEmpty("the title is asked once the step is open");
        ButtonTexts(cut.Find(".new-feature-col")).ShouldBe(["+ New feature", PickUpLink, "or open a brief someone shared"]);
        cut.Markup.ShouldContain("No features yet");

        await ClickAsync(Button(cut, "+ New feature"));

        cut.Find(".new-context-panel label[for=new-title]").TextContent.ShouldContain("Working title");
        cut.WaitForAssertion(() => Button(cut, "Create feature").HasAttribute("disabled").ShouldBeTrue(), Patience);
        cut.Find(".new-context-title-hint").TextContent.ShouldBe("Give the feature a working title first.");

        cut.Find("#new-title").Input("Parcel reminders");

        cut.WaitForAssertion(() => Button(cut, "Create feature").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.FindAll(".new-context-title-hint").ShouldBeEmpty();
        (await H.Store.ListAsync(Ct)).ShouldBeEmpty();

        await ClickAsync(Button(cut, "Cancel"));
        cut.FindAll(".new-context-panel").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public async Task Someone_who_connected_no_tool_can_paste_a_features_text_and_sees_no_tool_name(KvasirMode mode)
    {
        var cut = Render(mode);

        await OpenPickUpAsync(cut);

        cut.WaitForAssertion(() => Hint(cut).ShouldBe($"{HintStart} Kvasir reads public web pages."), Patience);
        cut.Find("label[for=pick-up-link]").TextContent.Trim().ShouldBe("Link to the feature");
        cut.Find("label[for=pick-up-input]").TextContent.Trim().ShouldBe("or paste its text");
        ShouldNameNoTool(PageText(cut), "The Features page");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
        A.CallTo(H.Ado).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public async Task With_Aha_connected_and_a_key_saved_a_link_can_be_pasted_and_opening_sends_nothing(KvasirMode mode)
    {
        H.ConnectAha();
        var cut = Render(mode);

        await OpenPickUpAsync(cut);

        cut.WaitForAssertion(() => Hint(cut).ShouldBe($"{HintStart} Kvasir reads links from Aha, and public web pages."), Patience);
        A.CallTo(H.Aha).MustNotHaveHappened();

        await ClickAsync(Button(cut, "Cancel"));
        cut.FindAll(".import-panel").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a site name!")]
    public async Task Without_an_Aha_account_name_an_Aha_link_is_not_read(string? ahaSite)
    {
        H.ConnectAha();
        H.Settings.Current.Set(AhaSettings.SiteKey, ahaSite);
        var cut = Render();
        await OpenPickUpAsync(cut);

        await ReadAsync(cut, AhaLink);

        cut.WaitForAssertion(() => cut.Find(".import-panel .alert").TextContent.ShouldContain(FeaturePickUp.NotConnected("Aha")), Patience);
        cut.Find(".import-panel .alert a").GetAttribute("href").ShouldBe("/settings");
        A.CallTo(H.Web).MustNotHaveHappened(); // A link on a tool's site is never read as a public page.
        A.CallTo(H.Aha).MustNotHaveHappened();
    }

    [Fact]
    public async Task Without_an_Aha_key_in_this_browser_an_Aha_link_is_not_read()
    {
        H.ConnectAha(withKey: false);
        var cut = Render();
        await OpenPickUpAsync(cut);

        await ReadAsync(cut, AhaLink);

        cut.WaitForAssertion(() => cut.Find(".import-panel .alert").TextContent.ShouldContain(FeaturePickUp.NotConnected("Aha")), Patience);
        Hint(cut).ShouldNotContain("Aha");
        A.CallTo(H.Aha).MustNotHaveHappened();
    }

    [Fact]
    public void When_the_saved_key_cannot_be_looked_at_the_page_still_opens()
    {
        H.ConnectAha();
        A.CallTo(() => H.Secrets.GetAsync(AhaSettings.ApiKeySecret, A<CancellationToken>._))
            .ThrowsAsync(new InvalidOperationException("The browser storage isn't ready."));

        var cut = Render();

        Button(cut, "+ New feature").ShouldNotBeNull();
        ButtonTexts(cut.Find(".new-feature-col")).ShouldContain(PickUpLink);
    }

    [Fact]
    public async Task The_last_step_is_called_Export()
    {
        await H.NewFeatureAsync();

        var cut = Render();

        cut.FindAll(".board-col-title").Select(h => h.TextContent.Split(' ')[0].Trim()).ShouldBe(["Idea", "Interview", "Gaps", "Challenge", "Export"]);
        PageText(cut).ShouldNotContain("Publish");
    }

    [Fact]
    public async Task Pasted_text_becomes_one_material_with_the_role_chosen_and_no_brief_line()
    {
        var cut = Render();
        await OpenPickUpAsync(cut);

        await ReadAsync(cut, "# PASTED-TITLE Reminder texts for parcels\nPASTED-BODY Recipients forget to collect parcels within 7 days.");

        cut.WaitForAssertion(() => cut.FindAll(".import-preview").ShouldHaveSingleItem(), Patience);
        (await H.Store.ListAsync(Ct)).ShouldBeEmpty("reading creates nothing");
        cut.Find(".import-preview input").GetAttribute("value").ShouldBe("PASTED-TITLE Reminder texts for parcels");
        cut.FindAll(".new-context").ShouldBeEmpty("who checks it is asked first");

        Role(cut, "I'm checking a feature someone else asked for").Change(true);
        await CreateFeatureAsync(cut);

        var summary = (await H.Store.ListAsync(Ct)).ShouldHaveSingleItem();
        Context.Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith($"features/{summary.Slug}");
        var stored = await H.StoredAsync(summary.Slug);
        stored.PickedUpBy.ShouldBe(PickedUpRole.Reviewer);
        stored.ImportedFrom.ShouldBe(FeaturePickUp.PastedWhat);
        var material = stored.Materials.ShouldHaveSingleItem();
        material.IsImported.ShouldBeTrue();
        material.Title.ShouldBe(FeaturePickUp.PastedTitle);
        material.Origin.ShouldBe(FeaturePickUp.PastedOrigin);
        material.Text.ShouldContain("PASTED-BODY");
        stored.Items.ShouldBeEmpty();
        H.BriefOnDisk(summary.Slug).ShouldNotContain("PASTED-BODY");
        H.BriefOnDisk(summary.Slug).ShouldContain(ConfirmedBrief.ReviewerNote);
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task An_Aha_link_is_read_from_the_connected_account_and_creates_a_feature_whose_only_content_is_material()
    {
        H.ConnectAha();
        AhaReturns();
        var cut = Render();
        await OpenPickUpAsync(cut);
        cut.WaitForAssertion(() => Hint(cut).ShouldContain("Kvasir reads links from"), Patience);

        await ReadAsync(cut, AhaLink);

        cut.WaitForAssertion(() => cut.FindAll(".import-preview").ShouldHaveSingleItem(), Patience);
        cut.Find(".import-preview").TextContent.ShouldContain("IMPORTED-DESCRIPTION");
        cut.Find(".import-preview input").Input("Parcel weight on the label");
        Role(cut, "I asked for this feature").Change(true);
        await CreateFeatureAsync(cut);

        var summary = (await H.Store.ListAsync(Ct)).ShouldHaveSingleItem();
        summary.Title.ShouldBe("Parcel weight on the label");
        var stored = await H.StoredAsync(summary.Slug);
        stored.PickedUpBy.ShouldBe(PickedUpRole.Author);
        stored.ImportedFrom.ShouldBe("APP-123 from Aha");
        stored.Materials.Select(m => m.Title).ShouldBe(["Name", "Description"]);
        stored.Items.ShouldAllBe(i => i.Field == HeaderField.FeatureLink);
        H.BriefOnDisk(summary.Slug).ShouldNotContain("IMPORTED");
        H.BriefOnDisk(summary.Slug).ShouldNotContain(ConfirmedBrief.ReviewerNote);
        A.CallTo(() => H.Aha.GetFeatureAsync(new AhaCredential("acme", KvasirHarness.AhaKey), "APP-123", A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task An_Aha_link_on_another_account_is_refused_and_never_read()
    {
        H.ConnectAha();
        var cut = Render();
        await OpenPickUpAsync(cut);
        cut.WaitForAssertion(() => Hint(cut).ShouldContain("Kvasir reads links from"), Patience);

        await ReadAsync(cut, "https://other.aha.io/features/APP-123");

        cut.WaitForAssertion(() => cut.Find(".import-panel .alert").TextContent.ShouldContain("you are connected to acme.aha.io"), Patience);
        cut.FindAll(".import-preview").ShouldBeEmpty();
        A.CallTo(H.Aha).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_link_no_tool_claims_is_read_as_a_public_web_page()
    {
        H.ConnectAha();
        A.CallTo(() => H.Web.ReadAsync(new Uri("https://tracker.example.com/items/42"), A<int>._, A<CancellationToken>._))
            .Returns(new WebPage("WEB-TITLE Parcel reminders", "WEB-BODY Recipients forget their parcels.", false));
        var cut = Render();
        await OpenPickUpAsync(cut);
        cut.WaitForAssertion(() => Hint(cut).ShouldContain("public web pages"), Patience);

        await ReadAsync(cut, "https://tracker.example.com/items/42");

        cut.WaitForAssertion(() => cut.FindAll(".import-preview").ShouldHaveSingleItem(), Patience);
        cut.Find(".import-preview input").GetAttribute("value").ShouldBe("WEB-TITLE Parcel reminders");
        Role(cut, "I asked for this feature").Change(true);
        await CreateFeatureAsync(cut);

        var stored = await H.StoredAsync((await H.Store.ListAsync(Ct)).ShouldHaveSingleItem().Slug);
        stored.ImportedFrom.ShouldBe("the web page https://tracker.example.com/items/42");
        stored.Materials.ShouldHaveSingleItem().Text.ShouldBe("WEB-BODY Recipients forget their parcels.");
        stored.Items.ShouldAllBe(i => i.Field == HeaderField.FeatureLink);
        H.BriefOnDisk(stored.Slug).ShouldNotContain("WEB-BODY");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task Text_typed_in_the_link_field_is_not_taken_as_the_features_text()
    {
        var cut = Render();
        await OpenPickUpAsync(cut);

        cut.Find("#pick-up-link").Input("Parcel reminders");
        await cut.Find("form.pick-up-link").SubmitAsync();

        cut.WaitForAssertion(() => cut.Find(".import-panel .alert").TextContent.ShouldStartWith("That isn't a link."), Patience);
        cut.FindAll(".import-preview").ShouldBeEmpty();
        A.CallTo(H.Web).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("APP-123", null)]
    [InlineData(AhaLink, FeaturePickUp.LinkAsText)]
    public async Task What_is_pasted_as_text_is_never_read_from_a_tool_or_the_web(string pasted, string? problem)
    {
        H.ConnectAha();
        var cut = Render();
        await OpenPickUpAsync(cut);
        cut.WaitForAssertion(() => Hint(cut).ShouldContain("Aha"), Patience);

        cut.Find("#pick-up-input").Input(pasted);
        await cut.Find("form.pick-up-text").SubmitAsync();

        if (problem is null)
        {
            cut.WaitForAssertion(() => cut.Find(".import-preview input").GetAttribute("value").ShouldBe(pasted), Patience);
        }
        else
        {
            cut.WaitForAssertion(() => cut.Find(".import-panel .alert").TextContent.ShouldStartWith(problem), Patience);
        }

        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Web).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_work_item_link_is_read_from_the_connected_organisation_with_the_items_under_it()
    {
        H.ConnectAdo();
        var child = new AdoWorkItem(13, "User Story", "New", "ADO-CHILD scan at the door", "ADO-CHILD-TEXT", "", AdoClient.WorkItemLink("acme", 13), []);
        A.CallTo(() => H.Ado.GetWorkItemAsync(A<AdoCredential>._, 12, A<CancellationToken>._))
            .Returns(new AdoWorkItem(12, "Feature", "Active", "ADO-TITLE Parcel reminders", "ADO-DESCRIPTION couriers wait.", "ADO-CRITERIA a text is sent.", AdoClient.WorkItemLink("acme", 12), [child]));
        var cut = Render();
        await OpenPickUpAsync(cut);
        cut.WaitForAssertion(() => Hint(cut).ShouldContain("Kvasir reads links from"), Patience);

        await ReadAsync(cut, "https://dev.azure.com/acme/Parcels/_workitems/edit/12");

        cut.WaitForAssertion(() => cut.FindAll(".import-preview").ShouldHaveSingleItem(), Patience);
        cut.Find(".import-preview input").GetAttribute("value").ShouldBe("ADO-TITLE Parcel reminders");
        Role(cut, "I'm checking a feature someone else asked for").Change(true);
        await CreateFeatureAsync(cut);

        var stored = await H.StoredAsync((await H.Store.ListAsync(Ct)).ShouldHaveSingleItem().Slug);
        stored.ImportedFrom.ShouldBe("work item 12 from Azure DevOps");
        stored.Materials.Select(m => m.Title).ShouldBe(["Work item", "Description", "Acceptance criteria", "User Story: ADO-CHILD scan at the door"]);
        stored.Materials[0].Text.ShouldBe("Feature 12: ADO-TITLE Parcel reminders\nState: Active");
        stored.Extra(AdoSettings.WorkItemExtra).ShouldBe("12");
        stored.Items.ShouldAllBe(i => i.Field == HeaderField.FeatureLink);
        A.CallTo(() => H.Ado.GetWorkItemAsync(new AdoCredential("acme", KvasirHarness.AdoToken), 12, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("https://dev.azure.com/other/Parcels/_workitems/edit/12")]
    [InlineData("https://other.visualstudio.com/Parcels/_workitems/edit/12")]
    public async Task A_work_item_in_another_organisation_is_refused_and_never_read(string link)
    {
        H.ConnectAdo();
        var cut = Render();
        await OpenPickUpAsync(cut);
        cut.WaitForAssertion(() => Hint(cut).ShouldContain("Kvasir reads links from"), Patience);

        await ReadAsync(cut, link);

        cut.WaitForAssertion(() => cut.Find(".import-panel .alert").TextContent.ShouldContain("That is in other, but you are connected to acme."), Patience);
        cut.FindAll(".import-preview").ShouldBeEmpty();
        A.CallTo(H.Ado).MustNotHaveHappened();
    }

    [Fact]
    public async Task Without_an_Azure_DevOps_token_a_work_item_link_is_not_read()
    {
        H.ConnectAdo(withToken: false);
        var cut = Render();
        await OpenPickUpAsync(cut);

        await ReadAsync(cut, "https://dev.azure.com/acme/Parcels/_workitems/edit/12");

        cut.WaitForAssertion(() => cut.Find(".import-panel .alert").TextContent.ShouldContain(FeaturePickUp.NotConnected("Azure DevOps")), Patience);
        A.CallTo(H.Ado).MustNotHaveHappened();
    }

    // ---- A page Kvasir wrote is offered like a file someone sent

    [Fact]
    public async Task A_link_to_a_page_Kvasir_wrote_offers_the_brief_itself_and_creates_nothing_until_the_user_chooses()
    {
        H.ConnectConfluence();
        var source = await H.NewFeatureAsync("Late parcel alerts", s => H.Confirm(s, BriefSection.Goals, "PAGE-LINE Recipients get a text when a parcel is late."));
        Kvasir.Integrations.ConfluencePage? page = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call => Task.FromResult(page = ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, call.GetArgument<string>(4)!)));
        H.Confluence.GetPageCalls().ReturnsLazily(() => Task.FromResult(page));
        (await H.Publisher.PublishAsync(source, Ct)).Url.ShouldNotBeNull();
        var cut = Render();
        await OpenPickUpAsync(cut);

        await ReadAsync(cut, ConfluenceCalls.PageUrl("701").ToString());

        cut.WaitForAssertion(() => cut.Find(".pick-up-offer").TextContent.ShouldContain("This was written with Kvasir"), Patience);
        cut.Find(".receive-preview h3").TextContent.ShouldBe("Late parcel alerts");
        cut.Find(".received-brief").TextContent.ShouldContain("PAGE-LINE");
        (await H.Store.ListAsync(Ct)).Count.ShouldBe(1, "reading creates nothing");

        cut.FindAll(".receive-mode label").Single(l => l.TextContent.Trim() == "Accept it as it is").QuerySelector("input")!.Change(true);
        await ClickAsync(cut.Find("#accept-offer"));

        cut.WaitForAssertion(() => Context.Services.GetRequiredService<NavigationManager>().Uri.ShouldContain("features/late-parcel-alerts-2"), Patience);
        var stored = await H.StoredAsync("late-parcel-alerts-2");
        stored.IsAcceptedAsReceived.ShouldBeTrue();
        stored.Received!.Checksum.ShouldBe(Kvasir.Core.Sharing.KvasirFile.TryReadBlock(page!.StorageBody).Checksum);
        stored.Items.Single(i => i.Text.StartsWith("PAGE-LINE", StringComparison.Ordinal)).Status.ShouldBe(ItemStatus.Confirmed);
        Kvasir.Web.Modules.Confluence.OwnPage.Of(stored).ShouldNotBeNull().PageId.ShouldBe("701");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    // ---- A brief someone shared: as a file, or as a page

    private static async Task OpenSharedAsync(IRenderedComponent<Board> cut, string how)
    {
        await ClickAsync(Button(cut, "or open a brief someone shared"));
        await cut.Find($"input[name=received-as][value={how}]").ChangeAsync(new ChangeEventArgs { Value = true });
    }

    [Fact]
    public async Task A_brief_someone_shared_is_asked_about_first_and_the_page_is_offered_before_it_is_connected()
    {
        var cut = Render();

        await ClickAsync(Button(cut, "or open a brief someone shared"));

        cut.Find(".receive-panel legend").TextContent.ShouldBe("How was it shared?");
        cut.FindAll(".receive-choice label strong").Select(s => s.TextContent.Trim()).ShouldBe(["As a file", "As a Confluence page"]);
        cut.FindAll("#receive-file").ShouldBeEmpty("nothing opens until the user says how it came");

        await cut.Find("input[name=received-as][value=confluence]").ChangeAsync(new ChangeEventArgs { Value = true });
        cut.Find(".connect-in-place").TextContent.ShouldContain("Connect Confluence once to use it here.");
        cut.FindAll("#shared-link").ShouldBeEmpty("a page can only be read once the tool is connected");

        await cut.Find("input[name=received-as][value=file]").ChangeAsync(new ChangeEventArgs { Value = true });
        cut.Find("#receive-file").ShouldNotBeNull();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_page_Kvasir_wrote_is_opened_from_its_link_as_a_brief_someone_shared()
    {
        H.ConnectConfluence();
        var source = await H.NewFeatureAsync("Late parcel alerts", s => H.Confirm(s, BriefSection.Goals, "PAGE-LINE Recipients get a text when a parcel is late."));
        Kvasir.Integrations.ConfluencePage? page = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call => Task.FromResult(page = ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, call.GetArgument<string>(4)!)));
        H.Confluence.GetPageCalls().ReturnsLazily(() => Task.FromResult(page));
        (await H.Publisher.PublishAsync(source, Ct)).Url.ShouldNotBeNull();
        var cut = Render();
        await OpenSharedAsync(cut, Kvasir.Web.Modules.Confluence.ConfluenceConnection.ModuleId);

        cut.WaitForAssertion(() => cut.Find("#shared-link"), Patience);
        cut.Find("#shared-link").Input(ConfluenceCalls.PageUrl("701").ToString());
        await cut.Find("form.shared-link").SubmitAsync();

        cut.WaitForAssertion(() => cut.Find(".pick-up-offer").TextContent.ShouldContain("This was written with Kvasir"), Patience);
        cut.Find(".received-brief").TextContent.ShouldContain("PAGE-LINE");
        (await H.Store.ListAsync(Ct)).Count.ShouldBe(1, "reading creates nothing");

        cut.FindAll(".receive-mode label").Single(l => l.TextContent.Trim() == "Accept it as it is").QuerySelector("input")!.Change(true);
        await ClickAsync(cut.Find("#accept-shared"));

        cut.WaitForAssertion(() => Context.Services.GetRequiredService<NavigationManager>().Uri.ShouldContain("features/late-parcel-alerts-2"), Patience);
        var stored = await H.StoredAsync("late-parcel-alerts-2");
        stored.IsAcceptedAsReceived.ShouldBeTrue();
        Kvasir.Web.Modules.Confluence.OwnPage.Of(stored).ShouldNotBeNull().PageId.ShouldBe("701", "the feature can update the page it came from");
        H.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_page_without_a_brief_from_Kvasir_can_be_picked_up_as_an_idea_instead()
    {
        H.ConnectConfluence();
        H.Confluence.GetPageCalls().Returns(ConfluenceCalls.Page("702", "Depot notes", "<p>Parcels wait at the depot for a week.</p>"));
        var cut = Render();
        await OpenSharedAsync(cut, Kvasir.Web.Modules.Confluence.ConfluenceConnection.ModuleId);
        var link = ConfluenceCalls.PageUrl("702").ToString();

        cut.WaitForAssertion(() => cut.Find("#shared-link"), Patience);
        cut.Find("#shared-link").Input(link);
        await cut.Find("form.shared-link").SubmitAsync();

        cut.WaitForAssertion(() => cut.Find(".shared-no-brief").TextContent.ShouldContain("There is no brief from Kvasir there."), Patience);
        cut.FindAll(".receive-preview").ShouldBeEmpty();
        await ClickAsync(cut.Find("#pick-up-instead"));

        cut.Find("#pick-up-link").GetAttribute("value").ShouldBe(link, "the pick-up starts with the link");
        cut.FindAll(".receive-panel").ShouldBeEmpty();
        (await H.Store.ListAsync(Ct)).ShouldBeEmpty("nothing is created");
    }

    [Fact]
    public async Task On_an_Icelandic_screen_the_board_is_in_Icelandic_and_a_new_brief_is_Icelandic_unless_changed()
    {
        var icelandic = Kvasir.Core.Text.Texts.For(Kvasir.Core.Text.Language.Icelandic);
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("is-IS");
        try
        {
            var cut = Render();
            var newFeature = icelandic["+ New feature"];
            newFeature.ShouldNotBe("+ New feature");
            ButtonTexts(cut.Find(".new-feature-col"))[0].ShouldBe(newFeature);

            await ClickAsync(Button(cut, newFeature));
            cut.Find(".language-choice legend").TextContent.ShouldBe(icelandic["Language of the brief"]);
            cut.Find(".language-choice input[value=is]").HasAttribute("checked").ShouldBeTrue("the screen's language is the default");

            cut.Find("#new-title").Input("Seinir pakkar");
            var create = icelandic["Create feature"];
            cut.WaitForAssertion(() => Button(cut, create).HasAttribute("disabled").ShouldBeFalse(), Patience);
            await ClickAsync(Button(cut, create));

            cut.WaitForAssertion(() => H.Store.ListAsync(Ct).GetAwaiter().GetResult().ShouldHaveSingleItem(), Patience);
            var feature = (await H.Store.ListAsync(Ct)).Single();
            (await H.Store.LoadAsync(feature.Slug, Ct))!.Language.ShouldBe("is");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public async Task An_English_brief_can_be_chosen_on_an_Icelandic_screen()
    {
        var icelandic = Kvasir.Core.Text.Texts.For(Kvasir.Core.Text.Language.Icelandic);
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("is");
        try
        {
            var cut = Render();
            await ClickAsync(Button(cut, icelandic["+ New feature"]));
            await cut.Find(".language-choice input[value=en]").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "en" });
            cut.Find("#new-title").Input("Late parcels");
            var create = icelandic["Create feature"];
            cut.WaitForAssertion(() => Button(cut, create).HasAttribute("disabled").ShouldBeFalse(), Patience);
            await ClickAsync(Button(cut, create));

            cut.WaitForAssertion(() => H.Store.ListAsync(Ct).GetAwaiter().GetResult().ShouldHaveSingleItem(), Patience);
            var feature = (await H.Store.ListAsync(Ct)).Single();
            (await H.Store.LoadAsync(feature.Slug, Ct))!.Language.ShouldBeNull();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }
}
