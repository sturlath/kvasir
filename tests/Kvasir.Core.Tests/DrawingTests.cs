using System.Xml.Linq;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish.Drawings;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// A drawing is a picture of lines the requester confirmed. It is suggested, cites lines only,
/// counts once accepted, and leaves Kvasir only while every line it shows is in the brief.
/// </summary>
public sealed class DrawingTests
{
    private readonly ManualClock _clock = new(TestData.Start);
    private readonly BriefEditor _editor;

    public DrawingTests() => _editor = new BriefEditor(_clock);

    internal static DrawingData Flow(params (string From, string To, string? Label)[] arrows)
    {
        var ids = arrows.SelectMany(a => new[] { a.From, a.To }).Distinct().ToList();
        return new DrawingData
        {
            Boxes = [.. ids.Select(id => new DrawingBox { Id = id, Text = $"Step {id}", Shape = id.StartsWith('q') ? BoxShape.Decision : id is "start" or "end" ? BoxShape.End : BoxShape.Step })],
            Arrows = [.. arrows.Select(a => new DrawingArrow { From = a.From, To = a.To, Label = a.Label })],
        };
    }

    internal static DrawingData ParcelFlow() => new()
    {
        Boxes =
        [
            new() { Id = "start", Text = "Parcel is late", Shape = BoxShape.End },
            new() { Id = "q1", Text = "Is there a phone number?", Shape = BoxShape.Decision },
            new() { Id = "text", Text = "Send a text message to the recipient" },
            new() { Id = "mail", Text = "Send an e-mail" },
            new() { Id = "end", Text = "Recipient knows", Shape = BoxShape.End },
        ],
        Arrows =
        [
            new() { From = "start", To = "q1" },
            new() { From = "q1", To = "text", Label = "yes" },
            new() { From = "q1", To = "mail", Label = "no" },
            new() { From = "text", To = "end" },
            new() { From = "mail", To = "end" },
        ],
    };

    internal static DrawingData ParcelSequence() => new()
    {
        Actors = [new() { Id = "carrier", Name = "Carrier" }, new() { Id = "kv", Name = "Alert service" }, new() { Id = "r", Name = "Recipient" }],
        Messages =
        [
            new() { From = "carrier", To = "kv", Text = "Parcel 4711 is late" },
            new() { From = "kv", To = "kv", Text = "Look up the recipient" },
            new() { From = "kv", To = "r", Text = "Your parcel comes tomorrow" },
            new() { From = "r", To = "kv", Text = "Thanks", Reply = true },
        ],
    };

