using Bunit;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Drawings;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Modules;
using Kvasir.Web.Services;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// A drawing on screen: it waits under its section until it is accepted, says so when a line it
/// shows changed, and is offered as a picture where the files are.
/// </summary>
public sealed class DrawingsTests : ComponentTestBase
{
    private const string Title = "What happens when a parcel is late";
    private const string One = "A late parcel sends a text to the recipient.";
    private const string Two = "Without a phone number an e-mail is sent.";
    private const string Three = "The depot sees who was told.";

    private string _one = "";
    private string _waiting = "";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    internal static DrawingData Flow() => new()
    {
        Boxes =
        [
            new() { Id = "start", Text = "Parcel is late", Shape = BoxShape.End },
            new() { Id = "q1", Text = "Is there a phone number?", Shape = BoxShape.Decision },
            new() { Id = "text", Text = "Send a text message" },
            new() { Id = "mail", Text = "Send an e-mail" },
        ],
        Arrows =
        [
            new() { From = "start", To = "q1" },
            new() { From = "q1", To = "text", Label = "yes" },
            new() { From = "q1", To = "mail", Label = "no" },
        ],
    };

    /// <summary>A feature with a drawing of two lines under the solution. With <paramref name="lineWaits"/>, one of them is only suggested.</summary>
    private Task<FeatureWorkspace> FeatureAsync(bool accept = false, bool lineWaits = false) => OpenAsync(session =>
    {
        _one = H.Confirm(session, BriefSection.SolutionDirection, One).Id;
        var two = lineWaits ? H.Suggest(session, BriefSection.SolutionDirection, Two) : H.Confirm(session, BriefSection.SolutionDirection, Two);
        _waiting = two.Id;
        var drawing = H.Editor.AddDrawingSuggestion(session, DrawingKind.Flow, Title, BriefSection.SolutionDirection, Flow(), [_one, two.Id]);
        if (accept)
        {
            H.Editor.ConfirmDrawing(session, drawing.Id);
        }
    });

    private IRenderedComponent<BriefPanel> Panel(FeatureWorkspace workspace) => Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

    [Fact]
    public async Task A_suggested_drawing_is_shown_under_its_section_with_the_picture_and_the_list()
    {
        var cut = Panel(await FeatureAsync());

        var drawing = cut.Find(".brief-drawing.suggestion");
        drawing.Id.ShouldBe("line-D1");
        drawing.QuerySelector(".suggestion-label")!.TextContent.Trim().ShouldBe("Suggested drawing");
        drawing.QuerySelector(".drawing-title")!.TextContent.ShouldBe(Title);
        drawing.QuerySelector("svg").ShouldNotBeNull().GetAttribute("role").ShouldBe("img");
        drawing.QuerySelector("svg")!.InnerHtml.ShouldContain("var(--text)", Case.Sensitive, "on screen the picture follows light and dark");
        drawing.QuerySelectorAll(".drawing-text li").Select(l => l.TextContent).ShouldContain("Is there a phone number? → Send an e-mail (no)");
        ButtonTexts(drawing).ShouldBe(["Show the lines it was drawn from", "Accept", "Reject"]);
        cut.Find(".waiting-lines strong").TextContent.ShouldBe("1 suggested drawing is waiting.");
        cut.Find(".brief-drawing").ParentElement!.QuerySelector("h3")!.TextContent.ShouldBe(Sections.Title(BriefSection.SolutionDirection));
    }

