using System.Text.Json.Nodes;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// What a team reads: the In numbers section, the Challenge Log as the requester filed it, and the
/// brief as formatted text to paste.
/// </summary>
public sealed class ReadableOutputTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    // ---- In numbers

    [Fact]
    public void In_numbers_comes_after_the_problem_and_only_confirmed_figures_count()
    {
        var session = TestData.NewSession();
        _editor.Confirmed(session, BriefSection.Figures, "Calls about moving a delivery day: about 900 a week");
        _editor.Suggested(session, BriefSection.Figures, "A figure nobody accepted: 12");

        var brief = ConfirmedBrief.From(session);

        Sections.BodySections.ToList().IndexOf(BriefSection.Figures).ShouldBe(Sections.BodySections.ToList().IndexOf(BriefSection.ProblemAndContext) + 1);
        Sections.Key(BriefSection.Figures).ShouldBe("figures");
        brief.Lines(BriefSection.Figures).Select(l => l.Text).ShouldBe(["Calls about moving a delivery day: about 900 a week"]);
        var page = PlanningPage.Build(brief).ToMarkdown();
        page.ShouldContain("## In numbers");
        page.ShouldNotContain("A figure nobody accepted");
        BriefMarkdownRenderer.RenderForReaders(brief).ShouldContain("Calls about moving a delivery day: about 900 a week");
    }

    [Fact]
    public void An_empty_in_numbers_is_left_out_and_never_reported_as_missing()
    {
        var brief = ConfirmedBrief.From(_editor.Dor2Session());

        BriefMarkdownRenderer.Render(brief).ShouldNotContain("In numbers");
        (PlanningPage.NotCovered(brief) ?? "").ShouldNotContain("In numbers");
        ExportNeeds.WholeBrief(brief).ShouldNotContain(n => n.Section == BriefSection.Figures);
    }

    [Fact]
    public void A_feature_with_figures_is_written_with_a_schema_an_earlier_Kvasir_refuses_and_one_without_is_not()
    {
        var session = TestData.NewSession();
        SessionJson.Serialize(session).ShouldContain($"\"schemaVersion\": {FeatureSession.CurrentSchemaVersion}");

        _editor.Confirmed(session, BriefSection.Figures, "Parcels sent back: about 120 a week");
        var json = SessionJson.Serialize(session);

        json.ShouldContain($"\"schemaVersion\": {FeatureSession.FiguresSchemaVersion}");
        json.ShouldContain("\"section\": \"figures\"");
        FeatureSession.FiguresSchemaVersion.ShouldBeGreaterThan(FeatureSession.PageUpdateSchemaVersion);
        var back = SessionJson.Deserialize(json);
        back.Confirmed(BriefSection.Figures).Single().Text.ShouldBe("Parcels sent back: about 120 a week");
        SessionJson.Serialize(back).ShouldBe(json);
    }

    [Fact]
    public void A_section_stored_as_a_number_keeps_its_meaning()
    {
        // An earlier Kvasir may have stored a section as its number; Figures is added last, so no number moved.
        var json = JsonNode.Parse(SessionJson.Serialize(_editor.Dor2Session()))!;
        var item = json["items"]!.AsArray().First(i => (string?)i!["section"] == "problem-and-context")!;
        item["section"] = (int)BriefSection.ProblemAndContext;

        var back = SessionJson.Deserialize(json.ToJsonString());

        back.Confirmed(BriefSection.ProblemAndContext).ShouldHaveSingleItem();
        ((int)BriefSection.ProblemAndContext).ShouldBe(3);
        ((int)BriefSection.Figures).ShouldBeGreaterThan((int)BriefSection.PlanQuestions);
    }

    [Fact]
    public void A_format_3_file_still_opens_and_may_not_hold_figures()
    {
        var path = Path.Combine(Path.GetDirectoryName(Golden())!, "Golden", "kvasir-file-v3.md");
        var read = KvasirFile.TryRead(File.ReadAllText(path));
        read.Ok.ShouldBeTrue(read.Error);
        read.Brief!.Format.ShouldBe(3);

        var session = new RenderedFilesTests().FullSession();
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(session)));
        json.ShouldContain("\"section\":\"figures\"");
        var older = KvasirFile.TryRead(KvasirFileTests.Block(json.Replace("\"format\":4", "\"format\":3", StringComparison.Ordinal), 3));
        older.Ok.ShouldBeFalse("a format 3 file has no In numbers section");
        KvasirFile.TryRead(KvasirFileTests.Block(json)).Ok.ShouldBeTrue();
    }

    private static string Golden([System.Runtime.CompilerServices.CallerFilePath] string source = "") => source;

    // ---- The Challenge Log

    [Fact]
    public void A_question_asked_now_reaches_the_log_only_as_the_topic_the_requester_filed()
    {
        var session = TestData.NewSession();
        session.AddChallenge(Critics.Finance, "Customers already pay €9 for this, so why build it?", "Nobody pays for it today.", ChallengeOutcome.AcceptedConsequence, topicNeeded: true, topic: "Who pays for moving a delivery day");
        session.AddChallenge(Critics.Operator, "Your depots close at noon, so who sorts?", "We don't know.", ChallengeOutcome.OpenQuestion, topicNeeded: true);

        var brief = ConfirmedBrief.From(session);

        brief.ChallengeLog.ShouldHaveSingleItem().Question.ShouldBe("Who pays for moving a delivery day");
        foreach (var output in new[] { BriefMarkdownRenderer.Render(brief), PlanningPage.Build(brief).ToMarkdown(), Confluence() })
        {
            output.ShouldNotContain("€9");
            output.ShouldNotContain("close at noon");
        }

        string Confluence() => ConfluencePageRenderer.Render(brief, "a1");
    }

    [Fact]
    public void A_question_filed_before_topics_keeps_printing_as_it_was_asked()
    {
        var session = TestData.NewSession();
        session.AddChallenge(Critics.Finance, "What is it worth?", "About €3,600 a week.", ChallengeOutcome.AcceptedConsequence);

        ConfirmedBrief.From(session).ChallengeLog.ShouldHaveSingleItem().Question.ShouldBe("What is it worth?");
    }

    [Fact]
    public void A_question_that_needs_a_topic_is_written_with_a_schema_an_earlier_Kvasir_refuses()
    {
        var session = TestData.NewSession();
        session.AddChallenge(Critics.Finance, "What is it worth?", "A lot.", ChallengeOutcome.AcceptedConsequence, topicNeeded: true, topic: "What it is worth");

        var json = SessionJson.Serialize(session);

        json.ShouldContain($"\"schemaVersion\": {FeatureSession.FiguresSchemaVersion}");
        var back = SessionJson.Deserialize(json).Challenge.Questions.Single();
        (back.TopicNeeded, back.Topic).ShouldBe((true, "What it is worth"));
        SessionJson.Serialize(SessionJson.Deserialize(json)).ShouldBe(json);
    }

    // ---- Copy with formatting

    [Fact]
    public void Formatted_text_escapes_every_value_and_keeps_every_part()
    {
        var document = new MarkdownDocument()
            .Heading(1, "<script>alert(1)</script>")
            .Paragraph("A & B", italic: true)
            .Paragraph("Line one\nline two")
            .Bullets(["<b>bold</b>"])
            .Quote("Not confirmed <yet>.")
            .Fields(new MarkdownField("Author", "Dana \"D\" Sender"))
            .Table(["Critic", "Asked about"], [["Finance", "Who <pays>?"]])
            .Table(["", ""], [["Status", null]], boldFirstColumn: true);

        var html = document.ToHtml();

        html.ShouldNotContain("<script>");
        html.ShouldNotContain("<b>");
        html.ShouldContain("<h1>&lt;script&gt;alert(1)&lt;/script&gt;</h1>");
        html.ShouldContain("<p><em>A &amp; B</em></p>");
        html.ShouldContain("<p>Line one<br>line two</p>");
        html.ShouldContain("<li>&lt;b&gt;bold&lt;/b&gt;</li>");
        html.ShouldContain("<blockquote><p>Not confirmed &lt;yet&gt;.</p></blockquote>");
        html.ShouldContain("<tr><th>Author</th><td>Dana &quot;D&quot; Sender</td></tr>");
        html.ShouldContain("<tr><th>Critic</th><th>Asked about</th></tr><tr><td>Finance</td><td>Who &lt;pays&gt;?</td></tr>");
        html.ShouldContain("<tr><th>Status</th><td></td></tr>");
    }

    [Fact]
    public void A_whole_planning_page_as_formatted_text_holds_every_line_of_it()
    {
        var brief = ConfirmedBrief.From(new RenderedFilesTests().FullSession());
        var document = PlanningPage.Build(brief);

        var html = document.ToHtml();

        foreach (var block in document.Blocks)
        {
            var texts = block switch
            {
                MarkdownHeading h => [h.Text],
                MarkdownParagraph p => [p.Text],
                MarkdownBullets b => b.Items,
                MarkdownQuote q => q.Lines,
                MarkdownTable t => [.. t.Rows.SelectMany(r => r).OfType<string>()],
                _ => [],
            };
            foreach (var text in texts.Where(t => t.Length > 0))
            {
                html.ShouldContain(System.Net.WebUtility.HtmlEncode(text).ReplaceLineEndings("<br>"));
            }
        }
    }
}
