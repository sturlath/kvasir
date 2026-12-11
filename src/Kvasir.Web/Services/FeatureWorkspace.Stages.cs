using Kvasir.AI.Challenge;
using Kvasir.AI.Gaps;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Web.Modules;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>The Gaps, Challenge and Export steps of the open feature.</summary>
public sealed partial class FeatureWorkspace
{
    private readonly Lock _readersGate = new();

    /// <summary>The fresh readers that apply to the open feature.</summary>
    public IReadOnlyList<string> ApplicableLenses => GapsEngine.LensesFor(Context);

    /// <summary>Readers or critics that have come back during the run in progress. Replaced, never changed in place.</summary>
    public IReadOnlyCollection<string> ReadersDone { get; private set; } = [];

    /// <summary>The readers or critics the run in progress is waiting for.</summary>
    public IReadOnlyList<string> ReadersRunning { get; private set; } = [];

    // ---- Gaps

    /// <summary>Runs the fresh readers on the confirmed brief (all that apply, or the ones given).</summary>
    public Task RunGapsAsync(IReadOnlyCollection<string>? lenses = null) =>
        RunAsync(T["the fresh readers are reading your brief"], (session, ct) => RunGapsCoreAsync(session, lenses, ct));

    private async Task RunGapsCoreAsync(FeatureSession session, IReadOnlyCollection<string>? lenses, CancellationToken cancellationToken)
    {
        // Which readers apply depends on the notes as they are now, so they are read again first.
        Context = await contexts.LoadAsync(session, cancellationToken).ConfigureAwait(false);
        var applicable = GapsEngine.LensesFor(Context);
        StartReaders(lenses is null ? applicable : [.. applicable.Where(lenses.Contains)]);
        try
        {
            var outcome = await gaps.RunAsync(session, lenses, ReaderDone, cancellationToken).ConfigureAwait(false);
            if (!outcome.Succeeded)
            {
                Fail(outcome.Error ?? T["The readers couldn't run."], (s, ct) => RunGapsCoreAsync(s, lenses, ct));
            }
        }
        finally
        {
            ReadersRunning = [];
        }
    }

    // ---- What the developers gave back, and code

    /// <summary>
    /// Keeps the design the developers gave back with the feature it was added on, in place of one
    /// added before. Nothing reads it until the requester asks for the design reader.
    /// </summary>
    public Task AddDesignAsync(string featureId, ReturnedDesign design)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(featureId);
        ArgumentNullException.ThrowIfNull(design);
        if (string.IsNullOrWhiteSpace(design.Text) || design.Text.Length > ReturnedDesign.MaxChars)
        {
            throw new ArgumentException("The design is empty or too long.", nameof(design));
        }

