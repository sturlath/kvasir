using Kvasir.AI.Interview;
using Kvasir.AI.Protocol;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>
/// A feature opened from a Kvasir file. Accepted as it is, no step asks the AI anything and none
/// may change the brief. Gone through again, the interviewer reads the received lines as
/// suggestions, whether the receiver chose that at once or after accepting first.
/// </summary>
public sealed class ReceivedBriefTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset SentAt = new(2026, 11, 7, 14, 30, 0, TimeSpan.Zero);

    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    /// <summary>A brief as a sender's Kvasir would write it, from the made-up piece-weights feature.</summary>
    private async Task<SentBrief> SentAsync()
    {
        var sender = await _h.BriefedSessionAsync(withNotes: false);
        _h.Confirm(sender, BriefSection.Goals, "Weights show per batch on the registration screen.");
        return SentBrief.From(ConfirmedBrief.From(sender), new SendStamp("Dana Sender", SentAt, sender.Id, sender.Revision));
    }

    /// <summary>Opens the brief on a new stored feature, the way the board does.</summary>
    private async Task<FeatureSession> OpenAsync(ReceivedMode mode, PickedUpRole? role = null)
    {
        var sent = await SentAsync();
        var session = await _h.Store.CreateAsync(sent.Title, null, Ct);
        _h.Editor.AddReceived(session, sent, "ab12", mode);
        session.ImportedFrom = "a brief Dana Sender sent as a Kvasir file";
        session.PickedUpBy = role;
        if (mode == ReceivedMode.Accepted)
        {
            session.Stage = Stage.Ready;
        }

        await _h.Store.SaveAsync(session, Ct);
        await _h.Interview.StartAsync(session, Ct);
        return session;
    }

    [Fact]
    public async Task A_brief_accepted_as_it_is_gets_no_first_turn_and_no_step_asks_the_AI_anything()
    {
        var session = await OpenAsync(ReceivedMode.Accepted);
        var items = session.Items.Count;

        InterviewEngine.NeedsFirstTurn(session).ShouldBeFalse();
        session.Conversation.ShouldHaveSingleItem().Text.ShouldBe(InterviewEngine.AcceptedOpening("Dana Sender"));

        var answered = await _h.Interview.AnswerAsync(session, "Change the goal, please.", AnswerKind.Answer, Ct);
        var next = await _h.Interview.NextTurnAsync(session, Ct);
        var asked = await _h.Interview.AskAboutAsync(session, BriefSection.Summary, Ct);
        var gaps = await _h.Gaps.RunAsync(session, null, null, Ct);
        var challenge = await _h.Challenge.StartRoundAsync(session, [.. Critics.All], Intensity.Tough, null, Ct);

        foreach (var outcome in new[] { answered, next, asked })
        {
            outcome.Succeeded.ShouldBeFalse();
            outcome.Error.ShouldBe(BriefEditor.AcceptedAsReceived);
        }

        gaps.Succeeded.ShouldBeFalse();
        gaps.Error.ShouldBe(BriefEditor.AcceptedAsReceived);
        challenge.Succeeded.ShouldBeFalse();
        challenge.Error.ShouldBe(BriefEditor.AcceptedAsReceived);

        _h.Model.Requests.ShouldBeEmpty("nothing is sent to the AI for a brief that was taken as it is");
        session.Answers.ShouldBeEmpty("a refused answer is not recorded");
        session.Conversation.Count.ShouldBe(1);
        session.Items.Count.ShouldBe(items);
        session.Gaps.Runs.ShouldBe(0);
        session.Challenge.Rounds.ShouldBe(0);
    }

    [Fact]
    public async Task A_reply_cannot_replace_a_line_that_was_accepted_as_received()
    {
        var session = await OpenAsync(ReceivedMode.Accepted);
        var goal = session.Confirmed(BriefSection.Goals).Single();
        var reply = $$"""{"question":"Q?","suggestions":[{"section":"goals","text":"Weights show per shift.","sources":["{{session.Materials[0].Id}}"],"replaces":"{{goal.Id}}"}]}""";

        var result = ReplyParser.Parse(reply, session, await _h.ContextAsync(session));

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldHaveSingleItem().ShouldContain("was accepted as received and can't be replaced");
        result.Suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Gone_through_again_the_first_turn_shows_the_received_lines_as_suggestions_and_adds_none_of_them_twice()
    {
        var session = await OpenAsync(ReceivedMode.Reviewed, PickedUpRole.Reviewer);
        var goal = session.Items.Single(i => i.Section == BriefSection.Goals);
        var material = session.Materials.ShouldHaveSingleItem();

        InterviewEngine.NeedsFirstTurn(session).ShouldBeTrue();
        session.Conversation.ShouldHaveSingleItem().Text.ShouldBe(InterviewEngine.ImportOpening("a brief Dana Sender sent as a Kvasir file", PickedUpRole.Reviewer));

        // The model suggests a line that is already waiting, and one new line.
        _h.Model.Replies($$"""
            {"say":"The lines from the brief wait on the right.","question":"When did an operator last re-key weights from paper?",
             "suggestions":[
               {"section":"goals","text":"{{goal.Text}}","sources":["{{material.Id}}"]},
               {"section":"risks","text":"The paper forms may still be needed for audits.","sources":["{{material.Id}}"]}]}
            """);
        var outcome = await _h.Interview.NextTurnAsync(session, Ct);

        outcome.Succeeded.ShouldBeTrue(outcome.Error);
        outcome.SuggestionsAdded.ShouldBe(1);
        session.Items.Count(i => i.Section == BriefSection.Goals).ShouldBe(1, "a line that is already waiting is not added again");

        var state = _h.Model.Requests.ShouldHaveSingleItem().Turns[^1].Text;
        state.ShouldContain("Picked up: an existing feature · checked by a reviewer, not the person who asked for it");
        state.ShouldContain($"{goal.Id} · goals · suggested · {goal.Text} · {material.Id}");
        state.ShouldContain($"{material.Id} · imported · Brief received from Dana Sender · Kvasir file exported 2026-11-07");
        state.ShouldNotContain("· confirmed ·", Case.Sensitive, "nothing the sender confirmed counts as confirmed here");
        _h.Model.Requests[0].SystemPrompt.ShouldContain("The feature may have come as a brief someone else sent.");

        ConfirmedBrief.From(session).Lines(BriefSection.Goals).ShouldBeEmpty();
    }

    [Fact]
    public async Task After_the_switch_the_first_request_is_the_one_a_brief_gone_through_from_the_start_gets()
    {
        const string Reply = """{"say":"The lines from the brief wait on the right.","question":"Is the problem still real?","suggestions":[]}""";

        var direct = await OpenAsync(ReceivedMode.Reviewed, PickedUpRole.Reviewer);
        _h.Model.Replies(Reply);
        (await _h.Interview.NextTurnAsync(direct, Ct)).Succeeded.ShouldBeTrue();

        // Accepted first, then the receiver changes their mind, the way the feature page does it.
        var switched = await OpenAsync(ReceivedMode.Accepted);
        _h.Editor.ReopenReceived(switched, PickedUpRole.Reviewer);
        switched.Stage = Stage.Interview;
        switched.Conversation.Clear();
        await _h.Store.SaveAsync(switched, Ct);
        await _h.Interview.StartAsync(switched, Ct);

        InterviewEngine.NeedsFirstTurn(switched).ShouldBeTrue();
        _h.Model.Replies(Reply);
        (await _h.Interview.NextTurnAsync(switched, Ct)).Succeeded.ShouldBeTrue();

        var requests = _h.Model.Requests;
        requests.Count.ShouldBe(2);
        requests[1].SystemPrompt.ShouldBe(requests[0].SystemPrompt);
        requests[1].Turns.Count.ShouldBe(requests[0].Turns.Count);
        // The two features differ in their slug's number and in nothing the model is shown.
        requests[1].Turns.Select(t => t.Text.Replace("Stage: Interview", "Stage: Idea", StringComparison.Ordinal))
            .ShouldBe(requests[0].Turns.Select(t => t.Text.Replace("Stage: Interview", "Stage: Idea", StringComparison.Ordinal)));
        requests[1].Turns[^1].Text.ShouldNotContain("· confirmed ·");
    }
}
