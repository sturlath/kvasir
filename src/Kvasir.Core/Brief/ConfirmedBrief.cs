using System.Globalization;
using Kvasir.Core.Model;
using Kvasir.Core.Text;

namespace Kvasir.Core.Brief;

/// <summary>One line of the brief that may leave Kvasir.</summary>
/// <param name="KeptTesterNote">The Tester's remark, only when the requester chose to keep the line with that remark shown.</param>
/// <param name="TesterPassed">The Tester read this exact line and found nothing. Only ever true for an acceptance criterion.</param>
public sealed record ConfirmedLine(
    string Id,
    string Text,
    IReadOnlyList<string> SourceIds,
    string? WhoMightKnow = null,
    string? KeptTesterNote = null,
    bool TesterPassed = false);

/// <summary>A drawing that may leave Kvasir: the requester accepted it, and every line it shows is still in the brief.</summary>
/// <param name="OutOfDate">A line it shows was changed after the drawing was accepted. Every output says so.</param>
public sealed record ConfirmedDrawing(Drawing Drawing, bool OutOfDate, Texts? Texts = null)
{
    /// <summary>What every output says under the picture: where it comes from and who accepted it.</summary>
    public string Caption
    {
        get
        {
            // A reader of a file or a page sees no line ids, so the caption names the part, not the lines.
            var t = Texts ?? Text.Texts.For(Language.English);
            var plan = Model.Sections.IsPlan(Drawing.Section);
            var caption = (plan, Drawing.Received) switch
            {
                (false, false) => t["Drawn by Kvasir from lines of the brief. Accepted by the requester."],
                (false, true) => t["Drawn by Kvasir from lines of the brief. It came with the brief."],
                (true, false) => t["Drawn by Kvasir from lines of the developer's plan. Accepted by the developer."],
                (true, true) => t["Drawn by Kvasir from lines of the developer's plan. It came with the brief."],
            };
            return OutOfDate ? caption + " " + t["A line it shows was changed since, so the drawing may be out of date."] : caption;
        }
    }
}

/// <summary>A critic question the requester answered and filed.</summary>
/// <param name="Question">
/// What was asked about: the topic the requester filed. For a question asked before topics were
/// filed, and for a row that came with a received brief, the question as it was asked.
/// </param>
public sealed record ChallengeLogRow(string Critic, string Question, string Answer, ChallengeOutcome Outcome);

/// <summary>
/// The only view of a feature that renderers get: what the requester confirmed. Every output
/// (brief.md, what each destination gets, what the fresh readers and critics read) is built from
/// this, so a suggested, rejected or superseded line, or AI commentary, cannot reach an output.
/// </summary>
public sealed class ConfirmedBrief
{
    private ConfirmedBrief()
    {
    }

    public required string Title { get; init; }

    /// <summary>
    /// The brief's language. Every heading and every sentence of Kvasir's own in a file or on a
    /// page made from this brief is in it. The lines are the requester's and are never translated.
    /// </summary>
    public Texts Texts { get; init; } = Texts.For(Language.English);

    public required Readiness Readiness { get; init; }

    public string? NotesDate { get; init; }

    /// <summary>
    /// The lines were confirmed by a reviewer of a feature someone else asked for, not by that person.
    /// Every output says so (<see cref="ReviewerNote"/>).
    /// </summary>
    public bool CheckedByReviewer { get; init; }

    /// <summary>What every output says when <see cref="CheckedByReviewer"/> is true.</summary>
    public const string ReviewerNote =
        "Confirmed by a reviewer from an existing feature. The person who asked for it has not confirmed it.";

    /// <summary>
    /// The times this brief came from someone else as a Kvasir file and was taken as it was, oldest
    /// first. The last one is how it came to this feature. Empty for a brief whose lines were
    /// confirmed here.
    /// </summary>
    public IReadOnlyList<Hop> Hops { get; init; } = [];

    /// <summary>
    /// What every output says about who confirmed the lines, or null when the person who asked for
    /// the feature confirmed them here. A brief that was received and accepted as it is says who
    /// sent it and that nobody checked it again.
    /// </summary>
    public string? ConfirmationNote
    {
        get
        {
            if (Hops.Count == 0)
            {
                return CheckedByReviewer ? Texts[ReviewerNote] : null;
            }

            var last = Hops[^1];
            var note = Texts.Format("Received from {0} as a Kvasir file exported {1}. Accepted as received on {2}, not checked again.", last.From, Day(last.SentAt), Day(last.At));
            if (CheckedByReviewer)
            {
                note += " " + Texts[ReviewerNote];
            }

            for (var i = Hops.Count - 2; i >= 0; i--)
            {
                note += " " + Texts.Format("Before that, {0} received it from {1} (exported {2}) and accepted it as received on {3}.", Hops[i + 1].From, Hops[i].From, Day(Hops[i].SentAt), Day(Hops[i].At));
            }

            if (TechnicalNotes.Count > 0)
            {
                note += " " + Texts["The technical notes came with it: they cite the sender's reference notes."];
            }

            return note;
        }
    }

