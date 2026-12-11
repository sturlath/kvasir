using System.Globalization;
using Kvasir.AI.Challenge;
using Kvasir.AI.Gaps;
using Kvasir.AI.Interview;
using Kvasir.Core.Brief;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Storage;
using Kvasir.Core.Text;
using Kvasir.Web.Modules;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>
/// The open feature for one browser tab. Every change goes through here: one operation at a time,
/// saved straight away, and a save that lost a race reloads instead of overwriting. Leaving the
/// feature or closing the tab cancels whatever is still running for it, and a result is only
/// applied to the feature it was started for.
/// </summary>
public sealed partial class FeatureWorkspace(
    IFeatureStore store,
    InterviewEngine engine,
    GapsEngine gaps,
    ChallengeEngine challenge,
    FeatureContextLoader contexts,
    BriefEditor editor,
    ILogger<FeatureWorkspace> logger)
    : IOpenFeature, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource _lifetime = new();
    private Func<FeatureSession, CancellationToken, Task>? _retry;
    private bool _disposed;

    /// <summary>
    /// The part of the brief Kvasir was last asked about from the Export step. It is kept in this
    /// tab only, until the requester's next answer, and is never saved with the feature.
    /// </summary>
    private BriefSection? _focus;

    /// <summary>What the last send to each destination led to, for the feature that is open. Never saved.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, PublishResult> _lastSends = new(StringComparer.OrdinalIgnoreCase);

    public FeatureSession? Session { get; private set; }

    /// <summary>
    /// What the open feature has to go on besides the conversation, as it was when the feature was
    /// opened or its context was last chosen. It is for the screen only: every AI step reads the
    /// sources again for itself.
    /// </summary>
    public FeatureContext Context { get; private set; } = FeatureContext.None;

    public bool Busy { get; private set; }

    /// <summary>What Kvasir is doing while <see cref="Busy"/>, for the screen.</summary>
    public string? BusyWith { get; private set; }

    public string? Error { get; private set; }

    /// <summary>The last step failed and can be tried again without typing anything new.</summary>
    public bool CanRetry => _retry is not null;

    public event Action? Changed;

    /// <summary>How ready the open feature is, with what is missing said in the language of the screen.</summary>
    public Readiness Readiness => Session is null
        ? new Readiness(0, [], 0, [])
        : ReadinessEvaluator.Evaluate(Session, Texts.For(CultureInfo.CurrentUICulture));

    /// <summary>Opens a feature. Anything still running for the feature that was open is cancelled first.</summary>
    public async Task<bool> LoadAsync(string slug)
    {
        if (_disposed)
        {
            return false;
        }

        // This load's own token is taken before anything is awaited. Reading it later could pick up the
        // token of a newer navigation, and this load would then outlive its own cancellation.
        var mine = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _lifetime, mine);
        var token = mine.Token;
        await previous.CancelAsync().ConfigureAwait(false);

        try
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        // Whatever ran under the previous token has let go of the gate by now.
        previous.Dispose();
        try
        {
            Session = null;
            Error = null;
            _retry = null;
            _focus = null;
            _planFocus = null;
            _lastSends.Clear();
            var session = await store.LoadAsync(slug, token).ConfigureAwait(false);
            if (session is not null && session.Conversation.Count == 0)
            {
                await engine.StartAsync(session, token).ConfigureAwait(false);
            }

            var context = session is null ? FeatureContext.None : await ReadContextAsync(session, token).ConfigureAwait(false);

            // Only the newest navigation may decide which feature is open.
            if (!ReferenceEquals(_lifetime, mine))
            {
                return false;
            }

            Session = session;
            Context = context;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
        {
            LogFailed(logger, ex, slug);
            Error = T.Format("Kvasir couldn't open this feature: {0}", T.Message(ex.Message));
        }
        finally
        {
            Release();
            Notify();
        }

        return Session is not null;
    }

    /// <summary>The user left the feature page: stop whatever is still running for it.</summary>
    public void Leave()
    {
        if (_disposed)
        {
            return;
        }

        var previous = _lifetime;
        _lifetime = new CancellationTokenSource();
        previous.Cancel();
        Session = null;
        Context = FeatureContext.None;
        _focus = null;
        _planFocus = null;
        _lastSends.Clear();
    }

    /// <summary>For a feature that was just imported: the first turn, in which Kvasir reads the imported text.</summary>
    public Task FirstTurnIfNeededAsync() =>
        Session is { } session && InterviewEngine.NeedsFirstTurn(session)
            ? RunAsync(T["reading what you imported"], async (s, ct) => ApplyTurn(await engine.NextTurnAsync(s, ct).ConfigureAwait(false), engine.NextTurnAsync))
            : Task.CompletedTask;

    public Task AnswerAsync(string text, AnswerKind kind) => RunAsync(T["thinking"], async (session, ct) =>
    {
        // A question asked from the Export step keeps its focus for the answer to it, and no longer.
        var focus = _focus is { } part ? new TurnFocus(part, Answered: true) : null;
        _focus = null;
        ApplyTurn(
            await engine.AnswerAsync(session, text, kind, focus, ct).ConfigureAwait(false),
            (s, c) => engine.NextTurnAsync(s, focus, c));
    });

    /// <summary>
    /// The requester asks, from the Export step, to be asked about a part of the brief that is still
    /// empty. Kvasir asks one question about it in the interview; nothing is recorded as an answer.
    /// </summary>
    public Task AskAboutAsync(BriefSection section) =>
        RunAsync(section == BriefSection.Summary ? T["writing a summary"] : T["thinking about what to ask"], (session, ct) => AskAboutCoreAsync(session, section, ct));

    private async Task AskAboutCoreAsync(FeatureSession session, BriefSection section, CancellationToken cancellationToken)
    {
        _focus = null;
        var outcome = await engine.AskAboutAsync(session, section, cancellationToken).ConfigureAwait(false);
        if (outcome.Succeeded)
        {
            _focus = section;
        }
        else
        {
            Fail(outcome.Error ?? T["Kvasir couldn't ask about that."], (s, c) => AskAboutCoreAsync(s, section, c));
        }
    }

    /// <summary>Repeats the step that failed, without a new answer.</summary>
    public Task RetryAsync() => _retry is { } retry ? RunAsync(T["trying again"], retry) : Task.CompletedTask;

    public Task ConfirmAsync(string itemId, int revision) => SaveAfter(session => editor.Confirm(session, itemId, revision));

    /// <summary>
    /// Accepts the suggested lines of one section as they were shown, in one save. Returns what the
    /// press did, or null when nothing could be done (see <see cref="Error"/>).
    /// </summary>
    public async Task<AcceptedLines?> AcceptAllAsync(BriefSection section, IReadOnlyList<ShownLine> shown)
    {
        AcceptedLines? result = null;
        await SaveAfter(session => result = editor.ConfirmAll(session, section, shown));
        return result;
    }

    public Task RejectAsync(string itemId) => SaveAfter(session => editor.Reject(session, itemId));

    public Task EditAsync(string itemId, string text) => SaveAfter(session => editor.Edit(session, itemId, text));

    public Task AddAsync(BriefSection section, HeaderField? field, string text) => SaveAfter(session => editor.AddByRequester(session, section, field, text));

    public Task KeepDespiteFlagAsync(string itemId) => SaveAfter(session => editor.KeepDespiteFlag(session, itemId));

    /// <summary>The person accepts a drawing Kvasir suggested. Until then it is in no output.</summary>
    public Task AcceptDrawingAsync(string drawingId) => SaveAfter(session => editor.ConfirmDrawing(session, drawingId));

    /// <summary>The person looked at a drawing whose lines changed, and keeps it as it is.</summary>
    public Task KeepDrawingAsync(string drawingId) => SaveAfter(session => editor.KeepDrawing(session, drawingId));

    /// <summary>Rejects a suggested drawing, or removes an accepted one.</summary>
    public Task RemoveDrawingAsync(string drawingId) => SaveAfter(session => editor.RejectDrawing(session, drawingId));

    /// <summary>
    /// The person asks for a drawing of one section. One turn, in the interview or in the Plan step;
    /// nothing is recorded as an answer, and the drawing waits to be accepted like any other.
    /// </summary>
    public Task DrawAsync(BriefSection section) => RunAsync(T.In("busy", "drawing"), (session, ct) => DrawCoreAsync(session, section, ct));

    private async Task DrawCoreAsync(FeatureSession session, BriefSection section, CancellationToken cancellationToken)
    {
        var before = session.Drawings?.Count ?? 0;
        var outcome = await engine.DrawAsync(session, section, cancellationToken).ConfigureAwait(false);
        if (!outcome.Succeeded)
        {
            Fail(outcome.Error ?? T["Kvasir couldn't draw that."], (s, c) => DrawCoreAsync(s, section, c));
        }
        else if ((session.Drawings?.Count ?? 0) == before)
        {
            // Not an error and nothing to try again: Kvasir says why in the conversation.
            Notice = NothingToDraw;
        }
    }

    /// <summary>What is said when Kvasir was asked for a drawing and made none.</summary>
    public const string NothingToDraw = "Kvasir found nothing to draw in those lines. It says why in the conversation.";

    /// <summary>A short message about the last thing asked for that is not an error. Cleared by the next operation.</summary>
    public string? Notice { get; private set; }

    /// <summary>
    /// The receiver goes through a brief they had accepted as it was. Every received line becomes a
    /// suggestion, the feature goes back to the Interview step, and the conversation starts over
    /// with the opening for a feature that is being checked. The first turn is the caller's to start.
    /// </summary>
    public Task ReopenReceivedAsync(PickedUpRole role) => RunAsync(null, async (session, ct) =>
    {
        editor.ReopenReceived(session, role);
        session.Stage = Stage.Interview;
        if (session.Conversation.Count <= 1)
        {
            // All it held was the note that the brief was accepted as it is.
            session.Conversation.Clear();
        }

        await store.SaveAsync(session, ct).ConfigureAwait(false);
        await engine.StartAsync(session, ct).ConfigureAwait(false);
    });

    /// <summary>Moves the feature to another stage. Stages are soft gates: any stage can be opened.</summary>
    public Task SetStageAsync(Stage stage) => Session?.Stage == stage ? Task.CompletedTask : SaveAfter(session => session.Stage = stage);

    /// <summary>Remembers how the requester wants to share this brief: the id of a place in the Export step. Sends nothing.</summary>
    public Task SetShareAsAsync(string place)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(place);
        return Session is null || Session.ShareAs == place ? Task.CompletedTask : SaveAfter(session => session.ShareAs = place);
    }

    /// <summary>Chooses which of the user's context sources apply to this feature.</summary>
    public Task SetContextAsync(IReadOnlyList<string> sourceIds) => RunAsync(null, (session, ct) => ApplyContextAsync(session, sourceIds, ct));

    /// <summary>
    /// Changes which sources the feature reads, but only while <paramref name="slug"/> is still the
    /// open feature. The new list is made from what the feature reads when the change runs, after
    /// any change queued before it, so two changes never undo each other.
    /// </summary>
    /// <returns>Whether the change was made.</returns>
    public async Task<bool> ChangeContextAsync(string slug, Func<IReadOnlyList<string>, IReadOnlyList<string>> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var applied = false;
        await RunAsync(null, async (session, ct) =>
        {
            if (!string.Equals(session.Slug, slug, StringComparison.Ordinal))
            {
                return;
            }

            await ApplyContextAsync(session, change(session.ContextSourceIds), ct).ConfigureAwait(false);
            applied = true;
        }).ConfigureAwait(false);
        return applied;
    }

    private async Task ApplyContextAsync(FeatureSession session, IReadOnlyList<string> sourceIds, CancellationToken cancellationToken)
    {
        // Read first, so a source that can't be read leaves the feature as it was.
        var context = await contexts.LoadAsync(sourceIds, cancellationToken).ConfigureAwait(false);
        session.ContextSourceIds = [.. sourceIds];
        context.StampOn(session);
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        Context = context;
    }

    /// <summary>Reads the open feature's context again, after the user's sources may have changed.</summary>
    public async Task RefreshContextAsync()
    {
        if (_disposed || Session is not { } session)
        {
            return;
        }

        var context = await ReadContextAsync(session, _lifetime.Token).ConfigureAwait(false);
        if (ReferenceEquals(Session, session))
        {
            Context = context;
            Notify();
        }
    }

    private async Task<FeatureContext> ReadContextAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        try
        {
            return await contexts.LoadAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or OperationCanceledException)
        {
            // The feature still opens. The next AI step reads the sources itself and says what is wrong.
            return FeatureContext.None;
        }
    }

    /// <summary>Runs a change that needs no AI call and saves it.</summary>
    internal Task SaveAfter(Action<FeatureSession> change) => RunAsync(null, async (session, ct) =>
    {
        change(session);
        await store.SaveAsync(session, ct).ConfigureAwait(false);
    });

    /// <summary>Shows a turn's result; a failed turn can be retried with <paramref name="retry"/>.</summary>
    internal void ApplyTurn(TurnOutcome outcome, Func<FeatureSession, CancellationToken, Task<TurnOutcome>> retry)
    {
        Error = outcome.Error;
        _retry = outcome.Succeeded ? null : async (s, ct) => ApplyTurn(await retry(s, ct).ConfigureAwait(false), retry);
    }

    /// <summary>Shows a failed step that can be repeated with <paramref name="retry"/>.</summary>
    internal void Fail(string error, Func<FeatureSession, CancellationToken, Task>? retry)
    {
        Error = error;
        _retry = retry;
    }

    /// <summary>
    /// Runs one operation on the open feature. Operations queue behind each other; one that was
    /// queued for a feature the user has since left is dropped.
    /// </summary>
    internal async Task RunAsync(string? busyWith, Func<FeatureSession, CancellationToken, Task> operation)
    {
        if (_disposed || Session is not { } session)
        {
            return;
        }

        var token = _lifetime.Token;
        try
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!ReferenceEquals(Session, session))
        {
            Release();
            return;
        }

        Busy = true;
        BusyWith = busyWith;
        Error = null;
        Notice = null;
        _retry = null;
        Notify();
        try
        {
            await operation(session, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The user left this feature or closed the tab. What was saved stays saved.
        }
        catch (StaleRevisionException ex)
        {
            LogStale(logger, ex.Slug);
            await ReloadAsync(session.Slug, token).ConfigureAwait(false);
            Error = T["This feature was changed in another window, so it was reloaded. Please repeat your last step."];
        }
        catch (BriefRuleException ex)
        {
            await ReloadAsync(session.Slug, token).ConfigureAwait(false);
            Error = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            // Keep the tab alive and say what happened; what was saved before stays saved.
            LogFailed(logger, ex, session.Slug);
            Error = T.Format("Kvasir couldn't finish that step: {0}", T.Message(ex.Message));
        }
        finally
        {
            Busy = false;
            BusyWith = null;
            Release();
            Notify();
        }
    }

    private async Task ReloadAsync(string slug, CancellationToken cancellationToken)
    {
        try
        {
            Session = await store.LoadAsync(slug, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or InvalidDataException)
        {
            // Nothing to show: either the user left, or the next step will report the problem.
        }
    }

    private void Release()
    {
        try
        {
            _gate.Release();
        }
        catch (ObjectDisposedException)
        {
            // The tab closed while the operation was finishing.
        }
    }

    private void Notify() => Changed?.Invoke();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
        _gate.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Feature {Slug} changed elsewhere; reloading.")]
    private static partial void LogStale(ILogger logger, string slug);

    [LoggerMessage(Level = LogLevel.Error, Message = "A step on feature {Slug} failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string slug);
}
