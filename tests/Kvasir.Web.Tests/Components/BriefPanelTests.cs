using AngleSharp.Dom;
using Bunit;
using Kvasir.Core.Model;
using Kvasir.Web.Components.Shared;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

public sealed class BriefPanelTests : ComponentTestBase
{
    private const string SuggestedText = "The weight is also printed on the label.";
    private const string ConfirmedText = "Operators see the weight from the scale on screen.";
    private const string NoteText = "The data model already has a weight field.";

    private string _suggestedId = "";

    private async Task<(Kvasir.Web.Services.FeatureWorkspace Workspace, IRenderedComponent<BriefPanel> Cut)> RenderAsync()
    {
        var workspace = await OpenAsync(session =>
        {
            H.Confirm(session, BriefSection.Goals, ConfirmedText);
            _suggestedId = H.Suggest(session, BriefSection.Goals, SuggestedText).Id;
            H.Editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, NoteText, ["OV-001"]);
        });
        return (workspace, Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace)));
    }

    [Fact]
    public async Task A_suggested_line_is_labelled_and_offers_accept_edit_and_reject()
    {
        var (_, cut) = await RenderAsync();

        var line = cut.Find("li.brief-item.suggestion");
        line.QuerySelector(".suggestion-label").ShouldNotBeNull().TextContent.Trim().ShouldBe("Suggested");
        line.QuerySelector(".item-text").ShouldNotBeNull().TextContent.ShouldBe(SuggestedText);
        ButtonTexts(line).ShouldBe(["Accept", "Edit", "Reject"]);
    }

    [Fact]
    public async Task A_confirmed_line_offers_edit_and_remove_and_is_not_labelled_suggested()
    {
        var (_, cut) = await RenderAsync();

        var line = cut.Find("li.brief-item.confirmed");
        line.QuerySelector(".item-text").ShouldNotBeNull().TextContent.ShouldBe(ConfirmedText);
        line.QuerySelector(".suggestion-label").ShouldBeNull();
        ButtonTexts(line).ShouldBe(["Edit", "Remove"]);
    }

    [Fact]
    public async Task Clicking_accept_confirms_the_line_in_the_feature()
    {
        var (workspace, cut) = await RenderAsync();
        var slug = workspace.Session.ShouldNotBeNull().Slug;
        H.BriefOnDisk(slug).ShouldNotContain(SuggestedText);

        await ClickAsync(cut.Find("li.brief-item.suggestion button.btn-primary"));

        workspace.Error.ShouldBeNull();
        workspace.Session.ShouldNotBeNull().FindItem(_suggestedId).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Confirmed);
        (await H.StoredAsync(slug)).FindItem(_suggestedId).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Confirmed);
        H.BriefOnDisk(slug).ShouldContain(SuggestedText);
        cut.WaitForAssertion(() => cut.FindAll("li.brief-item.suggestion").ShouldBeEmpty(), TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task The_panel_explains_what_the_brief_is_and_links_to_more()
    {
        var (_, cut) = await RenderAsync();

        var explainer = string.Join(" ", cut.Find(".brief-explainer").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        explainer.ShouldContain("You can also write a line or fill in a detail yourself.");
        explainer.ShouldContain("Only lines you accepted or wrote are exported.");
        ShouldNameNoTool(explainer, "The brief panel");
        cut.Find("a[href='/how-it-works#brief']").TextContent.ShouldBe("What is this?");
    }

    [Fact]
    public async Task The_requester_can_write_a_line_or_fill_in_a_detail_and_the_buttons_say_so()
    {
        var (workspace, cut) = await RenderAsync();
        IElement Section(string title) => cut.FindAll("section.brief-section").Single(s => s.QuerySelector("h3")!.TextContent == title);
        static string Words(IElement e) => string.Join(" ", e.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Words(Section("Risks & Unknowns").QuerySelector(".empty-section")!).ShouldBe("Not yet discussed · Write a line yourself");
        Section("Scope: Goals").QuerySelectorAll(".empty-section").ShouldBeEmpty();
        Section("Scope: Goals").QuerySelector("button.add-line")!.TextContent.Trim().ShouldBe("+ Write a line yourself");
        cut.FindAll("dl.header-fields dd button").Select(b => b.TextContent.Trim()).Distinct().ShouldBe(["Fill in"]);

        await ClickAsync(Section("Risks & Unknowns").QuerySelector("button.add-line")!);
        cut.Find("textarea[aria-label='New line']").Input("Recipients may see two texts in one day.");
        await ClickAsync(Button(cut, "Add"));

        cut.WaitForAssertion(() => Section("Risks & Unknowns").QuerySelectorAll("li.brief-item.confirmed").Length.ShouldBe(1), TimeSpan.FromSeconds(10));
        Section("Risks & Unknowns").QuerySelectorAll(".empty-section").ShouldBeEmpty();
        H.BriefOnDisk(workspace.Session.ShouldNotBeNull().Slug).ShouldContain("Recipients may see two texts in one day.");
    }

    [Fact]
    public async Task The_details_are_the_six_the_interview_fills_and_name_no_other_tool()
    {
        var (_, cut) = await RenderAsync();

        cut.FindAll("dl.header-fields dt").Select(dt => dt.TextContent)
            .ShouldBe(["Product Manager", "Requested by", "Industry", "Application", "Expected delivery", "Target release"]);
    }

    [Fact]
    public async Task A_feature_link_the_feature_already_has_is_shown_so_it_can_be_changed()
    {
        var workspace = await OpenAsync(session =>
            H.Editor.AddByRequester(session, BriefSection.Header, HeaderField.FeatureLink, "https://acme.aha.io/features/APP-123"));
        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll("dl.header-fields dt").Select(dt => dt.TextContent).ShouldContain("Feature link");
        cut.Find("dl.header-fields").TextContent.ShouldContain("https://acme.aha.io/features/APP-123");
    }

    [Fact]
    public async Task A_feature_link_suggested_by_an_older_Kvasir_can_still_be_accepted_or_rejected()
    {
        var suggestedId = "";
        var workspace = await OpenAsync(session =>
        {
            var answer = H.Suggest(session, BriefSection.Goals, SuggestedText).SourceIds.Single();
            suggestedId = H.Editor.AddSuggestion(session, BriefSection.Header, HeaderField.FeatureLink, "https://acme.aha.io/features/APP-124", [answer]).Id;
        });
        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        var waiting = cut.Find("dl.header-fields .suggestion-inline");
        waiting.TextContent.ShouldContain("https://acme.aha.io/features/APP-124");
        ButtonTexts(waiting).ShouldBe(["Accept", "Reject"]);

        await ClickAsync(waiting.QuerySelector("button.btn:not(.btn-primary)").ShouldNotBeNull());

        workspace.Session.ShouldNotBeNull().FindItem(suggestedId).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Rejected);
        cut.WaitForAssertion(
            () => cut.FindAll("dl.header-fields dt").Select(dt => dt.TextContent).ShouldNotContain("Feature link"),
            TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_brief_without_technical_notes_shows_no_section_for_them()
    {
        var workspace = await OpenAsync(session => H.Confirm(session, BriefSection.Goals, ConfirmedText));

        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll("section.tech-notes").ShouldBeEmpty();
        cut.Markup.ShouldNotContain("Technical Notes");
        cut.FindAll(".waiting-lines").ShouldBeEmpty("no line waits");
    }

    // ---- Accept all in a section ----

    [Fact]
    public async Task One_waiting_line_has_no_accept_all_and_details_and_technical_notes_never_do()
    {
        var workspace = await OpenAsync(session =>
        {
            H.Suggest(session, BriefSection.Goals, SuggestedText);
            H.Editor.AddSuggestion(session, BriefSection.Header, HeaderField.Industry, "Parcel delivery", [session.Answers[0].Id]);
            H.Editor.AddSuggestion(session, BriefSection.Header, HeaderField.Application, "Depot screen", [session.Answers[0].Id]);
            H.Editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, NoteText, ["OV-001"]);
            H.Editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "The scale reports grams.", ["OV-001"]);
        });

        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll(".accept-all").ShouldBeEmpty();
    }

    [Fact]
    public async Task Accept_all_takes_the_lines_of_its_own_section_as_they_are_on_screen()
    {
        var ids = new List<string>();
        var workspace = await OpenAsync(session =>
        {
            ids.Add(H.Suggest(session, BriefSection.Goals, "Fewer parcels go back.").Id);
            ids.Add(H.Suggest(session, BriefSection.Goals, "Depots see late parcels.").Id);
            ids.Add(H.Suggest(session, BriefSection.NonGoals, "No new scanner.").Id);
        });
        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        var press = cut.FindAll(".accept-all button").ShouldHaveSingleItem();
        press.TextContent.Trim().ShouldBe("Accept all 2 in this section");
        press.Closest("section")!.QuerySelector("h3")!.TextContent.ShouldBe(Sections.Title(BriefSection.Goals));

        // A line Kvasir suggests after the page was drawn is not on screen yet, so the press leaves it waiting.
        var late = H.Suggest(workspace.Session!, BriefSection.Goals, "Customers get a text.");
        await ClickAsync(press);

        var session = workspace.Session!;
        workspace.Error.ShouldBeNull();
        session.Items.Where(i => i.Status == ItemStatus.Confirmed).Select(i => i.Id).ShouldBe([ids[0], ids[1]]);
        session.FindItem(late.Id)!.Status.ShouldBe(ItemStatus.Suggested);
        session.FindItem(ids[2])!.Status.ShouldBe(ItemStatus.Suggested);
        H.BriefOnDisk(session.Slug).ShouldContain("Depots see late parcels.");
        H.BriefOnDisk(session.Slug).ShouldNotContain("Customers get a text.");
        cut.FindAll(".accept-all").ShouldBeEmpty("one line waits in each section now");
    }

    [Fact]
    public async Task A_line_that_changed_while_it_was_read_is_named_as_still_waiting()
    {
        BriefItem changed = null!;
        var workspace = await OpenAsync(session =>
        {
            H.Suggest(session, BriefSection.Goals, "Fewer parcels go back.");
            changed = H.Suggest(session, BriefSection.Goals, "Depots see late parcels.");
        });
        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));
        var line = workspace.Session!.FindItem(changed.Id)!;
        line.Text = "Depots see every late parcel within a minute.";
        line.Revision = 2;

        await ClickAsync(cut.Find(".accept-all button"));

        line.Status.ShouldBe(ItemStatus.Suggested);
        cut.Find(".accept-all-left").TextContent.ShouldBe("1 line changed while you were reading, so it is still waiting.");
        workspace.Session!.Items.Count(i => i.Status == ItemStatus.Confirmed).ShouldBe(1);

        // Once that line is accepted too, nothing waits there and the note goes.
        await workspace.ConfirmAsync(line.Id, line.Revision);
        cut.Render();
        cut.FindAll(".accept-all-left").ShouldBeEmpty();
    }

    [Fact]
    public async Task Lines_that_wait_are_counted_at_the_top_and_a_new_one_is_brought_into_view()
    {
        var (workspace, cut) = await RenderAsync();

        // One line waits. The technical note is not one: it is removed, never accepted.
        Words(cut.Find(".waiting-lines")).ShouldBe("1 suggested line is waiting. It counts only when you accept it. Show it");
        cut.Find($"#line-{_suggestedId}").ClassList.ShouldContain("suggestion");
        Context.JSInterop.Invocations.Where(i => i.Identifier == "kvasir.reveal").ShouldBeEmpty("what was waiting when the feature was opened is not new");

        // The button takes the reader to it, wherever the brief is on the page.
        await ClickAsync(cut.Find("#show-waiting"));
        var shown = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.reveal");
        ((string[])shown.Arguments[0]!).ShouldBe([$"line-{_suggestedId}"]);
        shown.Arguments[1].ShouldBe(true);

        // A line Kvasir suggests while the brief is on screen is scrolled to inside the brief, never the page.
        H.ModelReplies("""{"say":"Noted.","question":"What else?","suggestions":[{"section":"non-goals","text":"No change to the scale itself.","sources":["A1"]}]}""");
        await workspace.AnswerAsync("The scale stays as it is.", AnswerKind.Answer);
        var fresh = workspace.Session!.Items.Single(i => i.Section == BriefSection.NonGoals).Id;
        cut.Render();
        cut.WaitForAssertion(() => Context.JSInterop.Invocations.Count(i => i.Identifier == "kvasir.reveal").ShouldBe(2), TimeSpan.FromSeconds(5));
        var revealed = Context.JSInterop.Invocations.Last(i => i.Identifier == "kvasir.reveal");
        ((string[])revealed.Arguments[0]!).ShouldBe([$"line-{fresh}"]);
        revealed.Arguments[1].ShouldBe(false);
        Words(cut.Find(".waiting-lines")).ShouldStartWith("2 suggested lines are waiting. Each counts only when you accept it.");

        // Accepting changes what waits, and nothing is new, so the brief stays where the reader left it.
        await ClickAsync(cut.Find($"#line-{fresh} button"));
        Context.JSInterop.Invocations.Count(i => i.Identifier == "kvasir.reveal").ShouldBe(2);
    }

    private static string Words(IElement element) =>
        string.Join(" ", element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public async Task A_technical_note_can_only_be_removed()
    {
        var (_, cut) = await RenderAsync();

        var note = cut.Find("li.brief-item.note");
        note.QuerySelector(".item-text").ShouldNotBeNull().TextContent.ShouldBe(NoteText);
        ButtonTexts(note).ShouldBe(["Remove"]);
        cut.Find("section.tech-notes").TextContent.ShouldContain("Not confirmed by you");
    }
}
