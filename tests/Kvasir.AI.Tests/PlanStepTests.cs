using Kvasir.AI.Interview;
using Kvasir.AI.Protocol;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>
/// The Plan step: a developer who received a brief is asked how they would build it. The step
/// reads its own prompt and its own conversation, writes only lines of the developer's part, each
/// resting on something the developer said, and no other step sees or writes that part.
/// </summary>
public sealed class PlanStepTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset SentAt = new(2026, 11, 7, 14, 30, 0, TimeSpan.Zero);

    private const string Goal = "Weights show per batch on the registration screen.";

    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    /// <summary>A received brief on a new stored feature, the way the board opens it.</summary>
    private async Task<FeatureSession> OpenAsync(ReceivedMode mode)
    {
        var sender = await _h.BriefedSessionAsync(withNotes: false);
        _h.Confirm(sender, BriefSection.Goals, Goal);
        var sent = SentBrief.From(ConfirmedBrief.From(sender), new SendStamp("Dana Sender", SentAt, sender.Id, sender.Revision));

        var session = await _h.Store.CreateAsync(sent.Title, null, Ct);
        _h.Editor.AddReceived(session, sent, "ab12", mode);
        session.ImportedFrom = "a brief Dana Sender sent as a Kvasir file";
        if (mode == ReceivedMode.Accepted)
        {
            session.Stage = Stage.Ready;
        }
        else
        {
            session.PickedUpBy = PickedUpRole.Reviewer;
        }

        await _h.Store.SaveAsync(session, Ct);
        await _h.Interview.StartAsync(session, Ct);
        return session;
    }

    private static string PlanReply(string section, string text, string source, string? replaces = null) =>
        $$"""
          {"say":"Noted.","question":"What is the smallest part you could show working first?",
           "suggestions":[{"section":"{{section}}","text":"{{text}}","sources":["{{source}}"]{{(replaces is null ? "" : $",\"replaces\":\"{replaces}\"")}}}]}
          """;

    [Fact]
    public async Task Opening_the_Plan_step_asks_its_fixed_question_once_and_calls_no_AI()
    {
        var session = await OpenAsync(ReceivedMode.Accepted);

        await _h.Interview.StartPlanAsync(session, Ct);
        await _h.Interview.StartPlanAsync(session, Ct);

        session.Plan.ShouldNotBeNull().Conversation.ShouldHaveSingleItem().Text.ShouldBe(InterviewEngine.PlanOpeningText);
        session.Conversation.Count.ShouldBe(1, "the interview's own conversation is left alone");
        _h.Model.Requests.ShouldBeEmpty();
        (await _h.StoredAsync(session)).Plan.ShouldNotBeNull().Conversation.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_plan_turn_reads_the_developer_prompt_and_only_the_plan_conversation()
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        _h.Model.Replies("""{"say":"The lines from the brief wait on the right.","question":"Is the problem still real?","suggestions":[]}""");
        (await _h.Interview.AnswerAsync(session, "A thing said to the interviewer only.", AnswerKind.Answer, Ct)).Succeeded.ShouldBeTrue();
        var interviewTurns = session.Conversation.Count;

        _h.Model.Replies(PlanReply("plan-approach", "Read the weights from the scale service.", "A2"));
        var outcome = await _h.Interview.PlanAnswerAsync(session, "We would read the weights from the scale service.", AnswerKind.Answer, null, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        outcome.SuggestionsAdded.ShouldBe(1);
        outcome.ReadyForGaps.ShouldBeFalse();

        var request = _h.Model.Requests[^1];
        request.SystemPrompt.ShouldContain("# The Plan step: interviewing a developer");
        request.SystemPrompt.ShouldContain("one of `plan-approach`, `plan-slices`, `plan-risks`, `plan-estimate`,");
        request.SystemPrompt.ShouldNotContain("# Interviewer: stages 1 (Idea) and 2 (Interview)");
        request.SystemPrompt.ShouldNotContain("\"readyForGaps\": false", Case.Sensitive, "the turn protocol of the interview is not read here");
        request.Alternates().ShouldBeTrue();
        var said = string.Join('\n', request.Turns.Select(t => t.Text));
        said.ShouldContain(InterviewEngine.PlanOpeningText);
        said.ShouldContain("We would read the weights from the scale service.");
        said.ShouldNotContain("A thing said to the interviewer only.", Case.Sensitive, "what was said in the interview is not replayed as the developer's words");
        said.ShouldNotContain("Is the problem still real?");
        var state = request.Turns[^1].Text;
        state.ShouldContain("Task: plan");
        state.ShouldContain("A2 · answer · We would read the weights from the scale service.");
        state.ShouldNotContain("A1 · answer ·", Case.Sensitive, "an answer given to the interviewer is not the developer's plan");
        session.Answers.Select(a => a.InPlan).ShouldBe([false, true]);

        session.Conversation.Count.ShouldBe(interviewTurns, "a plan turn adds nothing to the interview");
        session.Plan!.Conversation.Select(t => t.Role).ShouldBe([TurnRole.Kvasir, TurnRole.Requester, TurnRole.Kvasir]);
        var line = session.Items.Single(i => i.Section == BriefSection.PlanApproach);
        line.Status.ShouldBe(ItemStatus.Suggested);
        line.SourceIds.ShouldBe(["A2"]);
        ConfirmedBrief.From(session).HasPlan.ShouldBeFalse("a suggested plan line is in no output");
    }

    [Fact]
    public async Task The_plan_can_be_written_while_the_brief_is_locked_and_the_brief_stays_as_it_was()
    {
        var session = await OpenAsync(ReceivedMode.Accepted);
        var brief = BriefMarkdownRenderer.Render(session);

        _h.Model.Replies(PlanReply("plan-slices", "First slice: weights show for one scale.", "A1"));
        var outcome = await _h.Interview.PlanAnswerAsync(session, "First we show the weights of one scale.", AnswerKind.Answer, null, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        var state = _h.Model.Requests.ShouldHaveSingleItem().Turns[^1].Text;
        state.ShouldContain($"· goals · confirmed · {Goal}");
        var slice = session.Items.Single(i => i.Section == BriefSection.PlanSlices);
        _h.Editor.Confirm(session, slice.Id, slice.Revision);

        ConfirmedBrief.From(session).Lines(BriefSection.PlanSlices).ShouldHaveSingleItem().Text.ShouldBe("First slice: weights show for one scale.");
        BriefMarkdownRenderer.Render(session).ShouldBe(brief, "brief.md holds the brief, and the plan is not part of it");
        session.Stage.ShouldBe(Stage.Ready);
    }

    [Fact]
    public async Task A_line_the_Plan_step_suggested_does_not_stand_in_for_the_interviewers_first_reading()
    {
        var session = await OpenAsync(ReceivedMode.Accepted);
        _h.Model.Replies(PlanReply("plan-slices", "First slice: weights show for one scale.", "A1"));
        (await _h.Interview.PlanAnswerAsync(session, "First we show the weights of one scale.", AnswerKind.Answer, null, Ct)).Succeeded.ShouldBeTrue();
        session.Items.ShouldContain(i => i.Origin == ItemOrigin.AiSuggestion && i.Section == BriefSection.PlanSlices);

        // The receiver changes their mind and goes through the brief, the way the feature page does it.
        _h.Editor.ReopenReceived(session, PickedUpRole.Reviewer);
        session.Stage = Stage.Interview;
        session.Conversation.Clear();
        await _h.Store.SaveAsync(session, Ct);
        await _h.Interview.StartAsync(session, Ct);

        InterviewEngine.NeedsFirstTurn(session).ShouldBeTrue("the interviewer has not read the brief yet");
        _h.Editor.Reject(session, session.Items.Single(i => i.Section == BriefSection.PlanSlices).Id);
        InterviewEngine.NeedsFirstTurn(session).ShouldBeTrue();
    }

    [Fact]
    public async Task A_reply_that_writes_to_the_brief_in_the_Plan_step_is_refused_whole_and_nothing_is_added()
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        var items = session.Items.Count;

        // The same wrong reply for the first try and for the one repair the engine asks for.
        var wrong = PlanReply("goals", "A goal the developer made up.", "A1");
        _h.Model.Replies(wrong, wrong, wrong);
        var outcome = await _h.Interview.PlanAnswerAsync(session, "It should also export to a spreadsheet.", AnswerKind.Answer, null, Ct);

        outcome.Succeeded.ShouldBeFalse();
        session.Items.Count.ShouldBe(items);
        session.Items.ShouldNotContain(i => i.Text == "A goal the developer made up.");
    }

    [Fact]
    public async Task A_feature_that_was_not_received_has_no_Plan_step()
    {
        var session = await _h.BriefedSessionAsync(withNotes: false);
        var answers = session.Answers.Count;

        var answered = await _h.Interview.PlanAnswerAsync(session, "We would read the scale service.", AnswerKind.Answer, null, Ct);
        var next = await _h.Interview.PlanNextTurnAsync(session, null, Ct);
        var asked = await _h.Interview.PlanAskAboutAsync(session, BriefSection.PlanRisks, Ct);

        foreach (var outcome in new[] { answered, next, asked })
        {
            outcome.Succeeded.ShouldBeFalse();
            outcome.Error.ShouldBe(BriefEditor.NoPlanHere);
        }

        await Should.ThrowAsync<BriefRuleException>(() => _h.Interview.StartPlanAsync(session, Ct));
        session.Plan.ShouldBeNull();
        session.Answers.Count.ShouldBe(answers, "a refused answer is not recorded");
        _h.Model.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Asked_from_Export_about_an_empty_part_the_Plan_step_is_told_which_part_and_records_no_answer()
    {
        var session = await OpenAsync(ReceivedMode.Accepted);

        _h.Model.Replies("""{"say":"About the risks.","question":"What could make this harder than it looks?","suggestions":[]}""");
        var outcome = await _h.Interview.PlanAskAboutAsync(session, BriefSection.PlanRisks, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        session.Answers.ShouldBeEmpty();
        _h.Model.Requests.ShouldHaveSingleItem().Turns[^1].Text.ShouldContain("plan-risks");
        session.Plan!.Conversation[^1].Text.ShouldContain("What could make this harder than it looks?");
        await Should.ThrowAsync<BriefRuleException>(() => _h.Interview.PlanAskAboutAsync(session, BriefSection.Goals, Ct));
    }

    [Fact]
    public async Task No_other_step_is_shown_the_plan()
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        _h.Editor.AddByRequester(session, BriefSection.PlanApproach, null, "Read the weights from the scale service.");
        await _h.Store.SaveAsync(session, Ct);

        _h.Model.Replies("""{"say":"The lines from the brief wait on the right.","question":"Is the problem still real?","suggestions":[]}""");
        (await _h.Interview.NextTurnAsync(session, Ct)).Succeeded.ShouldBeTrue();

        var request = _h.Model.Requests.ShouldHaveSingleItem();
        request.Everything().ShouldNotContain("Read the weights from the scale service.");
        request.Everything().ShouldNotContain("plan-approach");
        request.Turns[^1].Text.ShouldContain(Goal);
    }

    [Fact]
    public async Task What_was_said_in_the_Plan_step_is_not_shown_to_the_interviewer_and_cannot_support_a_line_of_the_brief()
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        _h.Model.Replies(PlanReply("plan-approach", "Read the weights from the scale service.", "A1"));
        (await _h.Interview.PlanAnswerAsync(session, "We would read the weights from the scale service.", AnswerKind.Answer, null, Ct)).Succeeded.ShouldBeTrue();
        var context = await _h.ContextAsync(session);

        // The interviewer is handed a reply that turns the developer's words into a goal.
        var leak = """{"question":"Q?","suggestions":[{"section":"goals","text":"Weights are read from the scale service.","sources":["A1"]}]}""";
        ReplyParser.Parse(leak, session, context, ReplyRules.Interview).IsValid.ShouldBeFalse();
        ReplyParser.Parse(leak, session, context, ReplyRules.FoldGap).IsValid.ShouldBeFalse();

        _h.Model.Replies("""{"say":"The lines wait on the right.","question":"Is the problem still real?","suggestions":[]}""");
        (await _h.Interview.AnswerAsync(session, "Yes, it is checked by me.", AnswerKind.Answer, Ct)).Succeeded.ShouldBeTrue();

        var request = _h.Model.Requests[^1];
        request.Everything().ShouldNotContain("We would read the weights from the scale service.");
        request.Everything().ShouldNotContain("Read the weights from the scale service.");
        request.Turns[^1].Text.ShouldContain("A2 · answer · Yes, it is checked by me.");

        // And the other way: what was said to the interviewer is no source for the plan.
        ReplyParser.Parse(PlanReply("plan-risks", "A risk.", "A2"), session, context, ReplyRules.PlanTurn).IsValid.ShouldBeFalse();
        ReplyParser.Parse(PlanReply("plan-risks", "A risk.", "A1"), session, context, ReplyRules.PlanTurn).IsValid.ShouldBeTrue();
    }

    [Fact]
    public async Task A_plan_that_came_with_the_brief_is_shown_to_the_Plan_step_only()
    {
        // A developer accepted a brief, planned, and sent it on. The next person goes through it again.
        var middle = await OpenAsync(ReceivedMode.Accepted);
        _h.Editor.AddByRequester(middle, BriefSection.PlanApproach, null, "Read the weights from the scale service.");
        var sent = SentBrief.From(ConfirmedBrief.From(middle), new SendStamp("Robin Developer", SentAt, middle.Id, middle.Revision));
        var session = await _h.Store.CreateAsync(sent.Title, null, Ct);
        _h.Editor.AddReceived(session, sent, "cd34", ReceivedMode.Reviewed);
        session.ImportedFrom = "a brief Robin Developer sent as a Kvasir file";
        session.PickedUpBy = PickedUpRole.Reviewer;
        await _h.Store.SaveAsync(session, Ct);
        await _h.Interview.StartAsync(session, Ct);
        var plan = session.Materials.Single(m => m.IsPlan);
        var context = await _h.ContextAsync(session);

        _h.Model.Replies("""{"say":"The lines from the brief wait on the right.","question":"Is the problem still real?","suggestions":[]}""");
        (await _h.Interview.NextTurnAsync(session, Ct)).Succeeded.ShouldBeTrue();

        var interview = _h.Model.Requests[^1];
        interview.Everything().ShouldNotContain("Read the weights from the scale service.");
        interview.Everything().ShouldNotContain(plan.Title);
        interview.Turns[^1].Text.ShouldContain(Goal);
        var leak = $$"""{"question":"Q?","suggestions":[{"section":"solution","text":"Read the weights from the scale service.","sources":["{{plan.Id}}"]}]}""";
        ReplyParser.Parse(leak, session, context, ReplyRules.Interview).IsValid.ShouldBeFalse();

        _h.Model.Replies("""{"say":"The plan that came with the brief waits on the right.","question":"Does that approach still hold?","suggestions":[]}""");
        (await _h.Interview.PlanAnswerAsync(session, "I have read their plan.", AnswerKind.Answer, null, Ct)).Succeeded.ShouldBeTrue();

        var planning = _h.Model.Requests[^1].Turns[^1].Text;
        planning.ShouldContain(plan.Title);
        planning.ShouldContain("· plan-approach · suggested · Read the weights from the scale service.");
    }

    // ---- What a reply may hold, per step ----

    [Theory]
    [InlineData("plan-approach")]
    [InlineData("plan-slices")]
    [InlineData("plan-risks")]
    [InlineData("plan-estimate")]
    [InlineData("plan-questions")]
    public async Task The_Plan_step_takes_plan_sections_and_no_other_step_does(string section)
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        _h.Suggest(session, BriefSection.PlanRisks, "A line that gives the developer an answer id.", "Something the developer said.");
        var context = await _h.ContextAsync(session);
        var reply = PlanReply(section, "A line.", "A1");

        ReplyParser.Parse(reply, session, context, ReplyRules.PlanTurn).IsValid.ShouldBeTrue();

        foreach (var rules in new[] { ReplyRules.Interview, ReplyRules.FoldGap, ReplyRules.FoldChallenge })
        {
            var result = ReplyParser.Parse(reply.Replace("\"say\"", "\"outcome\":\"open-question\",\"say\"", StringComparison.Ordinal), session, context, rules);
            result.IsValid.ShouldBeFalse($"{section} is not a section of the brief");
            result.Suggestions.ShouldBeEmpty();
        }
    }

    [Theory]
    [InlineData("goals")]
    [InlineData("summary")]
    [InlineData("open-questions")]
    [InlineData("technical-notes")]
    [InlineData("header")]
    public async Task The_Plan_step_takes_no_section_of_the_brief(string section)
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        _h.Suggest(session, BriefSection.PlanRisks, "A line that gives the developer an answer id.", "Something the developer said.");

        var result = ReplyParser.Parse(PlanReply(section, "A line.", "A1"), session, await _h.ContextAsync(session), ReplyRules.PlanTurn);

        result.IsValid.ShouldBeFalse();
        result.Suggestions.ShouldBeEmpty();
        result.Errors.ShouldContain(e => e.Contains("read-only in this step", StringComparison.Ordinal) || e.Contains("section", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_line_of_the_plan_must_rest_on_something_the_developer_said()
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        var material = session.Materials[0].Id;
        var context = await _h.ContextAsync(session);

        var fromTheBriefAlone = ReplyParser.Parse(PlanReply("plan-approach", "Build it as the brief says.", material), session, context, ReplyRules.PlanTurn);
        var fromNothing = ReplyParser.Parse(
            """{"question":"Q?","suggestions":[{"section":"plan-estimate","text":"Three weeks.","sources":[]}]}""", session, context, ReplyRules.PlanTurn);

        fromTheBriefAlone.IsValid.ShouldBeFalse();
        fromTheBriefAlone.Errors.ShouldContain(e => e.Contains("must cite an answer of the developer", StringComparison.Ordinal));
        fromNothing.IsValid.ShouldBeFalse();
        fromNothing.Suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_reply_cannot_replace_a_line_of_the_other_part()
    {
        var session = await OpenAsync(ReceivedMode.Reviewed);
        var goal = session.Items.Single(i => i.Section == BriefSection.Goals);
        var approach = _h.Suggest(session, BriefSection.PlanApproach, "Read the weights from the scale service.", "Something the developer said.");
        var material = session.Materials[0].Id;
        var context = await _h.ContextAsync(session);

        var planOverBrief = ReplyParser.Parse(PlanReply("plan-approach", "A line.", "A1", goal.Id), session, context, ReplyRules.PlanTurn);
        var briefOverPlan = ReplyParser.Parse(PlanReply("goals", "A line.", material, approach.Id), session, context, ReplyRules.Interview);
        var planOverPlan = ReplyParser.Parse(PlanReply("plan-approach", "Read the weights every minute.", "A1", approach.Id), session, context, ReplyRules.PlanTurn);

        planOverBrief.IsValid.ShouldBeFalse();
        planOverBrief.Errors.ShouldContain(e => e.Contains("is not in this part and can't be replaced from here", StringComparison.Ordinal));
        briefOverPlan.IsValid.ShouldBeFalse();
        briefOverPlan.Errors.ShouldContain(e => e.Contains("is not in this part and can't be replaced from here", StringComparison.Ordinal));
        planOverPlan.IsValid.ShouldBeTrue();
    }
}
