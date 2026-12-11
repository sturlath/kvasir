using FakeItEasy;
using Kvasir.AI.Gaps;
using Kvasir.AI.Models;
using Kvasir.Core.Model;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// "Ask me about it" from the Export step. The part asked about is remembered until the requester's
/// next answer, through a failed step and its retry, and no longer.
/// </summary>
public sealed class FeatureWorkspaceFocusTests : IDisposable
{
    private const string Question = """{"question":"What do you expect to happen?","suggestions":[]}""";

    private readonly KvasirHarness _h = new();
    private readonly FeatureWorkspace _workspace;
    private readonly List<ModelRequest> _requests = [];
    private readonly Queue<Func<ModelReply>> _replies = new();

    public FeatureWorkspaceFocusTests()
    {
        _workspace = _h.NewWorkspace();
        A.CallTo(() => _h.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest request, CancellationToken _) =>
            {
                _requests.Add(request);
                return Task.FromResult(_replies.Dequeue()());
            });
    }

    public void Dispose() => _h.Dispose();

    private void ModelSays(string text = Question) => _replies.Enqueue(() => new ModelReply(text));

    private void ModelFails() => _replies.Enqueue(() => throw new KvasirModelException(ModelFailure.Timeout, "The AI took too long."));

    /// <summary>The STATE block of the last request: where the engine writes the focus.</summary>
    private string LastState() => _requests[^1].Turns[^1].Text;

    private async Task<FeatureSession> OpenAtExportAsync(Action<FeatureSession>? setup = null)
    {
        var feature = await _h.NewFeatureAsync(setup: s =>
        {
            s.Stage = Stage.Ready;
            setup?.Invoke(s);
        });
        (await _workspace.LoadAsync(feature.Slug)).ShouldBeTrue();
        return _workspace.Session.ShouldNotBeNull();
    }

    [Fact]
    public async Task Asking_about_a_part_runs_one_turn_and_records_no_answer()
    {
        var session = await OpenAtExportAsync();
        var turns = session.Conversation.Count;
        ModelSays();

        await _workspace.AskAboutAsync(BriefSection.Hypothesis);

        _workspace.Error.ShouldBeNull();
        _workspace.Busy.ShouldBeFalse();
        _requests.Count.ShouldBe(1);
        LastState().ShouldContain("Focus: hypothesis · ask");
        var open = _workspace.Session.ShouldNotBeNull();
        open.Answers.ShouldBeEmpty();
        open.Conversation.Count.ShouldBe(turns + 1);
        open.Conversation[^1].Role.ShouldBe(TurnRole.Kvasir);
        open.Stage.ShouldBe(Stage.Ready);

        var stored = await _h.StoredAsync(session.Slug);
        stored.Answers.ShouldBeEmpty();
        stored.Stage.ShouldBe(Stage.Ready);
    }

    [Fact]
    public async Task The_next_answer_carries_the_focus_once_and_then_it_is_gone()
    {
        await OpenAtExportAsync();
        ModelSays();
        await _workspace.AskAboutAsync(BriefSection.Hypothesis);

        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.AnswerAsync("We expect less re-keying.", AnswerKind.Answer);

        LastState().ShouldContain("Focus: hypothesis · answered");
        _workspace.Session.ShouldNotBeNull().Answers.Count.ShouldBe(1);

        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.AnswerAsync("The operators on the floor.", AnswerKind.Answer);

        LastState().ShouldNotContain("Focus:");
        _workspace.Session.ShouldNotBeNull().Answers.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_failed_ask_can_be_tried_again_and_the_answer_after_it_still_carries_the_focus()
    {
        var session = await OpenAtExportAsync();
        var turns = session.Conversation.Count;
        ModelFails();

        await _workspace.AskAboutAsync(BriefSection.Goals);

        _workspace.Error.ShouldBe("The AI took too long.");
        _workspace.CanRetry.ShouldBeTrue();
        _workspace.Session.ShouldNotBeNull().Conversation.Count.ShouldBe(turns, "a failed turn adds nothing");

        ModelSays();
        await _workspace.RetryAsync();

        _workspace.Error.ShouldBeNull();
        _workspace.CanRetry.ShouldBeFalse();
        LastState().ShouldContain("Focus: goals · ask");
        _workspace.Session.ShouldNotBeNull().Answers.ShouldBeEmpty();

        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.AnswerAsync("Operators stop re-keying weights.", AnswerKind.Answer);

        LastState().ShouldContain("Focus: goals · answered");
    }

    [Fact]
    public async Task An_answer_typed_after_a_failed_ask_is_not_treated_as_an_answer_about_that_part()
    {
        // The question never reached the screen, so whatever the requester types next answers something else.
        await OpenAtExportAsync();
        ModelFails();
        await _workspace.AskAboutAsync(BriefSection.Goals);

        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.AnswerAsync("Something else entirely.", AnswerKind.Answer);

        LastState().ShouldNotContain("Focus:");
    }

    [Fact]
    public async Task A_failed_answer_turn_keeps_the_focus_when_it_is_tried_again()
    {
        await OpenAtExportAsync();
        ModelSays();
        await _workspace.AskAboutAsync(BriefSection.AcceptanceCriteria);

        ModelFails();
        await _workspace.AnswerAsync("The weights show per batch.", AnswerKind.Answer);

        _workspace.CanRetry.ShouldBeTrue();
        LastState().ShouldContain("Focus: acceptance · answered");

        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.RetryAsync();

        _workspace.Error.ShouldBeNull();
        LastState().ShouldContain("Focus: acceptance · answered");
        _workspace.Session.ShouldNotBeNull().Answers.Count.ShouldBe(1, "trying again must not record the answer twice");
    }

    [Fact]
    public async Task Asking_about_another_part_replaces_the_focus_and_still_records_no_answer()
    {
        await OpenAtExportAsync();
        ModelSays();
        await _workspace.AskAboutAsync(BriefSection.Hypothesis);
        ModelSays();
        await _workspace.AskAboutAsync(BriefSection.Header);

        LastState().ShouldContain("Focus: header · ask");
        _workspace.Session.ShouldNotBeNull().Answers.ShouldBeEmpty();

        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.AnswerAsync("The quality manager asked for it.", AnswerKind.Answer);

        LastState().ShouldContain("Focus: header · answered");
        LastState().ShouldNotContain("Focus: hypothesis");
    }

    [Fact]
    public async Task Opening_another_feature_drops_the_focus()
    {
        await OpenAtExportAsync();
        var other = await _h.NewFeatureAsync("Another feature");
        ModelSays();
        await _workspace.AskAboutAsync(BriefSection.Hypothesis);

        (await _workspace.LoadAsync(other.Slug)).ShouldBeTrue();
        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.AnswerAsync("A first answer on the other feature.", AnswerKind.Answer);

        LastState().ShouldNotContain("Focus:");
    }

    [Fact]
    public async Task An_answer_to_a_gap_finding_drops_the_focus()
    {
        await OpenAtExportAsync(s => s.Gaps.Findings.Add(new GapFinding
        {
            Id = "G1",
            Lens = Lenses.Newcomer,
            Severity = FindingSeverity.Important,
            Problem = "It is not clear who uses this.",
            Question = "Who uses it?",
            Status = FindingStatus.Open,
            Run = 1,
        }));
        ModelSays();
        await _workspace.AskAboutAsync(BriefSection.Hypothesis);

        ModelSays("""{"say":"Noted.","suggestions":[]}""");
        await _workspace.AnswerFindingAsync("G1", "The operators on the floor.", AnswerKind.Answer);
        _workspace.Error.ShouldBeNull();

        ModelSays(KvasirHarness.QuestionOnlyReply);
        await _workspace.AnswerAsync("Back in the interview.", AnswerKind.Answer);

        LastState().ShouldNotContain("Focus:");
    }

    [Fact]
    public async Task Technical_notes_cannot_be_asked_about()
    {
        var session = await OpenAtExportAsync();
        var turns = session.Conversation.Count;

        await _workspace.AskAboutAsync(BriefSection.TechnicalNotes);

        _workspace.Error.ShouldNotBeNull().ShouldContain("Technical notes");
        _workspace.CanRetry.ShouldBeFalse();
        _requests.ShouldBeEmpty();
        _workspace.Session.ShouldNotBeNull().Conversation.Count.ShouldBe(turns);
    }

    [Fact]
    public async Task Asking_about_a_part_sends_nothing_to_a_connected_tool()
    {
        _h.ConnectAha().ConnectConfluence();
        await OpenAtExportAsync();
        ModelSays();

        await _workspace.AskAboutAsync(BriefSection.Summary);

        A.CallTo(_h.Confluence).MustNotHaveHappened();
        A.CallTo(_h.Aha).MustNotHaveHappened();
    }
}
