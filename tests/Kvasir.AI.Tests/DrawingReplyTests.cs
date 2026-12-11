using Kvasir.AI.Interview;
using Kvasir.AI.Protocol;
using Kvasir.Core.Brief;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>
/// A drawing the model offers is a picture of lines that are already accepted. It is checked like
/// a suggestion, it waits to be accepted, and nothing in it is trusted before that.
/// </summary>
public sealed class DrawingReplyTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Drawing(string section, string sources, string kind = "flow", string? boxes = null) =>
        $$"""
          {"kind":"{{kind}}","title":"From paper to the screen","section":"{{section}}","sources":[{{sources}}],
           "boxes":{{boxes ?? """[{"id":"n1","text":"Weigh the piece","shape":"end"},{"id":"n2","text":"Is it on paper?","shape":"decision"},{"id":"n3","text":"Key it in"}]"""}},
           "arrows":[{"from":"n1","to":"n2"},{"from":"n2","to":"n3","label":"yes"}]}
          """;

    private static string Reply(params string[] drawings) =>
        $$"""{"say":"A drawing is waiting on the right.","question":"Who keys the weights in today?","suggestions":[],"drawings":[{{string.Join(",", drawings)}}]}""";

    private async Task<(FeatureSession Session, BriefItem Line)> FeatureAsync()
    {
        var session = await _h.BriefedSessionAsync(withNotes: false);
        var line = session.Items.Single(i => i.Section == BriefSection.ProblemAndContext);
        return (session, line);
    }

    [Fact]
    public async Task A_drawing_of_accepted_lines_waits_as_a_suggestion_and_is_in_no_output()
    {
        var (session, line) = await FeatureAsync();
        _h.Model.Replies(Reply(Drawing("problem", $"\"{line.Id}\"")));

        var outcome = await _h.Interview.AnswerAsync(session, "They write the weights on paper first.", AnswerKind.Answer, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        var drawing = session.Drawings.ShouldNotBeNull().ShouldHaveSingleItem();
        drawing.Status.ShouldBe(ItemStatus.Suggested);
        drawing.Section.ShouldBe(BriefSection.ProblemAndContext);
        drawing.SourceIds.ShouldBe([line.Id]);
        drawing.Data.Boxes!.Select(b => b.Shape).ShouldBe([BoxShape.End, BoxShape.Decision, BoxShape.Step]);
        ConfirmedBrief.From(session).Drawings.ShouldBeEmpty();
        (await _h.StoredBriefAsync(session)).ShouldNotContain("From paper to the screen");
        (await _h.StoredAsync(session)).Drawings.ShouldNotBeNull().ShouldHaveSingleItem().Title.ShouldBe("From paper to the screen");
    }

    [Fact]
    public async Task The_next_turn_is_told_which_drawings_there_are()
    {
        var (session, line) = await FeatureAsync();
        _h.Model.Replies(Reply(Drawing("problem", $"\"{line.Id}\"")), """{"question":"And then?","suggestions":[]}""");
        await _h.Interview.AnswerAsync(session, "They write the weights on paper first.", AnswerKind.Answer, Ct);

        await _h.Interview.AnswerAsync(session, "Then they key them in.", AnswerKind.Answer, Ct);

        _h.Model.Requests[0].Everything().ShouldNotContain("Drawings (id");
        _h.Model.Requests[1].Turns[^1].Text.ShouldContain($"D1 · problem · suggested · From paper to the screen · {line.Id}");
    }

    [Fact]
    public async Task A_drawing_that_breaks_a_rule_is_sent_back_once_and_nothing_of_it_is_kept()
    {
        var (session, _) = await FeatureAsync();
        var answer = session.Answers[0].Id;
        _h.Model.Replies(Reply(Drawing("problem", $"\"{answer}\"")), """{"question":"Who keys the weights in today?","suggestions":[]}""");

        var outcome = await _h.Interview.AnswerAsync(session, "They write the weights on paper first.", AnswerKind.Answer, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        _h.Model.Requests.Count.ShouldBe(2);
        _h.Model.Requests[1].Everything().ShouldContain("a drawing cites accepted lines of this part by their line ids only");
        session.Drawings.ShouldBeNull();
    }

    [Theory]
    [InlineData("\"A1\"", "problem", "flow", null, "line ids only")]
    [InlineData("\"B99\"", "problem", "flow", null, "line ids only")]
    [InlineData("", "problem", "flow", null, "'sources' must name")]
    [InlineData("\"LINE\"", "header", "flow", null, "not a section a drawing can be shown under")]
    [InlineData("\"LINE\"", "technical-notes", "flow", null, "not a section a drawing can be shown under")]
    [InlineData("\"LINE\"", "plan-approach", "flow", null, "not a section a drawing can be shown under")]
    [InlineData("\"LINE\"", "problem", "mindmap", null, "'kind' must be flow or sequence")]
    [InlineData("\"LINE\"", "problem", "sequence", null, "Drawing:")]
    [InlineData("\"LINE\"", "problem", "flow", """[{"id":"n1","text":"A","shape":"<script>"},{"id":"n2","text":"B"},{"id":"n3","text":"C"}]""", "Drawing:")]
    [InlineData("\"LINE\"", "problem", "flow", """[{"id":"n1","text":"A"},null,{"id":"n3","text":"C"}]""", "Drawing:")]
    [InlineData("\"LINE\"", "problem", "flow", """[{"id":"n1","text":"A"},{"id":"n1","text":"B"},{"id":"n3","text":"C"}]""", "Drawing:")]
    public async Task What_a_drawing_may_not_hold_is_an_error(string sources, string section, string kind, string? boxes, string expected)
    {
        var (session, line) = await FeatureAsync();

        var result = ReplyParser.Parse(Reply(Drawing(section, sources.Replace("LINE", line.Id, StringComparison.Ordinal), kind, boxes)), session, FeatureContext.None);

        result.IsValid.ShouldBeFalse();
        result.Drawing.ShouldBeNull();
        result.Errors.ShouldContain(e => e.Contains(expected, StringComparison.Ordinal), string.Join("; ", result.Errors));
    }

    [Fact]
    public async Task A_drawing_never_shows_a_line_that_is_only_suggested_and_a_reply_holds_one_at_most()
    {
        var (session, line) = await FeatureAsync();
        var waiting = _h.Suggest(session, BriefSection.ProblemAndContext, "The forms are lost about once a week.");

        ReplyParser.Parse(Reply(Drawing("problem", $"\"{line.Id}\",\"{waiting.Id}\"")), session, FeatureContext.None).Errors
            .ShouldContain(e => e.Contains(waiting.Id, StringComparison.Ordinal) && !e.Contains(line.Id + ",", StringComparison.Ordinal));
        ReplyParser.Parse(Reply(Drawing("problem", $"\"{line.Id}\""), Drawing("problem", $"\"{line.Id}\"")), session, FeatureContext.None).Errors
            .ShouldContain("'drawings' holds at most one drawing.");
        ReplyParser.Parse(Reply("null"), session, FeatureContext.None).IsValid.ShouldBeFalse();
        ReplyParser.Parse(Reply(Drawing("problem", $"\"{line.Id}\"")), session, FeatureContext.None).Drawing.ShouldNotBeNull();
        ReplyParser.Parse("""{"question":"Why?","drawings":[]}""", session, FeatureContext.None).IsValid.ShouldBeTrue();
    }

    [Fact]
    public async Task A_sequence_is_read_with_its_actors_and_messages()
    {
        var (session, line) = await FeatureAsync();
        var reply = $$"""
            {"question":"Why?","drawings":[{"kind":"Sequence","title":"Who tells whom","section":"problem","sources":["{{line.Id}}"],
             "actors":[{"id":"a1","name":"Operator"},{"id":"a2","name":"Registration screen"}],
             "messages":[{"from":"a1","to":"a2","text":"Types the weight"},{"from":"a2","to":"a1","text":"Shows the batch","reply":true}]}]}
            """;

        var drawing = ReplyParser.Parse(reply, session, FeatureContext.None).Drawing.ShouldNotBeNull();

        drawing.Kind.ShouldBe(DrawingKind.Sequence);
        drawing.Data.Actors!.Select(a => a.Name).ShouldBe(["Operator", "Registration screen"]);
        drawing.Data.Messages![1].Reply.ShouldBeTrue();
    }

    [Fact]
    public async Task Asking_for_a_drawing_runs_one_turn_with_the_focus_and_records_no_answer()
    {
        var (session, line) = await FeatureAsync();
        var answers = session.Answers.Count;
        _h.Model.Replies(Reply(Drawing("problem", $"\"{line.Id}\"")));

        var outcome = await _h.Interview.DrawAsync(session, BriefSection.ProblemAndContext, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        session.Answers.Count.ShouldBe(answers);
        _h.Model.Requests.Single().Turns[^1].Text.ShouldContain("Focus: problem · draw");
        session.Drawings.ShouldNotBeNull().ShouldHaveSingleItem().Status.ShouldBe(ItemStatus.Suggested);
        await Should.ThrowAsync<BriefRuleException>(() => _h.Interview.DrawAsync(session, BriefSection.TechnicalNotes, Ct));
        await Should.ThrowAsync<BriefRuleException>(() => _h.Interview.DrawAsync(session, BriefSection.Header, Ct));
        (await _h.Interview.DrawAsync(session, BriefSection.PlanApproach, Ct)).Succeeded.ShouldBeFalse("only a received feature has a Plan step");
    }

    [Fact]
    public async Task In_the_Plan_step_a_drawing_shows_plan_lines_only_and_the_brief_gets_none()
    {
        var sender = await _h.BriefedSessionAsync(withNotes: false);
        var sent = SentBrief.From(ConfirmedBrief.From(sender), new SendStamp("Dana Sender", new DateTimeOffset(2026, 11, 7, 14, 30, 0, TimeSpan.Zero), sender.Id, sender.Revision));
        var session = await _h.Store.CreateAsync(sent.Title, null, Ct);
        _h.Editor.AddReceived(session, sent, "ab12", ReceivedMode.Accepted);
        session.Stage = Stage.Ready;
        await _h.Store.SaveAsync(session, Ct);
        await _h.Interview.StartPlanAsync(session, Ct);
        var plan = _h.Editor.AddByRequester(session, BriefSection.PlanSlices, null, "First the screen, then the import from the scale.");
        var brief = session.Items.First(i => i.Section == BriefSection.ProblemAndContext);

        ReplyParser.Parse(Reply(Drawing("plan-slices", $"\"{brief.Id}\"")), session, FeatureContext.None, ReplyRules.PlanTurn).IsValid.ShouldBeFalse("a plan drawing shows no line of the brief");
        ReplyParser.Parse(Reply(Drawing("problem", $"\"{brief.Id}\"")), session, FeatureContext.None, ReplyRules.PlanTurn).IsValid.ShouldBeFalse("the Plan step draws nothing under the brief");
        ReplyParser.Parse(Reply(Drawing("plan-slices", $"\"{plan.Id}\"")), session, FeatureContext.None).IsValid.ShouldBeFalse("the interview draws nothing under the plan");

        _h.Model.Replies(Reply(Drawing("plan-slices", $"\"{plan.Id}\"")));
        var outcome = await _h.Interview.DrawAsync(session, BriefSection.PlanSlices, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        var drawing = session.Drawings.ShouldNotBeNull().ShouldHaveSingleItem();
        drawing.Section.ShouldBe(BriefSection.PlanSlices);
        _h.Model.Requests.Single().Turns[^1].Text.ShouldContain("Focus: plan-slices · draw");
        _h.Editor.ConfirmDrawing(session, drawing.Id);
        ConfirmedBrief.From(session).HasBriefDrawings.ShouldBeFalse();
        ConfirmedBrief.From(session).Drawings.ShouldHaveSingleItem().Caption.ShouldContain("Accepted by the developer.");
    }
}