        return RunAsync(null, async (session, ct) =>
        {
            // Added after the user opened another feature: that one didn't get it.
            if (!string.Equals(session.Id, featureId, StringComparison.Ordinal))
            {
                return;
            }

            session.Design = design;
            await store.SaveAsync(session, ct).ConfigureAwait(false);
        });
    }

    /// <summary>Removes the design. Questions the design reader asked stay, like any reader's.</summary>
    public Task RemoveDesignAsync() => SaveAfter(session => session.Design = null);

    /// <summary>Has the design reader compare the brief with the developers' design.</summary>
    public Task CheckDesignAsync() =>
        RunAsync(T["a reader is comparing the design with your brief"], CheckDesignCoreAsync);

    private async Task CheckDesignCoreAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        StartReaders([Lenses.Design]);
        try
        {
            var outcome = await gaps.CheckDesignAsync(session, cancellationToken).ConfigureAwait(false);
            if (!outcome.Succeeded || outcome.FailedLenses is { Count: > 0 })
            {
                Fail(outcome.Error ?? T["The reader couldn't run."], CheckDesignCoreAsync);
            }
        }
        finally
        {
            ReadersRunning = [];
        }
    }

    /// <summary>
    /// The documents of the open feature's sources the code reader may be given, by their key in this
    /// feature's list. Read from the sources as they were when the feature was opened or its context chosen.
    /// </summary>
    public IReadOnlyList<Kvasir.Core.Context.LookupDocument> ReadableDocuments => Context.LookupDocuments;

    /// <summary>The documents the code reader left out of its last run, for lack of room. For the screen only.</summary>
    public IReadOnlyList<string> CodeLeftOut { get; private set; } = [];

    /// <summary>Has the code reader read the brief beside the documents the requester picked.</summary>
    public Task CheckCodeAsync(IReadOnlyList<string> documentKeys, string? lookFor)
    {
        ArgumentNullException.ThrowIfNull(documentKeys);
        List<string> keys = [.. documentKeys];
        return RunAsync(T["a developer is reading the code you picked"], (session, ct) => CheckCodeCoreAsync(session, keys, lookFor, ct));
    }

    private async Task CheckCodeCoreAsync(FeatureSession session, IReadOnlyList<string> keys, string? lookFor, CancellationToken cancellationToken)
    {
        CodeLeftOut = [];
        StartReaders([Lenses.Code]);
        try
        {
            var outcome = await gaps.CheckCodeAsync(session, keys, lookFor, cancellationToken).ConfigureAwait(false);
            CodeLeftOut = outcome.LeftOut;
            if (!outcome.Succeeded || outcome.FailedLenses is { Count: > 0 })
            {
                Fail(outcome.Error ?? T["The reader couldn't run."], (s, ct) => CheckCodeCoreAsync(s, keys, lookFor, ct));
            }
        }
        finally
        {
            ReadersRunning = [];
        }
    }

    public Task AnswerFindingAsync(string findingId, string text, AnswerKind kind) => RunAsync(T["turning your answer into lines for the brief"], async (session, ct) =>
    {
        // An answer given here is not the answer to a question asked from the Export step.
        _focus = null;
        ApplyTurn(
            await gaps.AnswerFindingAsync(session, findingId, text, kind, ct).ConfigureAwait(false),
            (s, c) => gaps.RetryFindingAsync(s, findingId, c));
    });

    /// <summary>The requester keeps the brief as it is for this finding, or says it doesn't apply.</summary>
    public Task CloseFindingAsync(string findingId, FindingStatus status) => SaveAfter(session =>
    {
        if (session.Gaps.Findings.Find(f => f.Id == findingId) is { Status: FindingStatus.Open } finding
            && status is FindingStatus.Kept or FindingStatus.Dismissed)
        {
            // Keeping the brief as it is on the Tester's question about a criterion is the same press
            // as keeping that criterion despite the flag, so the readiness doesn't wait for it twice.
            if (status == FindingStatus.Kept && GapsEngine.FlaggedCriterionOf(session, finding) is { } criterion)
            {
                editor.KeepDespiteFlag(session, criterion.Id);
            }

            finding.Status = status;
        }
    });

    /// <summary>The requester says whether the newcomer understood the brief the way they mean it.</summary>
    public Task AnswerTeachBackAsync(bool right) => SaveAfter(session =>
    {
        if (right)
        {
            session.Gaps.TeachBackVerdict = TeachBackVerdict.Right;
        }
        else if (session.Gaps.TeachBackVerdict != TeachBackVerdict.Wrong)
        {
            GapsEngine.TeachBackIsWrong(session);
        }
    });

    // ---- Challenge

    public Task StartChallengeAsync(IReadOnlyCollection<string> critics, Intensity intensity) =>
        RunAsync(T["the critics are reading your brief"], (session, ct) => StartChallengeCoreAsync(session, critics, intensity, ct));

    private async Task StartChallengeCoreAsync(FeatureSession session, IReadOnlyCollection<string> critics, Intensity intensity, CancellationToken cancellationToken)
    {
        StartReaders([.. Critics.All.Where(critics.Contains)]);
        try
        {
            var outcome = await challenge.StartRoundAsync(session, critics, intensity, ReaderDone, cancellationToken).ConfigureAwait(false);
            if (!outcome.Succeeded)
            {
                Fail(outcome.Error ?? T["The critics couldn't run."], (s, ct) => StartChallengeCoreAsync(s, critics, intensity, ct));
            }
        }
        finally
        {
            ReadersRunning = [];
        }
    }

    public Task AnswerChallengeAsync(string questionId, string text, AnswerKind kind) => RunAsync(T["weighing your answer"], async (session, ct) =>
    {
        _focus = null;
        ApplyTurn(
            await challenge.AnswerAsync(session, questionId, text, kind, ct).ConfigureAwait(false),
            (s, c) => challenge.RetryAsync(s, questionId, c));
    });

    /// <summary>The requester decides what their answer means for the feature.</summary>
    public Task FileOutcomeAsync(string questionId, ChallengeOutcome outcome, string? topic = null) =>
        SaveAfter(session => ChallengeEngine.FileOutcome(session, questionId, outcome, topic));

    public Task SkipChallengeAsync(string questionId) => SaveAfter(session => ChallengeEngine.Skip(session, questionId));

    public Task StopChallengeAsync() => SaveAfter(ChallengeEngine.StopRound);

    // ---- Export

    /// <summary>
    /// Sends the brief to a destination, as one step of the feature. Only ever called from the user's
    /// own press of a button in that destination's tab.
    /// </summary>
    public Task SendAsync(string destinationId, string busyWith, Func<FeatureSession, CancellationToken, Task<PublishResult>> send)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationId);
        ArgumentNullException.ThrowIfNull(send);
        return RunAsync(busyWith, async (session, ct) =>
        {
            _lastSends.TryRemove(destinationId, out _);
            _lastSends[destinationId] = await send(session, ct).ConfigureAwait(false);
        });
    }

    /// <summary>What the last send to a destination led to, while this feature stays open.</summary>
    public PublishResult? LastSend(string destinationId) => _lastSends.GetValueOrDefault(destinationId);

    /// <summary>Records that the brief was handed on as a file, replacing an earlier handover with the same id.</summary>
    public Task MarkHandedOverAsync(string featureId, Handover handover)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(featureId);
        ArgumentNullException.ThrowIfNull(handover);
        ArgumentException.ThrowIfNullOrWhiteSpace(handover.Id);
        return RunAsync(null, async (session, ct) =>
        {
            // The copy or download finished after the user opened another feature: that one wasn't handed over.
            if (!string.Equals(session.Id, featureId, StringComparison.Ordinal))
            {
                return;
            }

            List<Handover> handovers = [.. (session.Handovers ?? []).Where(h => !string.Equals(h.Id, handover.Id, StringComparison.Ordinal)), handover];
            session.Handovers = handovers;
            await store.SaveAsync(session, ct).ConfigureAwait(false);
        });
    }

    /// <summary>
    /// Reads something for the open feature without changing it. The feature does not change, so
    /// this does not queue behind its steps.
    /// </summary>
    public async Task<T> ReadAsync<T>(Func<FeatureSession, CancellationToken, Task<T>> read, T whenGone)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (_disposed || Session is not { } session)
        {
            return whenGone;
        }

        try
        {
            return await read(session, _lifetime.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return whenGone;
        }
    }

    /// <summary>The requester's own link to this feature in another tool, if they set one.</summary>
    public BriefItem? FeatureLinkItem =>
        Session?.Items.LastOrDefault(i => i is { Section: BriefSection.Header, Field: HeaderField.FeatureLink, Status: ItemStatus.Confirmed });

    /// <summary>
    /// Records the requester's own link to this feature in another tool. It is typed by them, so it
    /// is theirs; it is only ever shown as a link, and Kvasir never opens it. Returns what is wrong
    /// with the link in plain words, or null when it was saved.
    /// </summary>
    public async Task<string?> SetFeatureLinkAsync(string? link)
    {
        if (SafeLinks.HttpsOrNull(link) is not { } safe)
        {
            return T["Paste the whole link from your browser. It starts with https://."];
        }

        await AddAsync(BriefSection.Header, HeaderField.FeatureLink, safe).ConfigureAwait(false);
        return null;
    }

    public Task RemoveFeatureLinkAsync() => FeatureLinkItem is { } item ? RejectAsync(item.Id) : Task.CompletedTask;

    private void StartReaders(IReadOnlyList<string> readers)
    {
        ReadersDone = [];
        ReadersRunning = readers;
        Notify();
    }

    private void ReaderDone(string key)
    {
        lock (_readersGate)
        {
            ReadersDone = [.. ReadersDone, key];
        }

        Notify();
    }
}
