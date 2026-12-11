using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Drawings;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// Where an accepted drawing goes: the files, the page, the Kvasir file, the feature's folder.
/// And where it never goes: to a reader, or out of Kvasir before it was accepted.
/// </summary>
public sealed class DrawingOutputTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(TestData.Start);
    private readonly BriefEditor _editor;
    private readonly FolderFeatureStore _store;

    public DrawingOutputTests()
    {
        _editor = new BriefEditor(_clock);
        _store = new FolderFeatureStore(_root, _clock);
    }

    public void Dispose()
    {
        _store.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Title = "What happens when a parcel is late";

    /// <summary>A feature about late parcels with one accepted drawing under the solution.</summary>
    private (FeatureSession Session, Drawing Drawing) Feature(FeatureSession? session = null, bool accept = true)
    {
        session ??= TestData.NewSession("Late parcel alerts");
        _editor.AddByRequester(session, BriefSection.Summary, null, "Recipients hear about a late parcel before they ask.");
        _editor.AddByRequester(session, BriefSection.ProblemAndContext, null, "Depots get calls about late parcels every day.");
        var one = _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "A late parcel sends a text to the recipient.");
        var two = _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "Without a phone number an e-mail is sent.");
        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, Title, BriefSection.SolutionDirection, DrawingTests.ParcelFlow(), [one.Id, two.Id]);
        if (accept)
        {
            _editor.ConfirmDrawing(session, drawing.Id);
        }

        return (session, drawing);
    }

    /// <summary>The same feature as a developer has it after accepting it as it was sent, with a drawing of their own plan.</summary>
    private FeatureSession Received(ReceivedMode mode, bool withPlanDrawing = true)
    {
        var (sender, _) = Feature();
        var session = TestData.NewSession("Late parcel alerts");
        _editor.AddReceived(session, KvasirFileTests.Sent(sender), "ab12", mode);
        if (withPlanDrawing)
        {
            var first = _editor.AddByRequester(session, BriefSection.PlanSlices, null, "First the text message, then the e-mail.");
            var plan = _editor.AddDrawingSuggestion(session, DrawingKind.Sequence, "Who tells whom", BriefSection.PlanSlices, DrawingTests.ParcelSequence(), [first.Id]);
            _editor.ConfirmDrawing(session, plan.Id);
        }

        return session;
    }

    // ---- The files

    [Fact]
    public void The_brief_shows_an_accepted_drawing_under_its_section_as_frozen()
    {
        var (session, _) = Feature();

        RenderedFilesTests.Golden("brief-with-drawing.md", BriefMarkdownRenderer.Render(ConfirmedBrief.From(session)));
    }

    [Fact]
    public void The_planning_page_shows_it_with_its_caption_and_the_list_form()
    {
        var (session, drawing) = Feature();

        var page = PlanningPage.Build(ConfirmedBrief.From(session)).ToMarkdown();

        page.ShouldContain($"![{Title}](drawings/D1.svg)");
        page.ShouldContain("_Drawn by Kvasir from lines of the brief. Accepted by the requester._");
        drawing.Status.ShouldBe(ItemStatus.Confirmed);
        page.ShouldContain("- Is there a phone number? → Send an e-mail (no)");
        page.IndexOf("![", StringComparison.Ordinal).ShouldBeGreaterThan(page.IndexOf("## Solution Direction", StringComparison.Ordinal));
        var next = page.IndexOf("\n## ", page.IndexOf("## Solution Direction", StringComparison.Ordinal), StringComparison.Ordinal);
        (next < 0 || page.IndexOf("![", StringComparison.Ordinal) < next).ShouldBeTrue("the picture stands under its own section");
    }

    [Fact]
    public void A_title_can_not_end_the_link_to_its_picture()
    {
        var (session, one) = (TestData.NewSession(), (BriefItem?)null);
        one = _editor.AddByRequester(session, BriefSection.Goals, null, "Depots get fewer calls.");
        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "Calls](https://example.com) [x", BriefSection.Goals, DrawingTests.ParcelFlow(), [one.Id]);
        _editor.ConfirmDrawing(session, drawing.Id);

        BriefMarkdownRenderer.Render(ConfirmedBrief.From(session)).ShouldContain("![Calls\\](https://example.com) \\[x](drawings/D1.svg)");
    }

    [Fact]
    public void A_drawing_that_waits_or_was_removed_is_in_no_file()
    {
        var (waiting, _) = Feature(accept: false);
        var (removed, drawing) = Feature();
        _editor.RejectDrawing(removed, drawing.Id);

        foreach (var session in new[] { waiting, removed })
        {
            var brief = ConfirmedBrief.From(session);
            BriefMarkdownRenderer.Render(brief).ShouldNotContain("drawings/");
            PlanningPage.Build(brief).ToMarkdown().ShouldNotContain("drawings/");
            ConfluencePageRenderer.Render(brief, "a1").ShouldNotContain("ac:image");
            ConfluencePageRenderer.Pictures(brief).ShouldBeEmpty();
            SentBrief.From(brief, new SendStamp("Dana Sender", KvasirFileTests.SentAt, session.Id, session.Revision)).Drawings.ShouldBeNull();
        }
    }

    [Fact]
    public void Readers_and_critics_get_the_lines_and_never_a_drawing()
    {
        var (session, _) = Feature();

        var forReaders = BriefMarkdownRenderer.RenderForReaders(ConfirmedBrief.From(session));

        forReaders.ShouldContain("A late parcel sends a text to the recipient.");
        forReaders.ShouldNotContain(Title);
        forReaders.ShouldNotContain("drawings/");
        forReaders.ShouldNotContain("Drawn by Kvasir");
        forReaders.ShouldNotContain("→");
        forReaders.ShouldNotContain("[B", Case.Sensitive, "and no source tags");
    }

    [Fact]
    public void The_developers_plan_shows_its_own_drawing_and_the_brief_never_does()
    {
        var session = Received(ReceivedMode.Accepted);
        var brief = ConfirmedBrief.From(session);

        var plan = DeveloperPlan.Build(brief).ToMarkdown();
        var briefFile = BriefMarkdownRenderer.Render(brief);

        plan.ShouldContain("![Who tells whom](drawings/D2.svg)");
        plan.ShouldContain("_Drawn by Kvasir from lines of the developer's plan. Accepted by the developer._");
        plan.ShouldNotContain(Title);
        briefFile.ShouldContain($"![{Title}](drawings/D1.svg)");
        briefFile.ShouldContain("It came with the brief.");
        briefFile.ShouldNotContain("Who tells whom");
        PlanningPage.Build(brief).ToMarkdown().ShouldNotContain("Who tells whom");
    }

    // ---- The page

    [Fact]
    public void A_page_shows_the_picture_as_a_file_attached_to_it_as_frozen()
    {
        var session = Received(ReceivedMode.Accepted);
        var brief = ConfirmedBrief.From(session);

        var page = ConfluencePageRenderer.Render(brief, "a1");
        var pictures = ConfluencePageRenderer.Pictures(brief);

        RenderedFilesTests.Golden("confluence-page-with-drawings.xml", page);
        pictures.Select(p => p.Drawing.Id).ShouldBe(["D1", "D2"]);
        foreach (var (name, drawing) in pictures)
        {
            ConfluencePageRenderer.IsAttachmentName(name).ShouldBeTrue(name);
            name.ShouldStartWith($"kvasir-{drawing.Id}-");
            page.ShouldContain($"<ac:image><ri:attachment ri:filename=\"{name}\" /></ac:image>");
        }

        page.IndexOf(pictures[1].FileName, StringComparison.Ordinal).ShouldBeGreaterThan(page.IndexOf(DeveloperPlan.Heading, StringComparison.Ordinal), "the plan's drawing is in the plan");
    }

    [Fact]
    public void A_changed_drawing_is_another_file_and_the_same_drawing_is_the_same_file()
    {
        var (session, drawing) = Feature();
        var same = new Drawing { Id = drawing.Id, Kind = drawing.Kind, Title = drawing.Title, Section = drawing.Section, Data = DrawingTests.ParcelFlow(), SourceIds = ["B9"] };
        var other = new Drawing { Id = drawing.Id, Kind = drawing.Kind, Title = drawing.Title + "!", Section = drawing.Section, Data = DrawingTests.ParcelFlow(), SourceIds = drawing.SourceIds };

        SvgDrawing.AttachmentName(same).ShouldBe(SvgDrawing.AttachmentName(drawing));
        SvgDrawing.AttachmentName(other).ShouldNotBe(SvgDrawing.AttachmentName(drawing));
        session.Drawings.ShouldNotBeNull();
    }

    // ---- The Kvasir file

    [Fact]
    public void A_drawing_travels_in_a_Kvasir_file_and_counts_when_the_brief_is_accepted_as_it_is()
    {
        var (sender, _) = Feature();
        var file = KvasirFileTests.Write(KvasirFileTests.Sent(sender));
        var read = KvasirFile.TryRead(file);
        read.Ok.ShouldBeTrue();
        var session = TestData.NewSession("Late parcel alerts");

        _editor.AddReceived(session, read.Brief!, read.Checksum!, ReceivedMode.Accepted);

        file.ShouldContain($"Drawing: {Title}");
        file.ShouldContain("- Parcel is late → Is there a phone number?");
        var drawing = ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem();
        drawing.OutOfDate.ShouldBeFalse();
        drawing.Drawing.Received.ShouldBeTrue();
        drawing.Caption.ShouldEndWith("It came with the brief.");
        drawing.Drawing.SourceIds.ShouldAllBe(id => session.FindItem(id)!.Section == BriefSection.SolutionDirection);
        SvgDrawing.Render(drawing.Drawing).ShouldBe(SvgDrawing.Render(sender.Drawings![0]));
        Should.Throw<BriefRuleException>(() => _editor.RejectDrawing(session, drawing.Drawing.Id)).Message.ShouldBe(BriefEditor.AcceptedAsReceived);
    }

    [Fact]
    public void Gone_through_again_a_received_drawing_waits_until_its_lines_and_then_it_are_accepted()
    {
        var session = Received(ReceivedMode.Reviewed, withPlanDrawing: false);
        var drawing = session.Drawings.ShouldNotBeNull().ShouldHaveSingleItem();

        drawing.Status.ShouldBe(ItemStatus.Suggested);
        ConfirmedBrief.From(session).Drawings.ShouldBeEmpty();
        Should.Throw<BriefRuleException>(() => _editor.ConfirmDrawing(session, drawing.Id));

        foreach (var id in drawing.SourceIds)
        {
            _editor.Confirm(session, id, session.FindItem(id)!.Revision);
        }

        _editor.ConfirmDrawing(session, drawing.Id);
        ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem().Caption.ShouldEndWith("Accepted by the requester.");
    }

    [Fact]
    public void Going_through_an_accepted_brief_again_makes_its_drawing_wait_and_keeps_the_developers_own()
    {
        var session = Received(ReceivedMode.Accepted);

        _editor.ReopenReceived(session, PickedUpRole.Reviewer);

        session.FindDrawing("D1")!.Status.ShouldBe(ItemStatus.Suggested);
        session.FindDrawing("D2")!.Status.ShouldBe(ItemStatus.Confirmed);
        ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem().Drawing.Id.ShouldBe("D2");
    }

    [Fact]
    public void A_drawing_the_sender_knew_was_out_of_date_arrives_out_of_date()
    {
        var (sender, drawing) = Feature();
        _editor.Edit(sender, drawing.SourceIds[0], "A late parcel sends a text and an e-mail.");
        var sent = KvasirFileTests.Sent(sender);
        var session = TestData.NewSession("Late parcel alerts");

        _editor.AddReceived(session, sent, "ab12", ReceivedMode.Accepted);

        sent.Drawings.ShouldNotBeNull().ShouldHaveSingleItem().OutOfDate.ShouldBeTrue();
        KvasirFileTests.Write(sent).ShouldContain("(a line it shows was changed since, so it may be out of date)");
        ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem().OutOfDate.ShouldBeTrue();
    }

    [Theory]
    [InlineData("\"id\":\"D1\"", "\"id\":\"../D1\"")]
    [InlineData("\"id\":\"D1\"", "\"id\":\"D01\"")]
    [InlineData("\"section\":\"solution\",\"data\"", "\"section\":\"header\",\"data\"")]
    [InlineData("\"section\":\"solution\",\"data\"", "\"section\":\"plan-slices\",\"data\"")]
    [InlineData("\"shape\":\"decision\"", "\"shape\":\"cloud\"")]
    [InlineData("\"kind\":\"flow\"", "\"kind\":\"mindmap\"")]
    [InlineData("\"to\":\"q1\"", "\"to\":\"nowhere\"")]
    [InlineData("\"lines\":[\"B3\",\"B4\"]", "\"lines\":[\"B3\",\"B99\"]")]
    [InlineData("\"lines\":[\"B3\",\"B4\"]", "\"lines\":[\"B3\",\"B3\"]")]
    [InlineData("\"lines\":[\"B3\",\"B4\"]", "\"lines\":[]")]
    [InlineData("\"lines\":[\"B3\",\"B4\"]", "\"lines\":[\"B3\",\"B4\"],\"script\":\"x\"")]
    public void A_file_whose_drawing_breaks_a_rule_is_refused_whole(string from, string to)
    {
        var (sender, _) = Feature();
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(sender)));
        json.ShouldContain(from);

        var read = KvasirFile.TryRead(KvasirFileTests.Block(json.Replace(from, to, StringComparison.Ordinal)));

        read.Ok.ShouldBeFalse();
        read.Brief.ShouldBeNull();
    }

    [Fact]
    public void An_earlier_format_holds_no_drawing()
    {
        var (sender, _) = Feature();
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(sender)));
        var asFormatTwo = System.Text.RegularExpressions.Regex.Replace(json.Replace("\"format\":3", "\"format\":2", StringComparison.Ordinal), "\"key\":\"B\\d+\",", "");

        KvasirFile.TryRead(KvasirFileTests.Block(asFormatTwo, 2)).Ok.ShouldBeFalse();
    }

    [Fact]
    public void An_update_says_that_a_drawing_was_added_changed_or_removed()
    {
        var (session, drawing) = Feature(accept: false);
        var before = KvasirFileTests.Sent(session);
        _editor.ConfirmDrawing(session, drawing.Id);
        var with = KvasirFileTests.Sent(session);
        _editor.Edit(session, drawing.SourceIds[0], "A late parcel sends a text and an e-mail.");
        var outOfDate = KvasirFileTests.Sent(session);
        _editor.RejectDrawing(session, drawing.Id);
        var without = KvasirFileTests.Sent(session);

        BriefChanges.Same(before, with).ShouldBeFalse();
        BriefChanges.Between(before, with).ShouldHaveSingleItem().ShouldBe(new BriefChange(BriefChangeKind.Added, BriefChanges.DrawingsPart, Title));
        BriefChanges.Between(with, outOfDate).ShouldContain(new BriefChange(BriefChangeKind.Changed, BriefChanges.DrawingsPart, Title));
        BriefChanges.Between(outOfDate, without).ShouldHaveSingleItem().ShouldBe(new BriefChange(BriefChangeKind.Removed, BriefChanges.DrawingsPart, Title));
        ConfluencePageRenderer.ChangeText(new SentChange { Kind = BriefChangeKind.Added, Part = BriefChanges.DrawingsPart, Text = Title }).ShouldBe($"Added under “Drawings”: {Title}");
        ConfluencePageRenderer.ChangeText(new SentChange { Kind = BriefChangeKind.Changed, Part = BriefChanges.DrawingsPart, Text = Title }).ShouldBe($"Changed under “Drawings”: {Title}");
    }

    // ---- The folder

    [Fact]
    public async Task The_folder_holds_the_picture_of_each_accepted_drawing_and_drops_it_when_it_no_longer_counts()
    {
        var created = await _store.CreateAsync("Late parcel alerts", null, Ct);
        var (session, drawing) = Feature(created, accept: false);
        var folder = Path.Combine(_root, session.Slug, "drawings");
        await _store.SaveAsync(session, Ct);
        Directory.Exists(folder).ShouldBeFalse("a drawing that waits is not written");

        _editor.ConfirmDrawing(session, drawing.Id);
        await _store.SaveAsync(session, Ct);

        var picture = Path.Combine(folder, "D1.svg");
        (await File.ReadAllTextAsync(picture, Ct)).ShouldBe(SvgDrawing.Render(drawing));
        (await File.ReadAllTextAsync(Path.Combine(_root, session.Slug, FolderFeatureStore.BriefFileName), Ct)).ShouldContain("](drawings/D1.svg)");
        (await _store.LoadAsync(session.Slug, Ct)).ShouldNotBeNull().Drawings.ShouldNotBeNull().ShouldHaveSingleItem().Status.ShouldBe(ItemStatus.Confirmed);

        // The person's own file in that folder is not Kvasir's to remove.
        await File.WriteAllTextAsync(Path.Combine(folder, "my-sketch.svg"), "<svg/>", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "D7.txt"), "notes", Ct);
        _editor.RejectDrawing(session, drawing.Id);
        await _store.SaveAsync(session, Ct);

        File.Exists(picture).ShouldBeFalse();
        File.Exists(Path.Combine(folder, "my-sketch.svg")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "D7.txt")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_stored_drawing_with_an_id_that_is_a_path_writes_nothing_anywhere()
    {
        var created = await _store.CreateAsync("Late parcel alerts", null, Ct);
        var (session, drawing) = Feature(created);
        session.Drawings =
        [
            new Drawing
            {
                Id = "../../outside", Kind = drawing.Kind, Title = drawing.Title, Section = drawing.Section, Data = drawing.Data,
                SourceIds = drawing.SourceIds, Status = ItemStatus.Confirmed, SourceRevisions = drawing.SourceRevisions,
            },
        ];

        await _store.SaveAsync(session, Ct);

        Directory.EnumerateFiles(_root, "*.svg", SearchOption.AllDirectories).ShouldBeEmpty();
        Directory.EnumerateFiles(Path.GetDirectoryName(_root)!, "outside*").ShouldBeEmpty();
        Should.Throw<ArgumentException>(() => SvgDrawing.FileName(session.Drawings[0]));
    }

    [Fact]
    public void A_drawing_under_the_summary_is_in_what_the_receiver_reads_before_accepting()
    {
        var session = TestData.NewSession("Late parcel alerts");
        var summary = _editor.AddByRequester(session, BriefSection.Summary, null, "Recipients hear about a late parcel before they ask.");
        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "SUMMARY-DRAWING", BriefSection.Summary, DrawingTests.ParcelFlow(), [summary.Id]);
        _editor.ConfirmDrawing(session, drawing.Id);
        var sent = KvasirFileTests.Sent(session);

        var readable = SentBriefDocument.Build(sent).ToMarkdown();

        readable.ShouldContain("Drawing: SUMMARY-DRAWING");
        readable.ShouldContain("- Parcel is late → Is there a phone number?");
        BriefSummary.Of(sent).Facts.ShouldContain(new MarkdownField("Drawings", "1, drawn by the sender's Kvasir from lines the sender accepted"));
        BriefSummary.Of(KvasirFileTests.Sent(TestData.NewSession())).Facts.ShouldNotContain(f => f.Name == "Drawings");
    }

    [Fact]
    public void Every_drawing_a_file_holds_is_in_its_readable_part()
    {
        var session = Received(ReceivedMode.Accepted);
        var sent = KvasirFileTests.Sent(session);
        var readable = SentBriefDocument.Build(sent).ToMarkdown();

        foreach (var drawing in sent.Drawings.ShouldNotBeNull())
        {
            readable.ShouldContain("Drawing: " + drawing.Title);
        }

        SentBriefDocument.Build(sent, withPlan: false).ToMarkdown().ShouldNotContain("Who tells whom", Case.Sensitive, "the plan's drawing goes with the plan");
        BriefSummary.Of(sent, withPlan: false).Facts.Single(f => f.Name == "Drawings").Value.ShouldStartWith("1,");
        BriefSummary.Of(sent).Facts.Single(f => f.Name == "Drawings").Value.ShouldStartWith("2,");
    }
}
