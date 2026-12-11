using FakeItEasy;
using Kvasir.AI.Interview;
using Kvasir.AI.Models;
using Kvasir.Core.Model;
using Kvasir.Core.Storage;
using Kvasir.Integrations;
using Kvasir.TestSupport;
using Kvasir.Web.Modules;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Kvasir.Web.Tests;

public sealed class FeatureWorkspaceTests : IDisposable
{
    private const string Answer = "Operators type the weights in from paper.";

    private readonly KvasirHarness _h = new();
    private readonly FeatureWorkspace _workspace;

    public FeatureWorkspaceTests() => _workspace = _h.NewWorkspace();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<FeatureSession> OpenAsync(string title = "Piece data in registration", Action<FeatureSession>? setup = null)
    {
        var feature = await _h.NewFeatureAsync(title, setup);
        (await _workspace.LoadAsync(feature.Slug)).ShouldBeTrue();
        return _workspace.Session.ShouldNotBeNull();
    }

    private void ModelMustHaveBeenCalled(int times) =>
        A.CallTo(() => _h.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._)).MustHaveHappened(times, Times.Exactly);

    // ---- Opening and leaving

    [Fact]
    public async Task Opening_a_new_feature_adds_the_fixed_opening_without_an_AI_call()
    {
        var session = await OpenAsync();

        session.Conversation.Single().Text.ShouldBe(InterviewEngine.OpeningText);
        _workspace.Busy.ShouldBeFalse();
        _workspace.Error.ShouldBeNull();
        ModelMustHaveBeenCalled(0);
    }

    [Fact]
    public async Task Opening_a_feature_that_does_not_exist_reports_false_and_shows_nothing()
    {
        (await _workspace.LoadAsync("no-such-feature")).ShouldBeFalse();

        _workspace.Session.ShouldBeNull();
        _workspace.Error.ShouldBeNull();
    }

    [Fact]
    public async Task Opening_another_feature_cancels_the_model_call_that_is_still_running()
    {
        await OpenAsync("First feature");
        var second = await _h.NewFeatureAsync("Second feature");
        var call = _h.BlockModel(honoursCancellation: true);

        var turn = _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await call.Started.Task.WaitAsync(KvasirHarness.Patience, Ct);
        _workspace.Busy.ShouldBeTrue();
        call.Token.IsCancellationRequested.ShouldBeFalse();

        var loaded = await _workspace.LoadAsync(second.Slug).WaitAsync(KvasirHarness.Patience, Ct);
        await turn.WaitAsync(KvasirHarness.Patience, Ct);

        loaded.ShouldBeTrue();
        call.Token.IsCancellationRequested.ShouldBeTrue("opening another feature must stop the call for the one that was open");
        _workspace.Session.ShouldNotBeNull().Slug.ShouldBe(second.Slug);
        _workspace.Busy.ShouldBeFalse();
        _workspace.Error.ShouldBeNull();
        _workspace.CanRetry.ShouldBeFalse();
    }

    [Fact]
    public async Task When_two_features_are_opened_right_after_each_other_the_last_one_asked_for_is_the_one_that_opens()
    {
        // Work is running on a first feature, with a model that is slow to notice it was cancelled:
        // that is when an older navigation used to pick up the newer navigation's token.
        await OpenAsync("First feature");
        var a = await _h.NewFeatureAsync("Feature A");
        var b = await _h.NewFeatureAsync("Feature B");
        var call = _h.BlockModel(honoursCancellation: false);
        var turn = _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await call.Started.Task.WaitAsync(KvasirHarness.Patience, Ct);

        var toA = _workspace.LoadAsync(a.Slug);
        var toB = _workspace.LoadAsync(b.Slug);
        call.Reply.TrySetResult(new ModelReply("""{"question":"Too late?"}"""));
        await Task.WhenAll(toA, toB, turn).WaitAsync(KvasirHarness.Patience, Ct);

        (await toA).ShouldBeFalse("the older navigation was overtaken");
        (await toB).ShouldBeTrue();
        _workspace.Session.ShouldNotBeNull().Slug.ShouldBe(b.Slug);
    }

    [Fact]
    public async Task A_reply_that_comes_back_after_another_feature_was_opened_is_not_applied_to_that_feature()
    {
        var first = await OpenAsync("First feature");
        var second = await _h.NewFeatureAsync("Second feature");
        var call = _h.BlockModel(honoursCancellation: false);

        var turn = _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await call.Started.Task.WaitAsync(KvasirHarness.Patience, Ct);

        var load = _workspace.LoadAsync(second.Slug);
        await call.Cancelled.Task.WaitAsync(KvasirHarness.Patience, Ct);
        call.Reply.SetResult(new ModelReply(KvasirHarness.SuggestionReply("A late line from the first feature.")));
        await turn.WaitAsync(KvasirHarness.Patience, Ct);
        (await load.WaitAsync(KvasirHarness.Patience, Ct)).ShouldBeTrue();

        var open = _workspace.Session.ShouldNotBeNull();
        open.Slug.ShouldBe(second.Slug);
        open.Items.ShouldBeEmpty();
        open.Answers.ShouldBeEmpty();
        open.Conversation.Single().Text.ShouldBe(InterviewEngine.OpeningText);
        _workspace.Busy.ShouldBeFalse();
        _workspace.Error.ShouldBeNull();

        var storedSecond = await _h.StoredAsync(second.Slug);
        storedSecond.Items.ShouldBeEmpty();
        storedSecond.Answers.ShouldBeEmpty();

        // What the requester typed was saved before the AI call and stays saved.
        (await _h.StoredAsync(first.Slug)).Answers.Single().Text.ShouldBe(Answer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Leaving_the_feature_cancels_the_running_call_and_nothing_escapes(bool modelHonoursCancellation)
    {
        var feature = await OpenAsync();
        var call = _h.BlockModel(modelHonoursCancellation);
        var turn = _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await call.Started.Task.WaitAsync(KvasirHarness.Patience, Ct);

        _workspace.Leave();
        call.Reply.TrySetResult(new ModelReply(KvasirHarness.SuggestionReply("A late line.")));
        await turn.WaitAsync(KvasirHarness.Patience, Ct);

        call.Token.IsCancellationRequested.ShouldBeTrue();
        _workspace.Busy.ShouldBeFalse();
        _workspace.Session.ShouldBeNull();
        _workspace.Error.ShouldBeNull();
        (await _h.StoredAsync(feature.Slug)).Answers.Single().Text.ShouldBe(Answer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closing_the_tab_cancels_the_running_call_and_nothing_escapes(bool modelHonoursCancellation)
    {
        var feature = await OpenAsync();
        var call = _h.BlockModel(modelHonoursCancellation);
        var turn = _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await call.Started.Task.WaitAsync(KvasirHarness.Patience, Ct);

        _workspace.Dispose();
        call.Reply.TrySetResult(new ModelReply(KvasirHarness.SuggestionReply("A late line.")));
        await turn.WaitAsync(KvasirHarness.Patience, Ct);

        call.Token.IsCancellationRequested.ShouldBeTrue();
        _workspace.Busy.ShouldBeFalse();
        (await _h.StoredAsync(feature.Slug)).Answers.Single().Text.ShouldBe(Answer);
    }

    [Fact]
    public async Task After_the_tab_closed_nothing_runs_and_nothing_throws()
    {
        var feature = await OpenAsync();
        _workspace.Dispose();
        _workspace.Dispose();

        await _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await _workspace.SetStageAsync(Stage.Gaps);
        _workspace.Leave();
        (await _workspace.LoadAsync(feature.Slug)).ShouldBeFalse();

        ModelMustHaveBeenCalled(0);
        var stored = await _h.StoredAsync(feature.Slug);
        stored.Answers.ShouldBeEmpty();
        stored.Stage.ShouldBe(Stage.Idea);
    }

    // ---- Turns

    [Fact]
    public async Task An_answer_is_recorded_and_its_suggestions_arrive_unconfirmed()
    {
        var feature = await OpenAsync();
        _h.ModelReplies(KvasirHarness.SuggestionReply("Operators re-key piece weights from paper."));

        await _workspace.AnswerAsync(Answer, AnswerKind.Answer);

        _workspace.Error.ShouldBeNull();
        _workspace.Busy.ShouldBeFalse();
        var item = _workspace.Session.ShouldNotBeNull().Items.Single();
        item.Status.ShouldBe(ItemStatus.Suggested);
        var stored = await _h.StoredAsync(feature.Slug);
        stored.Items.Single().Status.ShouldBe(ItemStatus.Suggested);
        _h.BriefOnDisk(feature.Slug).ShouldNotContain("Operators re-key piece weights from paper.");
    }

    [Fact]
    public async Task A_failed_turn_shows_the_error_and_can_be_tried_again_without_a_second_answer()
    {
        var feature = await OpenAsync();
        A.CallTo(() => _h.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ThrowsAsync(new KvasirModelException(ModelFailure.NotSignedIn, "Claude Code isn't signed in.")).Once()
            .Then.Returns(new ModelReply(KvasirHarness.QuestionOnlyReply));

        await _workspace.AnswerAsync(Answer, AnswerKind.Answer);

        _workspace.Error.ShouldBe("Claude Code isn't signed in.");
        _workspace.CanRetry.ShouldBeTrue();
        _workspace.Busy.ShouldBeFalse();
        var session = _workspace.Session.ShouldNotBeNull();
        session.Answers.Single().Text.ShouldBe(Answer);
        session.Conversation[^1].Role.ShouldBe(TurnRole.Requester);

        await _workspace.RetryAsync();

        _workspace.Error.ShouldBeNull();
        _workspace.CanRetry.ShouldBeFalse();
        session = _workspace.Session.ShouldNotBeNull();
        session.Answers.Single().Text.ShouldBe(Answer);
        session.Conversation.Count(t => t.Role == TurnRole.Requester).ShouldBe(1);
        session.Conversation[^1].Text.ShouldBe("Who uses it?");
        ModelMustHaveBeenCalled(2);

        var stored = await _h.StoredAsync(feature.Slug);
        stored.Answers.Single().Text.ShouldBe(Answer);
        stored.Conversation[^1].Text.ShouldBe("Who uses it?");
    }

    [Fact]
    public async Task A_retry_that_fails_again_can_be_retried_again()
    {
        await OpenAsync();
        A.CallTo(() => _h.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ThrowsAsync(new KvasirModelException(ModelFailure.Timeout, "The AI took too long."));

        await _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await _workspace.RetryAsync();

        _workspace.Error.ShouldBe("The AI took too long.");
        _workspace.CanRetry.ShouldBeTrue();
        _workspace.Session.ShouldNotBeNull().Answers.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Try_again_does_nothing_when_no_step_failed()
    {
        await OpenAsync();

        await _workspace.RetryAsync();

        _workspace.CanRetry.ShouldBeFalse();
        ModelMustHaveBeenCalled(0);
    }

    [Fact]
    public async Task The_first_turn_runs_once_for_a_feature_that_was_imported()
    {
        var session = await OpenAsync("Imported feature", s =>
        {
            s.ImportedFrom = "APP-123 from another tool";
            s.Materials.Add(new Material { Id = "M1", Kind = MaterialKinds.Imported, Title = "Description", Origin = "APP-123", Text = "Imported text." });
        });
        _h.ModelReplies(KvasirHarness.QuestionOnlyReply, KvasirHarness.QuestionOnlyReply);
        session.Conversation.Single().Text.ShouldBe(InterviewEngine.ImportOpening("APP-123 from another tool"));

        await _workspace.FirstTurnIfNeededAsync();
        await _workspace.FirstTurnIfNeededAsync();

        ModelMustHaveBeenCalled(1);
        session = _workspace.Session.ShouldNotBeNull();
        session.Conversation.Count.ShouldBe(2);
        session.Conversation[^1].Text.ShouldBe("Who uses it?");
        session.Answers.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_first_turn_does_not_run_for_a_feature_started_from_scratch()
    {
        await OpenAsync();

        await _workspace.FirstTurnIfNeededAsync();

        ModelMustHaveBeenCalled(0);
        _workspace.Session.ShouldNotBeNull().Conversation.Count.ShouldBe(1);
    }

    // ---- Saving

    [Fact]
    public async Task Accepting_a_line_confirms_it_and_saves_it()
    {
        BriefItem? suggestion = null;
        var session = await OpenAsync(setup: s => suggestion = _h.Suggest(s, BriefSection.Goals, "Operators see the weight on screen."));
        var id = suggestion.ShouldNotBeNull().Id;
        _h.BriefOnDisk(session.Slug).ShouldNotContain("Operators see the weight on screen.");

        await _workspace.ConfirmAsync(id, 1);

        _workspace.Error.ShouldBeNull();
        _workspace.Session.ShouldNotBeNull().FindItem(id).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Confirmed);
        (await _h.StoredAsync(session.Slug)).FindItem(id).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Confirmed);
        _h.BriefOnDisk(session.Slug).ShouldContain("Operators see the weight on screen.");
    }

    [Fact]
    public async Task A_save_that_lost_to_another_window_reloads_and_overwrites_nothing()
    {
        BriefItem? suggestion = null;
        var session = await OpenAsync(setup: s => suggestion = _h.Suggest(s, BriefSection.Goals, "Operators see the weight on screen."));
        var id = suggestion.ShouldNotBeNull().Id;

        using var otherWindow = new FolderFeatureStore(_h.FeaturesFolder, _h.Clock);
        var theirs = (await otherWindow.LoadAsync(session.Slug, Ct)).ShouldNotBeNull();
        _h.Confirm(theirs, BriefSection.NonGoals, "No change to the scales.");
        await otherWindow.SaveAsync(theirs, Ct);

        await _workspace.ConfirmAsync(id, 1);

        _workspace.Error.ShouldBe("This feature was changed in another window, so it was reloaded. Please repeat your last step.");
        _workspace.Busy.ShouldBeFalse();
        var reloaded = _workspace.Session.ShouldNotBeNull();
        reloaded.ShouldNotBeSameAs(session);
        reloaded.Revision.ShouldBe(theirs.Revision);
        reloaded.Items.ShouldContain(i => i.Text == "No change to the scales." && i.Status == ItemStatus.Confirmed);
        reloaded.FindItem(id).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Suggested, "the accept that lost the race was not applied");

        var stored = await _h.StoredAsync(session.Slug);
        stored.Revision.ShouldBe(theirs.Revision);
        stored.Items.ShouldContain(i => i.Text == "No change to the scales." && i.Status == ItemStatus.Confirmed);
        stored.FindItem(id).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Suggested);
        _h.BriefOnDisk(session.Slug).ShouldNotContain("Operators see the weight on screen.");
    }

    [Fact]
    public async Task After_a_reload_the_requester_can_repeat_the_step()
    {
        BriefItem? suggestion = null;
        var session = await OpenAsync(setup: s => suggestion = _h.Suggest(s, BriefSection.Goals, "Operators see the weight on screen."));
        var id = suggestion.ShouldNotBeNull().Id;
        using var otherWindow = new FolderFeatureStore(_h.FeaturesFolder, _h.Clock);
        var theirs = (await otherWindow.LoadAsync(session.Slug, Ct)).ShouldNotBeNull();
        theirs.Stage = Stage.Interview;
        await otherWindow.SaveAsync(theirs, Ct);
        await _workspace.ConfirmAsync(id, 1);

        await _workspace.ConfirmAsync(id, 1);

        _workspace.Error.ShouldBeNull();
        var stored = await _h.StoredAsync(session.Slug);
        stored.FindItem(id).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Confirmed);
        stored.Stage.ShouldBe(Stage.Interview);
    }

    [Fact]
    public async Task Accepting_a_line_that_changed_since_it_was_shown_says_so_and_confirms_nothing()
    {
        BriefItem? suggestion = null;
        var session = await OpenAsync(setup: s =>
        {
            suggestion = _h.Suggest(s, BriefSection.Goals, "Operators see the weight on screen.");
            suggestion.Text = "Operators see the weight and the tare on screen.";
            suggestion.Revision = 2;
        });
        var id = suggestion.ShouldNotBeNull().Id;

        await _workspace.ConfirmAsync(id, 1);

        _workspace.Error.ShouldBe($"Line {id} changed since it was shown. Read it again before confirming.");
        _workspace.CanRetry.ShouldBeFalse();
        _workspace.Busy.ShouldBeFalse();
        var item = _workspace.Session.ShouldNotBeNull().FindItem(id).ShouldNotBeNull();
        item.Status.ShouldBe(ItemStatus.Suggested);
        item.ConfirmedRevision.ShouldBeNull();
        var stored = (await _h.StoredAsync(session.Slug)).FindItem(id).ShouldNotBeNull();
        stored.Status.ShouldBe(ItemStatus.Suggested);
        stored.ConfirmedRevision.ShouldBeNull();
        _h.BriefOnDisk(session.Slug).ShouldNotContain("Operators see the weight");
    }

    [Fact]
    public async Task A_technical_note_cannot_be_accepted_as_the_requesters_own()
    {
        BriefItem? note = null;
        var session = await OpenAsync(setup: s => note = _h.Editor.AddSuggestion(s, BriefSection.TechnicalNotes, null, "The data model already has a barcode field.", ["IN-001"]));
        var id = note.ShouldNotBeNull().Id;

        await _workspace.ConfirmAsync(id, 1);

        _workspace.Error.ShouldNotBeNull().ShouldContain("Technical notes");
        (await _h.StoredAsync(session.Slug)).FindItem(id).ShouldNotBeNull().Status.ShouldBe(ItemStatus.Suggested);
    }

    [Fact]
    public async Task Two_steps_issued_back_to_back_run_one_at_a_time_and_both_are_applied()
    {
        var session = await OpenAsync();
        var call = _h.BlockModel(honoursCancellation: true);

        var answer = _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await call.Started.Task.WaitAsync(KvasirHarness.Patience, Ct);
        var add = _workspace.AddAsync(BriefSection.Goals, null, "Operators see the weight on screen.");

        add.IsCompleted.ShouldBeFalse("the second step waits for the first");
        (await _h.StoredAsync(session.Slug)).Items.ShouldBeEmpty();

        call.Reply.SetResult(new ModelReply(KvasirHarness.QuestionOnlyReply));
        await Task.WhenAll(answer, add).WaitAsync(KvasirHarness.Patience, Ct);

        _workspace.Error.ShouldBeNull();
        _workspace.Busy.ShouldBeFalse();
        var stored = await _h.StoredAsync(session.Slug);
        stored.Answers.Select(a => a.Kind).ShouldBe([AnswerKind.Answer, AnswerKind.BriefEdit]);
        stored.Conversation[^1].Text.ShouldBe("Who uses it?");
        var goal = stored.Items.Single();
        goal.Text.ShouldBe("Operators see the weight on screen.");
        goal.Status.ShouldBe(ItemStatus.Confirmed);
        goal.SourceIds.ShouldBe(["A2"]);
    }

    [Fact]
    public async Task A_step_that_cannot_be_saved_keeps_the_tab_alive_and_says_what_happened()
    {
        var flaky = new FlakyFeatureStore(_h.Store);
        using var workspace = new FeatureWorkspace(
            flaky, _h.Engine, _h.Gaps, _h.Challenge, _h.Contexts, _h.Editor, NullLogger<FeatureWorkspace>.Instance);
        var feature = await _h.NewFeatureAsync();
        (await workspace.LoadAsync(feature.Slug)).ShouldBeTrue();
        flaky.FailOnce(_ => true, new IOException("The disk is full."));

        await workspace.SetStageAsync(Stage.Gaps);

        workspace.Error.ShouldBe("Kvasir couldn't finish that step: The disk is full.");
        workspace.Busy.ShouldBeFalse();
        (await _h.StoredAsync(feature.Slug)).Stage.ShouldBe(Stage.Idea);

        await workspace.SetContextAsync([]);

        workspace.Error.ShouldBeNull();
    }

    [Fact]
    public async Task Changing_the_stage_is_saved()
    {
        var session = await OpenAsync();

        await _workspace.SetStageAsync(Stage.Challenge);

        _workspace.Session.ShouldNotBeNull().Stage.ShouldBe(Stage.Challenge);
        (await _h.StoredAsync(session.Slug)).Stage.ShouldBe(Stage.Challenge);
    }

    [Fact]
    public async Task Choosing_the_stage_the_feature_is_already_in_saves_nothing()
    {
        var session = await OpenAsync();
        var revision = (await _h.StoredAsync(session.Slug)).Revision;

        await _workspace.SetStageAsync(Stage.Idea);

        (await _h.StoredAsync(session.Slug)).Revision.ShouldBe(revision);
    }

    [Fact]
    public async Task Choosing_the_context_is_saved()
    {
        var session = await OpenAsync();
        string[] sources = ["0123456789abcdef0123456789abcdef", "fedcba9876543210fedcba9876543210"];

        await _workspace.SetContextAsync(sources);

        var stored = await _h.StoredAsync(session.Slug);
        stored.ContextSourceIds.ShouldBe(sources);
        stored.NotesDate.ShouldBeNull("neither source exists, so no notes are read");

        await _workspace.SetContextAsync([]);

        stored = await _h.StoredAsync(session.Slug);
        stored.ContextSourceIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_context_changes_queued_together_both_count()
    {
        var session = await OpenAsync();
        const string First = "0123456789abcdef0123456789abcdef";
        const string Second = "fedcba9876543210fedcba9876543210";

        var applied = await Task.WhenAll(
            _workspace.ChangeContextAsync(session.Slug, ids => [.. ids, First]),
            _workspace.ChangeContextAsync(session.Slug, ids => [.. ids, Second]));

        applied.ShouldBe([true, true]);
        (await _h.StoredAsync(session.Slug)).ContextSourceIds.ShouldBe([First, Second], ignoreOrder: true);
    }

    [Fact]
    public async Task A_context_change_meant_for_a_feature_that_is_no_longer_open_is_dropped()
    {
        var first = await OpenAsync("First");
        var second = await OpenAsync("Second");

        var applied = await _workspace.ChangeContextAsync(first.Slug, ids => [.. ids, "0123456789abcdef0123456789abcdef"]);

        applied.ShouldBeFalse();
        (await _h.StoredAsync(first.Slug)).ContextSourceIds.ShouldBeEmpty();
        (await _h.StoredAsync(second.Slug)).ContextSourceIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task Choosing_reference_notes_stamps_the_feature_and_offers_the_Platform_expert()
    {
        var session = await OpenAsync();
        _workspace.Context.HasNotes.ShouldBeFalse();
        _workspace.ApplicableLenses.ShouldNotContain(Lenses.PlatformExpert);
        var notes = await _h.AddNotesAsync();

        await _workspace.SetContextAsync([notes.Id]);

        _workspace.Error.ShouldBeNull();
        _workspace.Context.HasClaims.ShouldBeTrue();
        _workspace.ApplicableLenses.ShouldBe(Lenses.All);
        var stored = await _h.StoredAsync(session.Slug);
        stored.ContextSourceIds.ShouldBe([notes.Id]);
        stored.NotesDate.ShouldBe(KvasirHarness.Start.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        // Taking the notes away again leaves no date behind while nothing cites a note.
        await _workspace.SetContextAsync([]);

        _workspace.Context.HasNotes.ShouldBeFalse();
        _workspace.ApplicableLenses.ShouldNotContain(Lenses.PlatformExpert);
        (await _h.StoredAsync(session.Slug)).NotesDate.ShouldBeNull();
    }

    [Fact]
    public async Task Opening_a_feature_reads_its_context_and_leaving_it_forgets_it()
    {
        var notes = await _h.AddNotesAsync();
        var feature = await _h.NewFeatureAsync(setup: s => s.ContextSourceIds = [notes.Id]);

        (await _workspace.LoadAsync(feature.Slug)).ShouldBeTrue();

        _workspace.Context.CanCite(SampleNotes.Current).ShouldBeTrue();
        _workspace.ApplicableLenses.ShouldContain(Lenses.PlatformExpert);

        // The notes are deleted in Settings while the feature is open.
        await _h.Sources.DeleteAsync(notes.Id, TestContext.Current.CancellationToken);
        await _workspace.RefreshContextAsync();

        _workspace.Context.HasNotes.ShouldBeFalse();

        _workspace.Leave();

        _workspace.Context.ShouldBeSameAs(Kvasir.Core.Context.FeatureContext.None);
    }

    // ---- Gaps

    private static GapFinding Finding(string id, FindingStatus status = FindingStatus.Open) => new()
    {
        Id = id,
        Lens = Lenses.Newcomer,
        Severity = FindingSeverity.Important,
        Problem = "It is not clear who uses this.",
        Question = "Who uses it?",
        Status = status,
        Run = 1,
    };

    [Theory]
    [InlineData(FindingStatus.Kept)]
    [InlineData(FindingStatus.Dismissed)]
    public async Task An_open_finding_can_be_kept_or_dismissed(FindingStatus status)
    {
        var session = await OpenAsync(setup: s => s.Gaps.Findings.Add(Finding("G1")));

        await _workspace.CloseFindingAsync("G1", status);

        _workspace.Error.ShouldBeNull();
        (await _h.StoredAsync(session.Slug)).Gaps.Findings.Single().Status.ShouldBe(status);
    }

    [Theory]
    [InlineData(FindingStatus.Answered)]
    [InlineData(FindingStatus.Open)]
    public async Task An_open_finding_cannot_be_closed_as_anything_but_kept_or_dismissed(FindingStatus status)
    {
        var session = await OpenAsync(setup: s => s.Gaps.Findings.Add(Finding("G1")));

        await _workspace.CloseFindingAsync("G1", status);

        var stored = (await _h.StoredAsync(session.Slug)).Gaps.Findings.Single();
        stored.Status.ShouldBe(FindingStatus.Open);
        stored.AnswerId.ShouldBeNull();
    }

    [Theory]
    [InlineData(FindingStatus.Answered, FindingStatus.Kept)]
    [InlineData(FindingStatus.Answered, FindingStatus.Dismissed)]
    [InlineData(FindingStatus.Kept, FindingStatus.Dismissed)]
    [InlineData(FindingStatus.Dismissed, FindingStatus.Kept)]
    public async Task A_finding_that_was_already_dealt_with_stays_as_it_is(FindingStatus current, FindingStatus requested)
    {
        var session = await OpenAsync(setup: s => s.Gaps.Findings.Add(Finding("G1", current)));

        await _workspace.CloseFindingAsync("G1", requested);

        (await _h.StoredAsync(session.Slug)).Gaps.Findings.Single().Status.ShouldBe(current);
    }

    [Fact]
    public async Task Closing_a_finding_that_does_not_exist_changes_nothing()
    {
        var session = await OpenAsync(setup: s => s.Gaps.Findings.Add(Finding("G1")));

        await _workspace.CloseFindingAsync("G9", FindingStatus.Kept);

        _workspace.Error.ShouldBeNull();
        (await _h.StoredAsync(session.Slug)).Gaps.Findings.Single().Status.ShouldBe(FindingStatus.Open);
    }

    [Fact]
    public async Task Saying_the_teach_back_is_wrong_adds_one_open_finding_even_when_pressed_twice()
    {
        var session = await OpenAsync(setup: s =>
        {
            s.Gaps.Runs = 1;
            s.Gaps.TeachBack = "The feature shows piece weights on the registration screen.";
        });

        await _workspace.AnswerTeachBackAsync(false);
        await _workspace.AnswerTeachBackAsync(false);

        var gaps = (await _h.StoredAsync(session.Slug)).Gaps;
        gaps.TeachBackVerdict.ShouldBe(TeachBackVerdict.Wrong);
        var finding = gaps.Findings.Single();
        finding.Status.ShouldBe(FindingStatus.Open);
        finding.Lens.ShouldBe(Lenses.Newcomer);
        finding.Severity.ShouldBe(FindingSeverity.Blocker);
        finding.Quote.ShouldBe("The feature shows piece weights on the registration screen.");
        ModelMustHaveBeenCalled(0);
    }

    [Fact]
    public async Task Saying_the_teach_back_is_right_is_saved_and_adds_no_finding()
    {
        var session = await OpenAsync(setup: s =>
        {
            s.Gaps.Runs = 1;
            s.Gaps.TeachBack = "The feature shows piece weights on the registration screen.";
        });

        await _workspace.AnswerTeachBackAsync(true);

        var gaps = (await _h.StoredAsync(session.Slug)).Gaps;
        gaps.TeachBackVerdict.ShouldBe(TeachBackVerdict.Right);
        gaps.Findings.ShouldBeEmpty();
    }

    // ---- Export: nothing leaves without the requester's own press

    [Fact]
    public async Task Working_on_a_feature_never_sends_anything_to_a_connected_tool()
    {
        _h.ConnectAha().ConnectConfluence();
        BriefItem? suggestion = null;
        await OpenAsync(setup: s => suggestion = _h.Suggest(s, BriefSection.Goals, "Operators see the weight on screen."));
        _h.ModelReplies(KvasirHarness.QuestionOnlyReply);

        await _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await _workspace.ConfirmAsync(suggestion.ShouldNotBeNull().Id, 1);
        await _workspace.AddAsync(BriefSection.Hypothesis, null, "Fewer typing errors at registration.");
        await _workspace.SetStageAsync(Stage.Ready);

        _workspace.Error.ShouldBeNull();
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        A.CallTo(_h.Aha).MustNotHaveHappened();
        A.CallTo(_h.Secrets).MustNotHaveHappened();
        _workspace.Session.ShouldNotBeNull().PublishAttempts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_send_runs_as_one_step_of_the_feature_and_its_result_is_kept_for_that_place()
    {
        var session = await OpenAsync();
        (bool Busy, string? With, FeatureSession? Given) during = default;

        await _workspace.SendAsync("somewhere", "sending the brief", (given, _) =>
        {
            during = (_workspace.Busy, _workspace.BusyWith, given);
            return Task.FromResult(new PublishResult("https://example.com/pages/1"));
        });

        during.ShouldBe((true, "sending the brief", session));
        _workspace.Busy.ShouldBeFalse();
        _workspace.Error.ShouldBeNull();
        _workspace.LastSend("somewhere").ShouldNotBeNull().Url.ShouldBe("https://example.com/pages/1");
        _workspace.LastSend("SomeWhere").ShouldNotBeNull().Succeeded.ShouldBeTrue();
        _workspace.LastSend("elsewhere").ShouldBeNull("each place has its own result");
    }

    [Fact]
    public async Task A_send_that_breaks_keeps_the_tab_alive_and_forgets_the_earlier_result()
    {
        await OpenAsync();
        await _workspace.SendAsync("somewhere", "sending the brief", (_, _) => Task.FromResult(new PublishResult("https://example.com/pages/1")));

        await _workspace.SendAsync("somewhere", "sending the brief", (_, _) => throw new IOException("The disk is full."));

        _workspace.Error.ShouldNotBeNull().ShouldContain("The disk is full.");
        _workspace.Busy.ShouldBeFalse();
        _workspace.LastSend("somewhere").ShouldBeNull("the earlier result is not shown as if it were this one's");
    }

    [Fact]
    public async Task The_result_of_a_send_is_not_shown_on_the_next_feature_opened_in_the_same_tab()
    {
        await OpenAsync("First feature");
        var second = await _h.NewFeatureAsync("Second feature");
        await _workspace.SendAsync("somewhere", "sending the brief", (_, _) => Task.FromResult(new PublishResult(null, "It didn't work.")));
        _workspace.LastSend("somewhere").ShouldNotBeNull();

        (await _workspace.LoadAsync(second.Slug)).ShouldBeTrue();

        _workspace.LastSend("somewhere").ShouldBeNull();

        await _workspace.SendAsync("somewhere", "sending the brief", (_, _) => Task.FromResult(new PublishResult(null, "It didn't work.")));
        _workspace.Leave();

        _workspace.LastSend("somewhere").ShouldBeNull();
    }

    [Fact]
    public async Task A_send_with_no_feature_open_does_nothing()
    {
        var called = false;

        await _workspace.SendAsync("somewhere", "sending the brief", (_, _) =>
        {
            called = true;
            return Task.FromResult(new PublishResult("https://example.com/pages/1"));
        });

        called.ShouldBeFalse();
        _workspace.LastSend("somewhere").ShouldBeNull();
    }

    [Fact]
    public async Task Reading_for_the_open_feature_changes_nothing_and_gives_the_fallback_when_there_is_no_feature()
    {
        (await _workspace.ReadAsync((_, _) => Task.FromResult("read"), "gone")).ShouldBe("gone");

        var session = await OpenAsync();
        var revision = (await _h.StoredAsync(session.Slug)).Revision;

        (await _workspace.ReadAsync((given, _) => Task.FromResult(given.Title), "gone")).ShouldBe(session.Title);
        (await _workspace.ReadAsync<string>((_, _) => throw new OperationCanceledException(), "gone")).ShouldBe("gone");

        _workspace.Busy.ShouldBeFalse();
        (await _h.StoredAsync(session.Slug)).Revision.ShouldBe(revision);

        _workspace.Leave();
        (await _workspace.ReadAsync((_, _) => Task.FromResult("read"), "gone")).ShouldBe("gone");
    }

    [Fact]
    public async Task Reading_does_not_wait_for_a_step_that_is_still_running()
    {
        await OpenAsync();
        var call = _h.BlockModel(honoursCancellation: true);
        var turn = _workspace.AnswerAsync(Answer, AnswerKind.Answer);
        await call.Started.Task.WaitAsync(KvasirHarness.Patience, Ct);

        var read = await _workspace.ReadAsync((_, _) => Task.FromResult("read"), "gone").WaitAsync(KvasirHarness.Patience, Ct);

        read.ShouldBe("read");
        _workspace.Busy.ShouldBeTrue();
        call.Reply.SetResult(new ModelReply(KvasirHarness.QuestionOnlyReply));
        await turn.WaitAsync(KvasirHarness.Patience, Ct);
    }

    // ---- Export: the requester's own link to this feature in another tool

    private const string Link = "https://tracker.example.com/items/42";

    [Fact]
    public async Task The_requesters_own_link_is_saved_as_a_confirmed_detail_and_shown_in_the_brief()
    {
        var session = await OpenAsync();
        _workspace.FeatureLinkItem.ShouldBeNull();

        (await _workspace.SetFeatureLinkAsync($"  {Link} ")).ShouldBeNull();

        var item = _workspace.FeatureLinkItem.ShouldNotBeNull();
        item.Text.ShouldBe(Link);
        item.Status.ShouldBe(ItemStatus.Confirmed);
        item.Origin.ShouldBe(ItemOrigin.RequesterEdit);
        (await _h.StoredAsync(session.Slug)).Header(HeaderField.FeatureLink).ShouldBe(Link);
        _h.BriefOnDisk(session.Slug).ShouldContain($"| **Feature link** | {Link} |");
        A.CallTo(_h.Model).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("item 42 in the tracker")]
    [InlineData("tracker.example.com/items/42")]
    [InlineData("http://tracker.example.com/items/42")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:secret@tracker.example.com/items/42")]
    public async Task A_link_that_is_not_a_plain_https_address_is_refused_and_nothing_is_saved(string? link)
    {
        var session = await OpenAsync();
        var revision = (await _h.StoredAsync(session.Slug)).Revision;

        var problem = await _workspace.SetFeatureLinkAsync(link);

        problem.ShouldBe("Paste the whole link from your browser. It starts with https://.");
        _workspace.FeatureLinkItem.ShouldBeNull();
        (await _h.StoredAsync(session.Slug)).Revision.ShouldBe(revision);
    }

    [Fact]
    public async Task Setting_the_link_again_replaces_it_and_removing_it_takes_it_out_of_the_brief()
    {
        var session = await OpenAsync();
        await _workspace.SetFeatureLinkAsync("https://tracker.example.com/items/41");

        await _workspace.SetFeatureLinkAsync(Link);

        _workspace.FeatureLinkItem.ShouldNotBeNull().Text.ShouldBe(Link);
        var brief = _h.BriefOnDisk(session.Slug);
        brief.ShouldContain(Link);
        brief.ShouldNotContain("items/41");

        await _workspace.RemoveFeatureLinkAsync();

        _workspace.FeatureLinkItem.ShouldBeNull();
        (await _h.StoredAsync(session.Slug)).Header(HeaderField.FeatureLink).ShouldBeNull();
        _h.BriefOnDisk(session.Slug).ShouldNotContain("Feature link");
        _h.BriefOnDisk(session.Slug).ShouldNotContain("tracker.example.com");
    }

    [Fact]
    public async Task Removing_a_link_that_is_not_there_does_nothing()
    {
        var session = await OpenAsync();
        var revision = (await _h.StoredAsync(session.Slug)).Revision;

        await _workspace.RemoveFeatureLinkAsync();

        (await _h.StoredAsync(session.Slug)).Revision.ShouldBe(revision);
        _workspace.Error.ShouldBeNull();
    }
}
