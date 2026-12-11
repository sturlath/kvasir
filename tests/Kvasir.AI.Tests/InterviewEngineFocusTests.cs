using Kvasir.AI.Interview;
using Kvasir.AI.Models;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>
/// "Ask me about it" from the Export step: an interview turn about one part of the brief. It must
/// behave like any other turn: nothing is recorded for the requester, and nothing it suggests
/// reaches an output until the requester accepts it.
/// </summary>
public sealed class InterviewEngineFocusTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private InterviewEngine Engine => _h.Interview;

    private ScriptedModel Model => _h.Model;

    /// <summary>A feature at DOR 1 that the requester has taken to the Export step.</summary>
    private async Task<FeatureSession> SessionAtExportAsync()
    {
        var session = await _h.BriefedSessionAsync();
        session.Stage = Stage.Ready;
        await _h.Store.SaveAsync(session, Ct);
        return session;
    }

    private static string StateOf(ModelRequest request) => request.Turns[^1].Text;

    [Fact]
    public async Task Asking_about_a_part_runs_a_turn_with_the_focus_and_records_no_answer()
    {
        var session = await SessionAtExportAsync();
        var answers = session.Answers.Count;
        var turns = session.Conversation.Count;
        Model.Replies("""{"question":"What should be true when this is done?","suggestions":[]}""");

        var outcome = await Engine.AskAboutAsync(session, BriefSection.AcceptanceCriteria, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        outcome.AnswerId.ShouldBeNull();
        session.Answers.Count.ShouldBe(answers, "the requester said nothing new");
        session.Conversation.Count.ShouldBe(turns + 1);
        session.Conversation[^1].Role.ShouldBe(TurnRole.Kvasir);
        session.Conversation[^1].Text.ShouldBe("What should be true when this is done?");
        session.Conversation[^1].Question.ShouldBe("What should be true when this is done?", "the screen sets the question apart");
        session.Stage.ShouldBe(Stage.Ready, "asking about a part does not move the feature back a step");

        var request = Model.Requests.Single();
        StateOf(request).ShouldContain("Focus: acceptance · ask");
        request.Alternates().ShouldBeTrue("the last message was Kvasir's, so STATE goes in a user turn of its own");

        var saved = await _h.StoredAsync(session);
        saved.Conversation.Count.ShouldBe(turns + 1);
        saved.Answers.Count.ShouldBe(answers);
        saved.Stage.ShouldBe(Stage.Ready);
    }

    [Fact]
    public async Task The_details_are_asked_about_as_the_header_part()
    {
        var session = await SessionAtExportAsync();
        Model.Replies("""{"question":"Who is the product manager, and which release is it for?","suggestions":[]}""");

        var outcome = await Engine.AskAboutAsync(session, BriefSection.Header, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        StateOf(Model.Requests.Single()).ShouldContain("Focus: header · ask");
    }

    [Fact]
    public async Task A_turn_without_a_focus_has_no_focus_line()
    {
        var session = await SessionAtExportAsync();
        Model.Replies("""{"question":"Anything else?","suggestions":[]}""");

        await Engine.NextTurnAsync(session, Ct);

        StateOf(Model.Requests.Single()).ShouldNotContain("Focus:");
    }

    [Fact]
    public async Task Technical_notes_cannot_be_asked_about()
    {
        var session = await SessionAtExportAsync();
        var turns = session.Conversation.Count;

        var refused = await Should.ThrowAsync<BriefRuleException>(() => Engine.AskAboutAsync(session, BriefSection.TechnicalNotes, Ct));

        refused.Message.ShouldContain("Technical notes");
        Model.Requests.ShouldBeEmpty();
        session.Conversation.Count.ShouldBe(turns);
    }

    [Fact]
    public async Task A_line_suggested_on_a_focus_turn_stays_out_of_every_output_until_it_is_accepted()
    {
        var session = await SessionAtExportAsync();
        var hypothesis = session.Items.Single(i => i.Section == BriefSection.Hypothesis);
        const string Summary = "Piece weights are shown per batch, so operators stop re-keying them.";
        Model.Replies(
            "{\"say\":\"I wrote a summary from your confirmed lines. It is waiting on the right.\",\"question\":\"Is anything in it wrong?\"," +
            "\"suggestions\":[{\"section\":\"summary\",\"text\":\"" + Summary + "\",\"sources\":[\"" + hypothesis.SourceIds[0] + "\"],\"confirmed\":true}]}");

        var outcome = await Engine.AskAboutAsync(session, BriefSection.Summary, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        var suggested = session.Items.Single(i => i.Section == BriefSection.Summary);
        suggested.Status.ShouldBe(ItemStatus.Suggested, "a model reply can never confirm a line");

        var brief = ConfirmedBrief.From(session);
        EngineHarness.ConfirmedTexts(session).ShouldNotContain(Summary);
        BriefMarkdownRenderer.Render(brief).ShouldNotContain(Summary);
        AhaTextRenderer.Render(brief).DescriptionText.ShouldNotContain(Summary);
        ConfluencePageRenderer.Render(brief, "a1").ShouldNotContain(Summary);
        AhaExportNeeds.For(brief).Single(n => n.Section == BriefSection.Summary).Met.ShouldBeFalse();

        _h.Editor.Confirm(session, suggested.Id, suggested.Revision);

        var accepted = ConfirmedBrief.From(session);
        AhaTextRenderer.Render(accepted).DescriptionText.ShouldContain(Summary);
        AhaExportNeeds.For(accepted).Single(n => n.Section == BriefSection.Summary).Met.ShouldBeTrue();
    }

    [Fact]
    public async Task The_answer_to_a_focus_question_is_sent_with_the_focus_answered()
    {
        var session = await SessionAtExportAsync();
        Model.Replies("""{"question":"What should be true when this is done?","suggestions":[]}""");
        await Engine.AskAboutAsync(session, BriefSection.AcceptanceCriteria, Ct);
        var answersBefore = session.Answers.Count;
        var answerId = session.NextAnswerId();
        Model.Replies(
            "{\"say\":\"Thanks. A criterion is waiting on the right.\",\"question\":\"Is there a second thing to check?\"," +
            "\"suggestions\":[{\"section\":\"acceptance\",\"text\":\"It is done when weights show per batch.\",\"sources\":[\"" + answerId + "\"]}]}");

        var outcome = await Engine.AnswerAsync(
            session, "The weights show per batch.", AnswerKind.Answer, new TurnFocus(BriefSection.AcceptanceCriteria, Answered: true), Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        outcome.AnswerId.ShouldBe(answerId);
        session.Answers.Count.ShouldBe(answersBefore + 1);
        session.Stage.ShouldBe(Stage.Ready);
        var request = Model.Requests[^1];
        StateOf(request).ShouldContain("Focus: acceptance · answered");
        request.Alternates().ShouldBeTrue();
        var criterion = session.Items.Single(i => i.Section == BriefSection.AcceptanceCriteria);
        criterion.Status.ShouldBe(ItemStatus.Suggested);
        criterion.SourceIds.ShouldBe([answerId]);
    }

    [Fact]
    public async Task A_failed_focus_turn_can_be_run_again_with_the_same_focus()
    {
        var session = await SessionAtExportAsync();
        var turns = session.Conversation.Count;
        Model.Responder = _ => throw ScriptedModel.Failure();

        var failed = await Engine.AskAboutAsync(session, BriefSection.Goals, Ct);

        failed.Succeeded.ShouldBeFalse();
        session.Conversation.Count.ShouldBe(turns, "a failed turn adds nothing");

        Model.Responder = null;
        Model.Replies("""{"question":"What should this achieve?","suggestions":[]}""");
        var again = await Engine.NextTurnAsync(session, new TurnFocus(BriefSection.Goals, Answered: false), Ct);

        again.Succeeded.ShouldBeTrue(again.Error);
        StateOf(Model.Requests[^1]).ShouldContain("Focus: goals · ask");
        session.Conversation.Count.ShouldBe(turns + 1);
    }

    [Fact]
    public void The_turn_protocol_explains_the_focus_line_the_engine_writes()
    {
        var protocol = _h.Content.Read("prompts/app/turn-protocol.md");

        protocol.ShouldContain("Focus: <part> · ask");
        protocol.ShouldContain("Focus: <part> · answered");
        protocol.ShouldContain("Focus wins over the readiness gate");
    }

    [Fact]
    public async Task STATE_names_the_language_of_an_Icelandic_brief_and_stays_in_English_itself()
    {
        var session = await SessionAtExportAsync();
        session.Language = "is";
        Model.Replies("""{"question":"Hvað á að vera satt þegar þessu er lokið?","suggestions":[]}""");

        (await Engine.AskAboutAsync(session, BriefSection.Summary, Ct)).Succeeded.ShouldBeTrue();

        var state = StateOf(Model.Requests.Single());
        state.ShouldContain("Brief language: Icelandic");
        var english = Kvasir.Core.Brief.ReadinessEvaluator.Evaluate(session, Kvasir.Core.Text.Texts.For(Kvasir.Core.Text.Language.English)).MissingForNextLevel;
        var icelandic = Kvasir.Core.Brief.ReadinessEvaluator.Evaluate(session).MissingForNextLevel;
        english.ShouldNotBeEmpty();
        icelandic.ShouldNotBe(english, "the feature's own readiness is in Icelandic");
        state.ShouldContain("missing for next level: " + string.Join("; ", english), Case.Sensitive, "STATE is for the model and is in English");
    }

    [Fact]
    public async Task STATE_says_nothing_about_a_language_for_an_English_brief()
    {
        var session = await SessionAtExportAsync();
        Model.Replies("""{"question":"What should be true when this is done?","suggestions":[]}""");

        (await Engine.AskAboutAsync(session, BriefSection.Summary, Ct)).Succeeded.ShouldBeTrue();

        StateOf(Model.Requests.Single()).ShouldNotContain("Brief language");
    }
}