    /// <summary>A date as every output writes it.</summary>
    public static string Day(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public required IReadOnlyDictionary<HeaderField, string> Header { get; init; }

    /// <summary>Body sections in template order; a section with nothing confirmed has an empty list.</summary>
    public required IReadOnlyDictionary<BriefSection, IReadOnlyList<ConfirmedLine>> Sections { get; init; }

    /// <summary>Requester answers to critic questions, with the outcome the requester chose.</summary>
    public required IReadOnlyList<ChallengeLogRow> ChallengeLog { get; init; }

    /// <summary>
    /// The one agreed exception to "confirmed only": Kvasir's own notes for the developers. They cite
    /// claims from the reference notes, are labelled as unverified AI text wherever they appear, and hold
    /// everything the requester did not remove.
    /// </summary>
    public required IReadOnlyList<ConfirmedLine> TechnicalNotes { get; init; }

    /// <summary>
    /// The developer's part, by section: lines a developer who received the brief accepted or
    /// wrote, or that came with a brief that was accepted as it is. It is not the brief. Only the
    /// outputs that are for the plan print it, under <see cref="Publish.DeveloperPlan.Note"/>.
    /// </summary>
    public IReadOnlyDictionary<BriefSection, IReadOnlyList<ConfirmedLine>> Plan { get; init; } =
        new Dictionary<BriefSection, IReadOnlyList<ConfirmedLine>>();

    /// <summary>True when the developer's part holds at least one line.</summary>
    public bool HasPlan => Plan.Values.Any(lines => lines.Count > 0);

    /// <summary>
    /// The drawings the requester accepted, of the brief and of the developer's part. A drawing
    /// that shows a line which is no longer in the brief is not among them: it would carry what
    /// nobody confirmed. Readers and critics are never shown drawings.
    /// </summary>
    public IReadOnlyList<ConfirmedDrawing> Drawings { get; init; } = [];

    /// <summary>The accepted drawings shown under a section.</summary>
    public IReadOnlyList<ConfirmedDrawing> DrawingsOf(BriefSection section) => [.. Drawings.Where(d => d.Drawing.Section == section)];

    /// <summary>True when a drawing of the brief (not of the developer's part) can be shown.</summary>
    public bool HasBriefDrawings => Drawings.Any(d => !Model.Sections.IsPlan(d.Drawing.Section));

    /// <summary>
    /// The accepted drawings of a feature that can be shown, and whether each is out of date.
    /// </summary>
    public static IReadOnlyList<ConfirmedDrawing> DrawingsFrom(FeatureSession session, Texts? language = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var texts = language ?? Texts.For(session.Language);
        var result = new List<ConfirmedDrawing>();
        foreach (var drawing in session.Drawings ?? [])
        {
            // Checked again here, whatever the stored feature says: only a drawing that can be drawn,
            // under a section of lines, with an id of the one shape, leaves Kvasir.
            if (drawing.Status != ItemStatus.Confirmed
                || !DrawingRules.IsId(drawing.Id)
                || drawing.Section is BriefSection.Header or BriefSection.TechnicalNotes
                || drawing.SourceIds is not { Count: > 0 }
                || DrawingRules.Problem(drawing.Kind, drawing.Title, drawing.Data) is not null)
            {
                continue;
            }

            var plan = Model.Sections.IsPlan(drawing.Section);
            var lines = drawing.SourceIds.Select(session.FindItem).ToList();
            if (lines.Exists(l => l is not { Status: ItemStatus.Confirmed } || Model.Sections.IsPlan(l.Section) != plan))
            {
                continue;
            }

            var outOfDate = lines.Exists(l => !drawing.SourceRevisions.TryGetValue(l!.Id, out var revision) || revision != l.Revision);
            result.Add(new ConfirmedDrawing(drawing, outOfDate, texts));
        }

        return result;
    }

    /// <summary>True when a developer opened the Plan step or the feature has plan lines, so an empty plan section is worth naming.</summary>
    public bool PlanStarted { get; init; }

    /// <summary>The confirmed lines of a section of the brief or of the developer's part.</summary>
    public IReadOnlyList<ConfirmedLine> Lines(BriefSection section) =>
        Sections.TryGetValue(section, out var lines) || Plan.TryGetValue(section, out lines) ? lines : [];

    public string? HeaderValue(HeaderField field) => Header.TryGetValue(field, out var value) ? value : null;

    public static ConfirmedBrief From(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return From(session, Texts.For(session.Language));
    }

    /// <summary>
    /// The confirmed brief with Kvasir's own texts in a given language. The fresh readers and the
    /// critics get it in English, whatever the brief's language, so the headings they name are
    /// the ones their rules know; the lines stay as the requester wrote them.
    /// </summary>
    public static ConfirmedBrief From(FeatureSession session, Texts texts)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(texts);

        var header = new Dictionary<HeaderField, string>();
        foreach (var field in Enum.GetValues<HeaderField>())
        {
            if (session.Header(field) is { } value)
            {
                header[field] = value;
            }
        }

        var sections = new Dictionary<BriefSection, IReadOnlyList<ConfirmedLine>>();
        foreach (var section in Model.Sections.BodySections)
        {
            sections[section] = [.. session.Confirmed(section).Select(ToLine)];
        }

        var plan = new Dictionary<BriefSection, IReadOnlyList<ConfirmedLine>>();
        foreach (var section in Model.Sections.PlanSections)
        {
            plan[section] = [.. session.Confirmed(section).Select(ToLine)];
        }

        // A brief that was accepted as received keeps what came with it: the sender's Challenge Log
        // and technical notes. Once the receiver goes through it again they are material only.
        var accepted = session.IsAcceptedAsReceived ? session.Received : null;
        var log = new List<ChallengeLogRow>();
        if (accepted?.ChallengeLog is { } receivedLog)
        {
            log.AddRange(receivedLog.Select(r => new ChallengeLogRow(r.Critic, r.Question, r.Answer, r.Outcome)));
        }

        foreach (var question in session.Challenge.Questions)
        {
            if (question is { Status: ChallengeStatus.Answered, Outcome: { } outcome, AnswerId: { } answerId }
                && session.FindAnswer(answerId) is { } answer)
            {
                // A critic may ask from a wrong premise on purpose, so a question asked by this version
                // reaches an output only as the topic the requester filed, and without one it has no row.
                var asked = question.TopicNeeded == true ? question.Topic : question.Ask;
                if (!string.IsNullOrWhiteSpace(asked))
                {
                    log.Add(new ChallengeLogRow(texts[Critics.Name(question.Critic)], asked, answer.Text, outcome));
                }
            }
        }

        return new ConfirmedBrief
        {
            Title = session.Title,
            Texts = texts,
            Readiness = ReadinessEvaluator.Evaluate(session, texts),
            // The date says which notes the brief was written with, so it only shows for a feature that reads or cites notes.
            NotesDate = accepted?.NotesDate ?? (session.ContextSourceIds.Count > 0 || session.CitesNotes ? session.NotesDate : null),
            CheckedByReviewer = accepted?.CheckedByReviewer ?? session.PickedUpBy == PickedUpRole.Reviewer,
            Hops = accepted is null ? [] : [.. accepted.EarlierHops ?? [], new Hop(accepted.Sender, accepted.SentAt, true, accepted.OpenedAt)],
            Header = header,
            Sections = sections,
            Plan = plan,
            PlanStarted = session.Plan is not null || plan.Values.Any(lines => lines.Count > 0),
            Drawings = DrawingsFrom(session, texts),
            ChallengeLog = log,
            TechnicalNotes =
            [
                .. (accepted?.TechnicalNotes ?? []).Select((n, i) => new ConfirmedLine($"R{i + 1}", n.Text, n.NoteIds)),
                .. session.Items
                    .Where(i => i.Section == BriefSection.TechnicalNotes && i.Status is ItemStatus.Suggested or ItemStatus.Confirmed)
                    .Select(i => new ConfirmedLine(i.Id, i.Text, i.SourceIds)),
            ],
        };
    }

    private static ConfirmedLine ToLine(BriefItem item)
    {
        // The Tester's wording is AI text. It is exported only once the requester kept the line
        // with that exact remark showing.
        var keptNote = item.Section == BriefSection.AcceptanceCriteria
                       && item.Tester is { State: LensState.Flagged, KeptDespiteFlag: true } tester
                       && tester.AppliesTo(item)
            ? tester.Reason
            : null;
        var passed = item.Section == BriefSection.AcceptanceCriteria
                     && item.Tester.State == LensState.Passed
                     && item.Tester.AppliesTo(item);
        return new ConfirmedLine(item.Id, item.Text, item.SourceIds, item.WhoMightKnow, keptNote, passed);
    }
}