    private (FeatureSession Session, BriefItem One, BriefItem Two) Feature()
    {
        var session = TestData.NewSession();
        var one = _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "A late parcel sends a text to the recipient.");
        var two = _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "Without a phone number an e-mail is sent.");
        return (session, one, two);
    }

    // ---- The rule

    [Fact]
    public void A_suggested_drawing_is_not_in_the_confirmed_brief_until_the_requester_accepts_it()
    {
        var (session, one, two) = Feature();

        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "What happens when a parcel is late", BriefSection.SolutionDirection, ParcelFlow(), [one.Id, two.Id]);

        drawing.Id.ShouldBe("D1");
        drawing.Status.ShouldBe(ItemStatus.Suggested);
        ConfirmedBrief.From(session).Drawings.ShouldBeEmpty();

        _editor.ConfirmDrawing(session, drawing.Id);

        var confirmed = ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem();
        confirmed.OutOfDate.ShouldBeFalse();
        confirmed.Caption.ShouldBe("Drawn by Kvasir from lines of the brief. Accepted by the requester.");
        ConfirmedBrief.From(session).DrawingsOf(BriefSection.SolutionDirection).ShouldHaveSingleItem();
        ConfirmedBrief.From(session).DrawingsOf(BriefSection.Goals).ShouldBeEmpty();
    }

    [Fact]
    public void A_drawing_can_not_be_accepted_while_a_line_it_shows_is_only_suggested()
    {
        var (session, one, _) = Feature();
        var answer = session.AddAnswer("We also call them.");
        var waiting = _editor.AddSuggestion(session, BriefSection.SolutionDirection, null, "The depot calls the recipient.", [answer.Id]);
        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "Late parcel", BriefSection.SolutionDirection, ParcelFlow(), [one.Id, waiting.Id]);

        var refused = Should.Throw<BriefRuleException>(() => _editor.ConfirmDrawing(session, drawing.Id));

        refused.Message.ShouldBe(BriefEditor.DrawingNeedsLines([waiting.Id]));
        drawing.Status.ShouldBe(ItemStatus.Suggested);

        _editor.Confirm(session, waiting.Id, waiting.Revision);
        _editor.ConfirmDrawing(session, drawing.Id);
        drawing.Status.ShouldBe(ItemStatus.Confirmed);
    }

    [Fact]
    public void A_drawing_cites_lines_only_and_never_an_answer_a_material_or_a_line_that_is_gone()
    {
        var (session, one, two) = Feature();
        var answer = session.AddAnswer("x");
        _editor.Reject(session, two.Id);

        Should.Throw<BriefRuleException>(() => _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "T", BriefSection.SolutionDirection, ParcelFlow(), [answer.Id]));
        Should.Throw<BriefRuleException>(() => _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "T", BriefSection.SolutionDirection, ParcelFlow(), [one.Id, two.Id]));
        Should.Throw<BriefRuleException>(() => _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "T", BriefSection.SolutionDirection, ParcelFlow(), [one.Id, "B99"]));
        Should.Throw<BriefRuleException>(() => _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "T", BriefSection.SolutionDirection, ParcelFlow(), []));
        Should.Throw<BriefRuleException>(() => _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "T", BriefSection.TechnicalNotes, ParcelFlow(), [one.Id]));
        Should.Throw<BriefRuleException>(() => _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "T", BriefSection.Header, ParcelFlow(), [one.Id]));
        session.Drawings.ShouldBeNull("a refused drawing leaves nothing behind");
    }

    [Fact]
    public void A_drawing_whose_line_was_changed_is_out_of_date_until_it_is_kept_and_gone_when_the_line_is()
    {
        var (session, one, two) = Feature();
        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "Late parcel", BriefSection.SolutionDirection, ParcelFlow(), [one.Id, two.Id]);
        _editor.ConfirmDrawing(session, drawing.Id);

        // The requester rewords a line. It is still theirs and still in the brief, but the drawing was made from the earlier words.
        _editor.Edit(session, one.Id, "A late parcel sends a text and an e-mail to the recipient.");
        var outOfDate = ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem();
        outOfDate.OutOfDate.ShouldBeTrue();
        outOfDate.Caption.ShouldEndWith("so the drawing may be out of date.");

        _editor.KeepDrawing(session, drawing.Id);
        ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem().OutOfDate.ShouldBeFalse();

        _editor.Reject(session, two.Id);
        ConfirmedBrief.From(session).Drawings.ShouldBeEmpty();
        Should.Throw<BriefRuleException>(() => _editor.KeepDrawing(session, drawing.Id)).Message.ShouldBe(BriefEditor.DrawingNeedsLines([two.Id]));
    }

    [Fact]
    public void A_new_suggestion_takes_the_place_of_one_that_was_waiting_in_the_same_section()
    {
        var (session, one, _) = Feature();
        var first = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "First", BriefSection.SolutionDirection, ParcelFlow(), [one.Id]);
        var kept = _editor.AddDrawingSuggestion(session, DrawingKind.Sequence, "Kept", BriefSection.SolutionDirection, ParcelSequence(), [one.Id]);
        _editor.ConfirmDrawing(session, kept.Id);

        var second = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "Second", BriefSection.SolutionDirection, ParcelFlow(), [one.Id]);

        first.Status.ShouldBe(ItemStatus.Rejected);
        kept.Status.ShouldBe(ItemStatus.Confirmed, "an accepted drawing stays");
        second.Status.ShouldBe(ItemStatus.Suggested);
        session.Drawings!.Select(d => d.Id).ShouldBe(["D1", "D2", "D3"]);
    }

    [Fact]
    public void A_removed_drawing_is_kept_for_the_log_and_never_shown_again()
    {
        var (session, one, _) = Feature();
        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "Late parcel", BriefSection.SolutionDirection, ParcelFlow(), [one.Id]);
        _editor.ConfirmDrawing(session, drawing.Id);

        _editor.RejectDrawing(session, drawing.Id);

        drawing.Status.ShouldBe(ItemStatus.Rejected);
        ConfirmedBrief.From(session).Drawings.ShouldBeEmpty();
        Should.Throw<BriefRuleException>(() => _editor.ConfirmDrawing(session, drawing.Id));
    }

    [Fact]
    public void A_stored_drawing_that_could_not_be_drawn_never_leaves_Kvasir()
    {
        var (session, one, _) = Feature();
        session.Drawings =
        [
            new Drawing { Id = "../D1", Kind = DrawingKind.Flow, Title = "A path, not an id", Section = BriefSection.SolutionDirection, Data = ParcelFlow(), SourceIds = [one.Id], Status = ItemStatus.Confirmed, SourceRevisions = new() { [one.Id] = 1 } },
            new Drawing { Id = "D2", Kind = DrawingKind.Flow, Title = "No boxes", Section = BriefSection.SolutionDirection, Data = new DrawingData(), SourceIds = [one.Id], Status = ItemStatus.Confirmed, SourceRevisions = new() { [one.Id] = 1 } },
            new Drawing { Id = "D3", Kind = DrawingKind.Flow, Title = "Under the details", Section = BriefSection.Header, Data = ParcelFlow(), SourceIds = [one.Id], Status = ItemStatus.Confirmed, SourceRevisions = new() { [one.Id] = 1 } },
            new Drawing { Id = "D4", Kind = DrawingKind.Flow, Title = "Fine", Section = BriefSection.SolutionDirection, Data = ParcelFlow(), SourceIds = [one.Id], Status = ItemStatus.Confirmed, SourceRevisions = new() { [one.Id] = 1 } },
        ];

        ConfirmedBrief.From(session).Drawings.Select(d => d.Drawing.Id).ShouldBe(["D4"]);
    }

    // ---- What a drawing may hold

    [Fact]
    public void A_flow_and_a_sequence_that_follow_the_rules_can_be_drawn()
    {
        DrawingRules.Problem(DrawingKind.Flow, "Late parcel", ParcelFlow()).ShouldBeNull();
        DrawingRules.Problem(DrawingKind.Sequence, "Late parcel", ParcelSequence()).ShouldBeNull();
    }

    [Fact]
    public void What_can_not_be_drawn_is_refused_with_a_reason()
    {
        var tooLong = new string('x', DrawingRules.MaxLabelChars + 1);
        DrawingRules.Problem(DrawingKind.Flow, " ", ParcelFlow()).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "Two\nlines", ParcelFlow()).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", null).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", ParcelSequence()).ShouldNotBeNull("a flow is not drawn from actors");
        DrawingRules.Problem(DrawingKind.Sequence, "T", ParcelFlow()).ShouldNotBeNull();
        DrawingRules.Problem((DrawingKind)9, "T", ParcelFlow()).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", Flow(("a", "b", null), ("a", "b", null))).ShouldNotBeNull("the same arrow twice");
        DrawingRules.Problem(DrawingKind.Flow, "T", Flow(("a", "b", tooLong))).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", new DrawingData
        {
            Boxes = [new() { Id = "a", Text = "A" }, new() { Id = "b", Text = "B" }],
            Arrows = [new() { From = "a", To = "nowhere" }],
        }).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", new DrawingData
        {
            Boxes = [new() { Id = "a", Text = "A" }, new() { Id = "a", Text = "B" }],
            Arrows = [new() { From = "a", To = "a" }],
        }).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", new DrawingData
        {
            Boxes = [new() { Id = "a b<", Text = "A" }, new() { Id = "b", Text = "B" }],
            Arrows = [new() { From = "a b<", To = "b" }],
        }).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", new DrawingData
        {
            Boxes = [.. Enumerable.Range(0, DrawingRules.MaxBoxes + 1).Select(i => new DrawingBox { Id = $"n{i}", Text = "x" })],
            Arrows = [new() { From = "n0", To = "n1" }],
        }).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Sequence, "T", new DrawingData
        {
            Actors = [new() { Id = "a", Name = "A" }, new() { Id = "b", Name = "B" }],
            Messages = [new() { From = "a", To = "c", Text = "Hello" }],
        }).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("D1", true)]
    [InlineData("D999999", true)]
    [InlineData("D01", false)]
    [InlineData("D1000000", false)]
    [InlineData("d1", false)]
    [InlineData("D1.svg", false)]
    [InlineData("../D1", false)]
    [InlineData("D", false)]
    [InlineData(null, false)]
    public void A_drawing_id_has_one_shape(string? id, bool ok) => DrawingRules.IsId(id).ShouldBe(ok);

    // ---- The picture

    private static Drawing Of(DrawingKind kind, DrawingData data, string title = "Late parcel") =>
        new() { Id = "D1", Kind = kind, Title = title, Section = BriefSection.SolutionDirection, Data = data, SourceIds = ["B1"] };

    [Fact]
    public void A_flow_with_a_branch_that_joins_is_drawn_as_frozen()
    {
        RenderedFilesTests.Golden("drawing-flow.svg", SvgDrawing.Render(Of(DrawingKind.Flow, ParcelFlow())));
    }

    [Fact]
    public void A_flow_with_a_loop_back_is_drawn_as_frozen()
    {
        RenderedFilesTests.Golden("drawing-flow-loop.svg", SvgDrawing.Render(Of(DrawingKind.Flow, Flow(("start", "a", null), ("a", "q1", null), ("q1", "a", "try again"), ("q1", "end", "done")))));
    }

    [Fact]
    public void A_sequence_with_a_reply_is_drawn_as_frozen()
    {
        RenderedFilesTests.Golden("drawing-sequence.svg", SvgDrawing.Render(Of(DrawingKind.Sequence, ParcelSequence())));
    }

    [Fact]
    public void The_screen_colours_are_the_apps_own_and_the_page_colours_are_fixed()
    {
        var screen = SvgDrawing.Render(Of(DrawingKind.Flow, ParcelFlow()), SvgColours.Screen);
        var page = SvgDrawing.Render(Of(DrawingKind.Flow, ParcelFlow()));

        screen.ShouldContain("var(--text)");
        screen.ShouldNotContain("#ffffff");
        page.ShouldNotContain("var(");
        page.ShouldContain("fill=\"#ffffff\"", Case.Sensitive, "a page gets a white ground");
    }

    [Fact]
    public void Whatever_a_label_holds_stays_text()
    {
        var hostile = new DrawingData
        {
            Boxes =
            [
                new() { Id = "a", Text = "<script>alert(1)</script>" },
                new() { Id = "b", Text = "\"><image href=\"https://example.com/x.png\"/> & Þórður ætlar að sækja" },
            ],
            Arrows = [new() { From = "a", To = "b", Label = "</text><a href=\"javascript:x\">go</a>" }],
        };

        var svg = SvgDrawing.Render(Of(DrawingKind.Flow, hostile, title: "</title><script>x</script>"));

        var root = XElement.Parse(svg);
        XNamespace ns = "http://www.w3.org/2000/svg";
        root.Descendants().Select(e => e.Name.LocalName).Distinct().Order().ShouldBe(["defs", "marker", "path", "polyline", "rect", "text", "title", "tspan"]);
        root.Descendants().SelectMany(e => e.Attributes()).ShouldNotContain(a => a.Name.LocalName == "href" || a.Name.LocalName.StartsWith("on", StringComparison.Ordinal));
        root.Element(ns + "title")!.Value.ShouldBe("</title><script>x</script>");
        string.Concat(root.Descendants(ns + "tspan").Select(t => t.Value)).ShouldContain("Þórður");
        svg.ShouldNotContain("<script");
        svg.ShouldNotContain("<image");
    }

    [Fact]
    public void A_long_label_is_wrapped_and_a_word_too_long_for_a_line_is_cut()
    {
        SvgDrawing.Wrap("Send a text message to the recipient of the parcel").ShouldAllBe(line => line.Length <= 24);
        SvgDrawing.Wrap(new string('x', 60)).Count.ShouldBe(3);
        SvgDrawing.Wrap("  ").ShouldBe([""]);
        string.Join(" ", SvgDrawing.Wrap("Send a text message to the recipient of the parcel")).ShouldBe("Send a text message to the recipient of the parcel");
    }

    [Fact]
    public void In_any_flow_no_two_boxes_overlap_and_every_arrow_starts_and_ends_on_its_boxes()
    {
        var random = new Random(20261210);
        for (var run = 0; run < 300; run++)
        {
            var count = random.Next(2, DrawingRules.MaxBoxes + 1);
            var boxes = Enumerable.Range(0, count).Select(i => new DrawingBox
            {
                Id = $"n{i}",
                Text = string.Join(' ', Enumerable.Range(0, random.Next(1, 9)).Select(_ => new string('w', random.Next(1, 12)))),
                Shape = (BoxShape)random.Next(0, 3),
            }).ToList();
            var arrows = new List<DrawingArrow>();
            var wanted = random.Next(1, Math.Min(DrawingRules.MaxArrows, count * 2) + 1);
            for (var tries = 0; arrows.Count < wanted && tries < 400; tries++)
            {
                var from = random.Next(count);
                var to = random.Next(count);
                if (from != to && !arrows.Exists(a => a.From == $"n{from}" && a.To == $"n{to}"))
                {
                    arrows.Add(new DrawingArrow { From = $"n{from}", To = $"n{to}", Label = random.Next(3) == 0 ? "yes" : null });
                }
            }

            var data = new DrawingData { Boxes = boxes, Arrows = arrows };
            DrawingRules.Problem(DrawingKind.Flow, "Any flow", data).ShouldBeNull();

            var layout = SvgDrawing.Layout(data);

            var rects = layout.Boxes.Values.ToList();
            for (var i = 0; i < rects.Count; i++)
            {
                rects[i].X.ShouldBeGreaterThanOrEqualTo(0);
                rects[i].Right.ShouldBeLessThanOrEqualTo(layout.Width);
                rects[i].Bottom.ShouldBeLessThanOrEqualTo(layout.Height);
                for (var k = i + 1; k < rects.Count; k++)
                {
                    rects[i].Overlaps(rects[k]).ShouldBeFalse($"run {run}: boxes {i} and {k}");
                }
            }

            layout.Arrows.Count.ShouldBe(arrows.Count);
            for (var i = 0; i < arrows.Count; i++)
            {
                layout.Boxes[arrows[i].From].HasOnEdge(layout.Arrows[i][0]).ShouldBeTrue($"run {run}: arrow {i} starts on its box");
                layout.Boxes[arrows[i].To].HasOnEdge(layout.Arrows[i][^1]).ShouldBeTrue($"run {run}: arrow {i} ends on its box");
                layout.Arrows[i].ShouldAllBe(p => p.X >= 0 && p.X <= layout.Width && p.Y >= 0 && p.Y <= layout.Height);
            }

            Should.NotThrow(() => XElement.Parse(SvgDrawing.Render(Of(DrawingKind.Flow, data))));
        }
    }

    [Fact]
    public void Any_sequence_is_well_formed()
    {
        var random = new Random(4711);
        for (var run = 0; run < 100; run++)
        {
            var actors = Enumerable.Range(0, random.Next(2, DrawingRules.MaxActors + 1)).Select(i => new DrawingActor { Id = $"a{i}", Name = $"Actor number {i} with a long name" }).ToList();
            var messages = Enumerable.Range(0, random.Next(1, DrawingRules.MaxMessages + 1)).Select(_ => new DrawingMessage
            {
                From = $"a{random.Next(actors.Count)}",
                To = $"a{random.Next(actors.Count)}",
                Text = string.Join(' ', Enumerable.Range(0, random.Next(1, 8)).Select(_ => "word")),
                Reply = random.Next(4) == 0,
            }).ToList();

            Should.NotThrow(() => XElement.Parse(SvgDrawing.Render(Of(DrawingKind.Sequence, new DrawingData { Actors = actors, Messages = messages }))));
        }
    }

    [Fact]
    public void The_same_content_reads_as_a_short_list()
    {
        SvgDrawing.AsText(Of(DrawingKind.Flow, ParcelFlow())).ShouldBe(
        [
            "Parcel is late → Is there a phone number?",
            "Is there a phone number? → Send a text message to the recipient (yes)",
            "Is there a phone number? → Send an e-mail (no)",
            "Send a text message to the recipient → Recipient knows",
            "Send an e-mail → Recipient knows",
        ]);
        SvgDrawing.AsText(Of(DrawingKind.Sequence, ParcelSequence()))[^1].ShouldBe("Recipient → Alert service: Thanks (reply)");
    }

    [Fact]
    public void A_drawing_is_stored_with_the_feature_and_a_feature_without_one_is_stored_as_before()
    {
        var (session, one, _) = Feature();
        Kvasir.Core.Storage.SessionJson.Serialize(session).ShouldNotContain("drawings");

        var drawing = _editor.AddDrawingSuggestion(session, DrawingKind.Flow, "Late parcel", BriefSection.SolutionDirection, ParcelFlow(), [one.Id]);
        _editor.ConfirmDrawing(session, drawing.Id);
        var json = Kvasir.Core.Storage.SessionJson.Serialize(session);
        var back = Kvasir.Core.Storage.SessionJson.Deserialize(json);

        json.ShouldContain("\"kind\": \"flow\"");
        json.ShouldContain("\"shape\": \"decision\"");
        json.ShouldContain($"\"schemaVersion\": {FeatureSession.CurrentSchemaVersion}", Case.Sensitive, "an earlier Kvasir keeps the drawings it does not know as they are");
        Kvasir.Core.Storage.SessionJson.Serialize(back).ShouldBe(json);
        ConfirmedBrief.From(back).Drawings.ShouldHaveSingleItem().Drawing.Title.ShouldBe("Late parcel");
    }

    [Theory]
    [InlineData(0xFFFF)]
    [InlineData(0xFFFE)]
    [InlineData(0xD83D)]
    [InlineData(0xDE00)]
    public void A_text_that_a_picture_can_not_hold_is_refused_where_the_drawing_comes_in(int code)
    {
        // A code point XML has no place for, or half of a pair on its own.
        var bad = ((char)code).ToString();
        var inBox = new DrawingData { Boxes = [new() { Id = "a", Text = "A" + bad }, new() { Id = "b", Text = "B" }], Arrows = [new() { From = "a", To = "b" }] };
        var inLabel = new DrawingData { Boxes = [new() { Id = "a", Text = "A" }, new() { Id = "b", Text = "B" }], Arrows = [new() { From = "a", To = "b", Label = bad + "x" }] };
        var inMessage = new DrawingData { Actors = [new() { Id = "a", Name = "A" }, new() { Id = "b", Name = "B" + bad }], Messages = [new() { From = "a", To = "b", Text = "Hello" }] };

        DrawingRules.Problem(DrawingKind.Flow, "T", inBox).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T", inLabel).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Sequence, "T", inMessage).ShouldNotBeNull();
        DrawingRules.Problem(DrawingKind.Flow, "T" + bad, ParcelFlow()).ShouldNotBeNull();
        Should.Throw<ArgumentException>(() => SvgDrawing.Render(Of(DrawingKind.Flow, inBox)));
    }

    [Fact]
    public void A_whole_pair_and_Icelandic_letters_are_text_like_any_other()
    {
        var data = new DrawingData
        {
            Boxes = [new() { Id = "a", Text = "Pakkinn er seinn 📦" }, new() { Id = "b", Text = "Viðtakandi fær skilaboð" }],
            Arrows = [new() { From = "a", To = "b", Label = "já" }],
        };

        DrawingRules.Problem(DrawingKind.Flow, "Þegar pakki er seinn", data).ShouldBeNull();
        var svg = SvgDrawing.Render(Of(DrawingKind.Flow, data, "Þegar pakki er seinn"));
        XElement.Parse(svg).Value.ShouldContain("Viðtakandi fær skilaboð");
        svg.ShouldContain("📦");
    }

    [Fact]
    public void The_words_of_a_message_to_oneself_stay_inside_the_picture_also_on_the_last_actor()
    {
        var data = new DrawingData
        {
            Actors = [new() { Id = "a", Name = "Carrier" }, new() { Id = "b", Name = "Alert service" }],
            Messages = [new() { From = "a", To = "b", Text = "Late" }, new() { From = "b", To = "b", Text = new string('M', 16) + " " + new string('W', 16) }],
        };

        var root = XElement.Parse(SvgDrawing.Render(Of(DrawingKind.Sequence, data)));

        XNamespace ns = "http://www.w3.org/2000/svg";
        var width = double.Parse(root.Attribute("width")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        var label = root.Descendants(ns + "text").Single(t => t.Value.Contains("MMMM", StringComparison.Ordinal));
        var x = double.Parse(label.Elements(ns + "tspan").First().Attribute("x")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        label.Attribute("text-anchor")!.Value.ShouldBe("start");
        (x + (16 * 11.5)).ShouldBeLessThanOrEqualTo(width, "sixteen of the widest letters at 13 px fit");
    }
}