    [Fact]
    public async Task Accepting_it_puts_it_in_the_brief_and_writes_its_picture()
    {
        var workspace = await FeatureAsync();
        var cut = Panel(workspace);
        var slug = workspace.Session.ShouldNotBeNull().Slug;
        H.BriefOnDisk(slug).ShouldNotContain("drawings/");

        await ClickAsync(cut.Find(".brief-drawing button.btn-primary"));

        workspace.Error.ShouldBeNull();
        ConfirmedBrief.From(workspace.Session.ShouldNotBeNull()).Drawings.ShouldHaveSingleItem().Drawing.Title.ShouldBe(Title);
        H.BriefOnDisk(slug).ShouldContain($"![{Title}](drawings/D1.svg)");
        cut.WaitForAssertion(() => ButtonTexts(cut.Find(".brief-drawing.confirmed")).ShouldBe(["Show the lines it was drawn from", "Remove"]), Patience);
        cut.FindAll(".waiting-lines").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_drawing_that_shows_a_line_not_accepted_yet_can_not_be_accepted()
    {
        var workspace = await FeatureAsync(lineWaits: true);
        var cut = Panel(workspace);

        var drawing = cut.Find(".brief-drawing.suggestion");
        drawing.QuerySelector("button.btn-primary")!.HasAttribute("disabled").ShouldBeTrue();
        drawing.QuerySelector(".drawing-needs")!.TextContent.ShouldBe("It shows a line that is not accepted yet. Accept that line first.");
        cut.Find(".waiting-lines strong").TextContent.ShouldBe("1 suggested line and 1 drawing are waiting.");

        await workspace.ConfirmAsync(_waiting, workspace.Session!.FindItem(_waiting)!.Revision);
        cut.Render();

        cut.WaitForAssertion(() => cut.Find(".brief-drawing button.btn-primary").HasAttribute("disabled").ShouldBeFalse(), Patience);
        cut.FindAll(".drawing-needs").ShouldBeEmpty();
    }

    [Fact]
    public async Task Rejecting_a_suggested_drawing_takes_it_away()
    {
        var workspace = await FeatureAsync();
        var cut = Panel(workspace);

        await ClickAsync(cut.FindAll(".brief-drawing button").Single(b => b.TextContent.Trim() == "Reject"));

        cut.WaitForAssertion(() => cut.FindAll(".brief-drawing").ShouldBeEmpty(), Patience);
        workspace.Session!.Drawings.ShouldNotBeNull().ShouldHaveSingleItem().Status.ShouldBe(ItemStatus.Rejected);
    }

    [Fact]
    public async Task An_accepted_drawing_whose_line_changed_says_so_and_can_be_kept_or_removed()
    {
        var workspace = await FeatureAsync(accept: true);
        var cut = Panel(workspace);
        cut.FindAll(".drawing-out-of-date").ShouldBeEmpty();

        await workspace.EditAsync(_one, "A late parcel sends a text and an e-mail to the recipient.");
        cut.Render();

        cut.WaitForAssertion(() => cut.Find(".drawing-out-of-date").TextContent.ShouldStartWith("A line it shows was changed after the drawing was accepted."), Patience);
        ButtonTexts(cut.Find(".brief-drawing")).ShouldBe(["Show the lines it was drawn from", "Keep it as it is", "Remove"]);

        await ClickAsync(cut.FindAll(".brief-drawing button").Single(b => b.TextContent.Trim() == "Keep it as it is"));

        cut.WaitForAssertion(() => cut.FindAll(".drawing-out-of-date").ShouldBeEmpty(), Patience);
        ConfirmedBrief.From(workspace.Session!).Drawings.ShouldHaveSingleItem().OutOfDate.ShouldBeFalse();
    }

    [Fact]
    public async Task An_accepted_drawing_whose_line_is_gone_is_left_out_and_says_so()
    {
        var workspace = await FeatureAsync(accept: true);
        var cut = Panel(workspace);

        await workspace.RejectAsync(_one);
        cut.Render();

        cut.WaitForAssertion(() => cut.Find(".drawing-left-out").TextContent.ShouldBe("A line it shows is no longer in the brief, so the drawing is left out of every export."), Patience);
        ButtonTexts(cut.Find(".brief-drawing")).ShouldBe(["Show the lines it was drawn from", "Remove"]);
        H.BriefOnDisk(workspace.Session!.Slug).ShouldNotContain("drawings/");
    }

    [Fact]
    public async Task A_section_with_three_accepted_lines_offers_a_drawing_and_asking_runs_one_turn()
    {
        var workspace = await OpenAsync(session =>
        {
            H.Confirm(session, BriefSection.SolutionDirection, One);
            H.Confirm(session, BriefSection.SolutionDirection, Two);
            H.Confirm(session, BriefSection.Goals, "Depots get fewer calls.");
            H.Confirm(session, BriefSection.OpenQuestions, "Who pays for the texts?");
            H.Confirm(session, BriefSection.OpenQuestions, "Which carrier is first?");
            H.Confirm(session, BriefSection.OpenQuestions, "Is e-mail enough?");
        });
        var cut = Panel(workspace);
        cut.FindAll("button.draw-this").ShouldBeEmpty("two lines are too few, and open questions are never drawn");

        var third = (await AddAsync(workspace, BriefSection.SolutionDirection, Three)).Id;
        cut.Render();
        cut.WaitForAssertion(() => cut.FindAll("button.draw-this").Count.ShouldBe(1), Patience);
        var lines = workspace.Session!.Items.Where(i => i.Section == BriefSection.SolutionDirection).Select(i => i.Id).ToList();
        H.ModelReplies($$"""
            {"say":"A drawing is waiting on the right.","question":"Who gets the text first?","suggestions":[],
             "drawings":[{"kind":"flow","title":"{{Title}}","section":"solution","sources":["{{lines[0]}}","{{lines[1]}}","{{third}}"],
               "boxes":[{"id":"a","text":"Parcel is late","shape":"end"},{"id":"b","text":"Send a text"},{"id":"c","text":"Depot sees who was told","shape":"end"}],
               "arrows":[{"from":"a","to":"b"},{"from":"b","to":"c"}]}]}
            """);
        var answers = workspace.Session.Answers.Count;

        await ClickAsync(cut.Find("button.draw-this"));

        cut.WaitForAssertion(() => cut.Find(".brief-drawing.suggestion .drawing-title").TextContent.ShouldBe(Title), Patience);
        workspace.Error.ShouldBeNull();
        workspace.Session.Answers.Count.ShouldBe(answers, "asking for a drawing records nothing as said");
        cut.FindAll("button.draw-this").ShouldBeEmpty("one drawing waits in the section, so no second one is asked for");
        ConfirmedBrief.From(workspace.Session).Drawings.ShouldBeEmpty();
    }

    [Fact]
    public async Task When_Kvasir_finds_nothing_to_draw_it_says_so_and_shows_no_error()
    {
        var workspace = await OpenAsync(session =>
        {
            H.Confirm(session, BriefSection.Goals, "Depots get fewer calls.");
            H.Confirm(session, BriefSection.Goals, "Recipients know before they ask.");
            H.Confirm(session, BriefSection.Goals, "Fewer parcels go back.");
        });
        var cut = Panel(workspace);
        H.ModelReplies("""{"say":"These goals have no order or hand-over to draw.","question":"Which goal matters most?","suggestions":[]}""");

        await ClickAsync(cut.Find("button.draw-this"));

        cut.WaitForAssertion(() => cut.Find(".workspace-notice").TextContent.ShouldBe(FeatureWorkspace.NothingToDraw), Patience);
        workspace.Error.ShouldBeNull();
        workspace.Session!.Drawings.ShouldBeNull();
    }

    [Fact]
    public async Task The_export_step_names_a_drawing_that_waits_or_may_be_out_of_date()
    {
        var workspace = await FeatureAsync();
        H.UseModules(Context.Services);
        IRenderedComponent<ExportView> Export() => Context.Render<ExportView>(p => p.Add(x => x.Workspace, workspace));

        Export().Find(".gate-drawing").TextContent.ShouldBe("1 suggested drawing is not accepted yet. Only accepted drawings are exported.");

        await workspace.AcceptDrawingAsync("D1");
        Export().FindAll(".gate-drawing").ShouldBeEmpty();

        await workspace.EditAsync(_one, "A late parcel sends a text and an e-mail to the recipient.");
        Export().Find(".gate-drawing").TextContent.ShouldStartWith($"The drawing “{Title}” may be out of date: a line it shows was changed.");

        await workspace.RejectAsync(_one);
        Export().Find(".gate-drawing").TextContent.ShouldBe($"The drawing “{Title}” is left out: a line it shows is no longer in the brief.");
    }

    [Fact]
    public async Task The_files_show_an_accepted_drawing_and_offer_its_picture()
    {
        var workspace = await FeatureAsync(accept: true);
        H.UseModules(Context.Services);
        var cut = Context.Render<DownloadTab>(p => p.Add(x => x.Feature, workspace));

        var row = cut.WaitForElement(".brief-drawings .brief-file", Patience);
        row.TextContent.ShouldContain(Title);
        row.QuerySelector("code")!.TextContent.ShouldBe("D1.svg");
        row.TextContent.ShouldContain("Drawn by Kvasir from lines of the brief. Accepted by the requester.");

        await ClickAsync(row.QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Show"));
        cut.WaitForAssertion(() => cut.Find(".brief-drawings svg").ShouldNotBeNull(), Patience);

        await ClickAsync(cut.FindAll(".brief-drawings button").Single(b => b.TextContent.Trim() == "Download"));

        var download = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.download");
        download.Arguments[0].ShouldBe("D1.svg");
        download.Arguments[1].ShouldBe(SvgDrawing.Render(workspace.Session!.Drawings![0]), "the file has the fixed colours of a page, not the screen's");
        download.Arguments[2].ShouldBe("image/svg+xml");

        // The brief shown in the tab holds the drawing too.
        await ClickAsync(cut.FindAll(".brief-files:not(.brief-drawings) button").First(b => b.TextContent.Trim() == "Show"));
        cut.WaitForAssertion(() => cut.Find(".md-view svg").ShouldNotBeNull(), Patience);
        cut.Find(".md-view .drawing-title").TextContent.ShouldBe(Title);
    }

    [Fact]
    public async Task A_feature_without_a_drawing_shows_none_anywhere()
    {
        var workspace = await OpenAsync(session => H.Confirm(session, BriefSection.Goals, "Depots get fewer calls."));
        H.UseModules(Context.Services);

        Panel(workspace).FindAll(".brief-drawing, .draw-this").ShouldBeEmpty();
        Context.Render<DownloadTab>(p => p.Add(x => x.Feature, workspace)).FindAll(".brief-drawings").ShouldBeEmpty();
    }

    [Fact]
    public void A_drawing_that_breaks_the_rules_is_not_drawn()
    {
        var broken = new Drawing { Id = "D1", Kind = DrawingKind.Flow, Title = Title, Section = BriefSection.Goals, Data = new DrawingData(), SourceIds = ["B1"] };

        var cut = Context.Render<DrawingView>(p => p.Add(x => x.Drawing, broken));

        cut.FindAll("svg").ShouldBeEmpty();
        cut.Find(".drawing-broken").TextContent.ShouldBe("This drawing can't be shown.");
    }

    private static async Task<BriefItem> AddAsync(FeatureWorkspace workspace, BriefSection section, string text)
    {
        await workspace.AddAsync(section, null, text);
        return workspace.Session!.Items.Last(i => i.Section == section);
    }
}
