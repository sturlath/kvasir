using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Sharing;

namespace Kvasir.Core.Brief;

/// <summary>
/// The only place brief items change state. It enforces the scribe rule:
/// AI suggestions start unconfirmed, a confirmation applies to one exact revision,
/// and nothing the model sends can confirm anything. The one other way a line becomes confirmed
/// is <see cref="AddReceived"/>: a brief someone sent as a Kvasir file, taken as it is by the
/// receiver's own choice. Such lines are locked until the receiver goes through them again.
/// </summary>
public sealed class BriefEditor(TimeProvider clock)
{
    /// <summary>Adds an AI suggestion. It is not part of any output until the requester confirms it.</summary>
    public BriefItem AddSuggestion(
        FeatureSession session,
        BriefSection section,
        HeaderField? field,
        string text,
        IReadOnlyCollection<string> sourceIds,
        string? replaces = null,
        string? whoMightKnow = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(sourceIds);
        RequireOpen(session, section, field);

        // What was said in the Plan step supports the plan only, and the plan rests on nothing else:
        // a developer's words never become a line of the brief, and a plan line is never made from
        // the brief or the notes alone.
        var plan = Sections.IsPlan(section);
        var answers = sourceIds.Select(session.FindAnswer).OfType<Answer>().ToList();
        var fromReceivedPlan = sourceIds.Select(session.FindMaterial).OfType<Material>().Any(m => m.IsPlan);
        if (answers.Exists(a => a.InPlan != plan) || (plan && answers.Count == 0) || (!plan && fromReceivedPlan))
        {
            throw new BriefRuleException(OtherPartSource);
        }

        return Add(session, section, field, text, sourceIds, replaces, whoMightKnow);
    }

    /// <summary>What is said when a line would rest on an answer given in the other part.</summary>
    public const string OtherPartSource =
        "A line of the developer's part rests on something said in the Plan step, and a line of the brief on nothing said there.";

    /// <summary>What is said when a line of the developer's part is added to a feature that has none.</summary>
    public const string NoPlanHere = "Only a feature that came from someone else as a Kvasir file has a developer's part.";

    /// <summary>What is said when a line would replace one from the other part.</summary>
    public const string OtherPart = "A line of the developer's part can only replace a line of that part, and a line of the brief only a line of the brief.";

    /// <summary>
    /// A line may be added here. The developer's part is open on a feature that was received, also
    /// while the brief itself was accepted as it is. The brief is closed while it is accepted, but
    /// for the link that says where the receiver's own copy lives.
    /// </summary>
    private static void RequireOpen(FeatureSession session, BriefSection section, HeaderField? field)
    {
        if (Sections.IsPlan(section))
        {
            if (!session.CanPlan)
            {
                throw new BriefRuleException(NoPlanHere);
            }

            return;
        }

        if (session.IsAcceptedAsReceived && !(section == BriefSection.Header && field == HeaderField.FeatureLink))
        {
            throw new BriefRuleException(AcceptedAsReceived);
        }
    }

    public const string AcceptedAsReceived =
        "This brief was accepted as it was received, so it can't be changed. To change it, choose \"Go through it again\".";

    private BriefItem Add(
        FeatureSession session,
        BriefSection section,
        HeaderField? field,
        string text,
        IReadOnlyCollection<string> sourceIds,
        string? replaces = null,
        string? whoMightKnow = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(sourceIds);

        if (sourceIds.Count == 0)
        {
            throw new BriefRuleException("A brief line needs at least one source.");
        }

        if (section == BriefSection.Header && field is null)
        {
            throw new BriefRuleException("A header suggestion needs a field.");
        }

        if (replaces is not null)
        {
            var replaced = session.FindItem(replaces) ?? throw new BriefRuleException($"Line {replaces} does not exist.");
            if (Sections.IsPlan(replaced.Section) != Sections.IsPlan(section))
            {
                // The developer's part and the brief never rewrite each other.
                throw new BriefRuleException(OtherPart);
            }
        }

        var item = new BriefItem
        {
            Id = session.NextItemId(),
            Section = section,
            Field = section == BriefSection.Header ? field : null,
            Text = text.Trim(),
            SourceIds = [.. sourceIds.Distinct(StringComparer.Ordinal)],
            Status = ItemStatus.Suggested,
            Origin = ItemOrigin.AiSuggestion,
            Replaces = replaces,
            WhoMightKnow = string.IsNullOrWhiteSpace(whoMightKnow) ? null : whoMightKnow.Trim(),
            UpdatedAt = clock.GetUtcNow(),
        };

        session.Items.Add(item);
        return item;
    }

    // ---- Drawings

    /// <summary>What a press on a drawing is told when the drawing shows lines that are not accepted.</summary>
    public static string DrawingNeedsLines(IEnumerable<string> ids) =>
        $"This drawing shows lines that are not accepted: {string.Join(", ", ids)}. Accept those lines first, or remove the drawing.";

    /// <summary>
    /// Kvasir suggests a drawing of lines of one part: the brief, or the developer's part. It cites
    /// lines only, and it waits like a suggested line until the requester accepts it. A section
    /// has one drawing waiting at a time: a new suggestion takes the place of an earlier one.
    /// </summary>
    public Drawing AddDrawingSuggestion(
        FeatureSession session, DrawingKind kind, string title, BriefSection section, DrawingData data, IReadOnlyList<string> sourceIds, bool received = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(sourceIds);
        var plan = RequireDrawingPart(session, section);
        if (DrawingRules.Problem(kind, title, data) is { } problem)
        {
            throw new BriefRuleException("The drawing can't be drawn: " + problem);
        }

        var sources = sourceIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (sources.Count == 0)
        {
            throw new BriefRuleException("A drawing shows lines of the brief, so it must cite at least one.");
        }

        foreach (var id in sources)
        {
            if (session.FindItem(id) is not { } line
                || line.Status is not (ItemStatus.Suggested or ItemStatus.Confirmed)
                || line.Section is BriefSection.Header or BriefSection.TechnicalNotes
                || Sections.IsPlan(line.Section) != plan)
            {
                throw new BriefRuleException(plan
                    ? $"A drawing of the developer's part cites lines of that part only; '{id}' is not one."
                    : $"A drawing cites lines of the brief only; '{id}' is not one.");
            }
        }

        var drawings = session.Drawings ??= [];
        foreach (var waiting in drawings.Where(d => d.Section == section && d.Status == ItemStatus.Suggested))
        {
            waiting.Status = ItemStatus.Rejected;
        }

        if (drawings.Count(d => d.Status != ItemStatus.Rejected) >= DrawingRules.MaxDrawings)
        {
            throw new BriefRuleException($"A feature holds at most {DrawingRules.MaxDrawings} drawings. Remove one first.");
        }

        var drawing = new Drawing
        {
            Id = session.NextDrawingId(),
            Kind = kind,
            Title = title.Trim(),
            Section = section,
            Data = data,
            SourceIds = sources,
            Received = received,
            CreatedAt = clock.GetUtcNow(),
        };
        drawings.Add(drawing);
        return drawing;
    }

    /// <summary>
    /// The requester accepts a drawing. Every line it shows must be accepted first: a drawing never
    /// carries a line that is not in the brief.
    /// </summary>
    public void ConfirmDrawing(FeatureSession session, string drawingId)
    {
        var drawing = RequireDrawing(session, drawingId);
        RequireDrawingPart(session, drawing.Section);
        if (drawing.Status != ItemStatus.Suggested)
        {
            throw new BriefRuleException($"Drawing {drawingId} is {drawing.Status}; only a suggested drawing can be accepted.");
        }

        Stamp(session, drawing);
        drawing.Status = ItemStatus.Confirmed;

        // From here on it is this person's own: they looked at it and accepted it.
        drawing.Received = false;
        drawing.UpdatedAt = clock.GetUtcNow();
    }

    /// <summary>The requester keeps an accepted drawing although a line it shows was changed since: they looked, and it still holds.</summary>
    public void KeepDrawing(FeatureSession session, string drawingId)
    {
        var drawing = RequireDrawing(session, drawingId);
        RequireDrawingPart(session, drawing.Section);
        if (drawing.Status != ItemStatus.Confirmed)
        {
            throw new BriefRuleException($"Drawing {drawingId} is {drawing.Status}; only an accepted drawing can be kept.");
        }

        Stamp(session, drawing);
        drawing.UpdatedAt = clock.GetUtcNow();
    }

    /// <summary>The requester rejects a suggested drawing or removes an accepted one. It is kept for the log and never exported.</summary>
    public void RejectDrawing(FeatureSession session, string drawingId)
    {
        var drawing = RequireDrawing(session, drawingId);
        RequireDrawingPart(session, drawing.Section);
        drawing.Status = ItemStatus.Rejected;
        drawing.UpdatedAt = clock.GetUtcNow();
    }

    /// <summary>Records the revision of every line the drawing shows, and refuses when one of them is not accepted.</summary>
    private static void Stamp(FeatureSession session, Drawing drawing)
    {
        var missing = drawing.SourceIds.Where(id => session.FindItem(id) is not { Status: ItemStatus.Confirmed }).ToList();
        if (missing.Count > 0)
        {
            throw new BriefRuleException(DrawingNeedsLines(missing));
        }

        drawing.SourceRevisions = drawing.SourceIds.ToDictionary(id => id, id => session.FindItem(id)!.Revision, StringComparer.Ordinal);
    }

    /// <summary>
    /// Checks that a drawing may be added to or changed in this section now, and says which part it
    /// is. The brief takes no drawing while it is accepted as received; the developer's part takes
    /// one only on a feature that has a Plan step.
    /// </summary>
    private static bool RequireDrawingPart(FeatureSession session, BriefSection section)
    {
        if (section is BriefSection.Header or BriefSection.TechnicalNotes)
        {
            throw new BriefRuleException("A drawing belongs under a section of lines, not under the details or the technical notes.");
        }

        var plan = Sections.IsPlan(section);
        if (plan ? !session.CanPlan : session.IsAcceptedAsReceived)
        {
            throw new BriefRuleException(plan ? NoPlanHere : AcceptedAsReceived);
        }

        return plan;
    }

    private static Drawing RequireDrawing(FeatureSession session, string drawingId)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.FindDrawing(drawingId) ?? throw new BriefRuleException($"There is no drawing {drawingId}.");
    }

    /// <summary>The requester confirms the exact revision they were shown.</summary>
    public void Confirm(FeatureSession session, string itemId, int revision)
    {
        var item = Require(session, itemId);

        if (item.Section == BriefSection.TechnicalNotes)
        {
            throw new BriefRuleException("Technical notes are the developers' to verify, not the requester's to confirm.");
        }

        if (item.Status is not ItemStatus.Suggested)
        {
            throw new BriefRuleException($"Line {itemId} is {item.Status}; only a suggested line can be confirmed.");
        }

        if (item.Revision != revision)
        {
            throw new BriefRuleException($"Line {itemId} changed since it was shown. Read it again before confirming.");
        }

        // Confirming this line would put another one aside. A line that is locked stays.
        if ((item.Replaces is { } replacedId && session.FindItem(replacedId) is { } replaced && session.IsLocked(replaced))
            || (item.Section == BriefSection.Header && session.Items.Exists(i =>
                i.Id != item.Id && i.Section == BriefSection.Header && i.Field == item.Field && i.Status == ItemStatus.Confirmed && session.IsLocked(i))))
        {
            throw new BriefRuleException(AcceptedAsReceived);
        }

        item.Status = ItemStatus.Confirmed;
        item.ConfirmedRevision = revision;
        item.UpdatedAt = clock.GetUtcNow();

        SupersedePrevious(session, item);
    }

    /// <summary>
    /// The requester accepts the suggested lines of one section in one press. It is the same act as
    /// accepting each of them: every line goes through <see cref="Confirm"/>, at the revision the
    /// requester was shown. A line that changed since, or that a rule refuses, is left waiting and
    /// named, and the others are accepted. Never for the whole brief: a section is what fits on the
    /// screen to be read.
    /// </summary>
    public AcceptedLines ConfirmAll(FeatureSession session, BriefSection section, IReadOnlyList<ShownLine> shown)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(shown);
        if (section is BriefSection.Header or BriefSection.TechnicalNotes)
        {
            throw new BriefRuleException($"The lines of {Sections.Title(section)} are accepted one by one.");
        }

        // Nothing is accepted unless every line named is a line of this one section.
        var items = shown.Select(line => (Line: line, Item: Require(session, line.Id))).ToList();
        if (items.Find(i => i.Item.Section != section) is { Item: { } other })
        {
            throw new BriefRuleException($"Line {other.Id} is not a line of {Sections.Title(section)}.");
        }

        var accepted = new List<string>();
        var waiting = new List<string>();
        foreach (var (line, item) in items)
        {
            if (item.Status != ItemStatus.Suggested)
            {
                // Already accepted, rejected, or put aside by a line accepted a moment ago in this same press.
                continue;
            }

            if (item.Revision != line.Revision)
            {
                waiting.Add(item.Id);
                continue;
            }

            try
            {
                Confirm(session, item.Id, line.Revision);
                accepted.Add(item.Id);
            }
            catch (BriefRuleException)
            {
                waiting.Add(item.Id);
            }
        }

        return new AcceptedLines(accepted, waiting);
    }

    public void Reject(FeatureSession session, string itemId)
    {
        var item = RequireUnlocked(session, itemId);
        item.Status = ItemStatus.Rejected;
        item.UpdatedAt = clock.GetUtcNow();
    }

    /// <summary>
    /// The requester rewrites a line. Their own words, saved by them, are the confirmation of the new
    /// revision; the edit is recorded as an answer so the line keeps a source. Lens results are reset.
    /// </summary>
    public BriefItem Edit(FeatureSession session, string itemId, string newText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newText);
        var item = RequireUnlocked(session, itemId);

        if (item.Section == BriefSection.TechnicalNotes)
        {
            throw new BriefRuleException("Technical notes can be removed, not edited.");
        }

        var edit = RecordEdit(session, $"Edit of line {itemId}", newText, Sections.IsPlan(item.Section));

        item.Text = newText.Trim();
        item.Revision++;
        item.SourceIds = [.. item.SourceIds.Append(edit.Id).Distinct(StringComparer.Ordinal)];
        item.Origin = ItemOrigin.RequesterEdit;
        item.Status = ItemStatus.Confirmed;
        item.ConfirmedRevision = item.Revision;
        item.Tester = LensResult.NotRun;
        item.UpdatedAt = clock.GetUtcNow();

        SupersedePrevious(session, item);
        return item;
    }

    /// <summary>The requester writes a line directly into a section.</summary>
    public BriefItem AddByRequester(FeatureSession session, BriefSection section, HeaderField? field, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(session);
        if (section == BriefSection.TechnicalNotes)
        {
            throw new BriefRuleException("Technical notes are written from the reference notes only.");
        }

        RequireOpen(session, section, field);

        var edit = RecordEdit(session, $"Added to {Sections.Title(section)}", text, Sections.IsPlan(section));
        var item = Add(session, section, field, text, [edit.Id]);
        item.Origin = ItemOrigin.RequesterEdit;
        Confirm(session, item.Id, item.Revision);
        return item;
    }

    /// <summary>Records a Tester verdict, only for the revision it was made on.</summary>
    public void RecordTester(FeatureSession session, string itemId, int revision, LensState state, string? reason)
    {
        var item = Require(session, itemId);
        if (item.Section != BriefSection.AcceptanceCriteria || item.Revision != revision || session.IsLocked(item))
        {
            return;
        }

        item.Tester = new LensResult(state, revision, reason);
        item.UpdatedAt = clock.GetUtcNow();
    }

    /// <summary>The requester keeps a flagged acceptance criterion as it is; the flag stays visible.</summary>
    public void KeepDespiteFlag(FeatureSession session, string itemId)
    {
        var item = RequireUnlocked(session, itemId);
        if (item.Tester.State != LensState.Flagged || !item.Tester.AppliesTo(item))
        {
            throw new BriefRuleException($"Line {itemId} has no current Tester flag to keep.");
        }

        item.Tester = item.Tester with { KeptDespiteFlag = true };
        item.UpdatedAt = clock.GetUtcNow();
    }

    /// <summary>
    /// Opens a brief that came in a Kvasir file on a new feature, on the receiver's own choice. Taken
    /// as it is, every line is confirmed and locked, with the Tester's verdict the sender's Kvasir
    /// gave it. Gone through again, every line is a suggestion the receiver accepts or not. Either
    /// way the lines cite the received text, which is kept with the feature as material.
    /// </summary>
    public void AddReceived(FeatureSession session, SentBrief brief, string checksum, ReceivedMode mode)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentException.ThrowIfNullOrWhiteSpace(checksum);
        if (session.Items.Count > 0 || session.Received is not null)
        {
            throw new BriefRuleException("A brief someone sent can only be opened as a new feature.");
        }

        if (brief.Problem() is { } problem)
        {
            throw new BriefRuleException(problem);
        }

        // The brief keeps the language it was written in, so its headings match its lines.
        session.Language = brief.Language is { } language && Text.Texts.LanguageOf(language) != Text.Language.English ? language : null;

        var now = clock.GetUtcNow();
        var material = new Material
        {
            Id = session.NextMaterialId(),
            Kind = MaterialKinds.Received,
            Title = $"Brief received from {brief.Sender}",
            Origin = $"Kvasir file exported {ConfirmedBrief.Day(brief.SentAt)}",
            // The brief alone. A developer's part that came with it is kept as material of its own,
            // so the interviewer here is never shown it.
            Text = SentBriefDocument.Build(brief, withPlan: false).ToMarkdown(),
            AddedAt = now,
        };
        session.Materials.Add(material);
        session.Received = new Received
        {
            Sender = brief.Sender,
            SentAt = brief.SentAt,
            OriginFeatureId = brief.FeatureId,
            OriginRevision = brief.Revision,
            Checksum = checksum,
            Mode = mode,
            OpenedAt = now,
            CheckedByReviewer = brief.CheckedByReviewer,
            NotesDate = brief.NotesDate,
            EarlierHops = brief.Hops.Count == 0 ? null : [.. brief.Hops],
            ChallengeLog = brief.ChallengeLog.Count == 0
                ? null
                : [.. brief.ChallengeLog.Select(a => new ReceivedAnswer(a.Critic, a.Question, a.Answer, a.Outcome))],
            TechnicalNotes = brief.TechnicalNotes.Count == 0
                ? null
                : [.. brief.TechnicalNotes.Select(n => new ReceivedNote(n.Text, [.. n.NoteIds]))],
        };

        var accepted = mode == ReceivedMode.Accepted;

        // A line keeps the id it had where it was written, so a later version of the same brief can
        // be compared with this one line by line. The brief was checked whole above: every key has
        // the fixed shape and no two are alike. What has no key (a detail, a line from an older
        // file) gets a new id above the highest key, so nothing can clash.
        var highest = brief.Sections.Concat(brief.Plan ?? []).SelectMany(s => s.Lines)
            .Select(l => SentLine.TryKeyNumber(l.Key, out var number) ? number : 0)
            .DefaultIfEmpty(0)
            .Max();
        string NewId() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"B{++highest}");

        void AddLine(BriefSection section, HeaderField? field, string text, string? whoMightKnow, LensResult tester, Material? from = null, string? key = null) =>
            session.Items.Add(new BriefItem
            {
                Id = key ?? NewId(),
                Section = section,
                Field = field,
                Text = text.Trim(),
                SourceIds = [(from ?? material).Id],
                Status = accepted ? ItemStatus.Confirmed : ItemStatus.Suggested,
                Origin = ItemOrigin.Import,
                ConfirmedRevision = accepted ? 1 : null,
                WhoMightKnow = string.IsNullOrWhiteSpace(whoMightKnow) ? null : whoMightKnow.Trim(),
                Tester = accepted ? tester : LensResult.NotRun,
                UpdatedAt = now,
            });

        foreach (var detail in brief.Details)
        {
            // The brief was checked whole above, so every key is one this version knows.
            if (!Sections.TryParseField(detail.Field, out var field))
            {
                continue;
            }

            // The link says where the sender's copy lives. It is not a line to check: gone through
            // again it stays in the received text only, and the receiver sets their own in Export.
            if (field == HeaderField.FeatureLink && !accepted)
            {
                continue;
            }

            AddLine(BriefSection.Header, field, detail.Value, null, LensResult.NotRun);
        }

        foreach (var sent in brief.Sections)
        {
            if (!Sections.TryParseSection(sent.Section, out var section))
            {
                continue;
            }

            foreach (var line in sent.Lines)
            {
                // The verdict is the sender's Tester's, on this exact text. It is kept so the readiness
                // here is the readiness that was sent; nothing here ran.
                var tester = section != BriefSection.AcceptanceCriteria ? LensResult.NotRun
                    : line.TesterNote is { } note ? new LensResult(LensState.Flagged, 1, note, KeptDespiteFlag: true)
                    : line.TesterPassed ? new LensResult(LensState.Passed, 1)
                    : LensResult.NotRun;
                AddLine(section, null, line.Text, line.WhoMightKnow, tester, key: line.Key);
            }
        }

        // A drawing that came with the brief is taken the same way as the lines it shows: it
        // counts when the brief was accepted as it is, and waits to be accepted when it is gone
        // through again. Its lines kept their ids, so it still points at them.
        void AddDrawings()
        {
            foreach (var sent in brief.Drawings ?? [])
            {
                if (!Sections.TryParseSection(sent.Section, out var under))
                {
                    continue;
                }

                (session.Drawings ??= []).Add(new Drawing
                {
                    Id = sent.Id,
                    Kind = sent.Kind,
                    Title = sent.Title.Trim(),
                    Section = under,
                    Data = sent.Data,
                    SourceIds = [.. sent.Lines],
                    Status = accepted ? ItemStatus.Confirmed : ItemStatus.Suggested,
                    Received = true,
                    SourceRevisions = accepted && !sent.OutOfDate
                        ? sent.Lines.ToDictionary(id => id, id => session.FindItem(id)!.Revision, StringComparer.Ordinal)
                        : [],
                    CreatedAt = now,
                });
            }
        }

        // A developer's part that came with the brief is taken the same way as the brief: locked
        // when accepted, suggestions when gone through again.
        if (!brief.HasPlan)
        {
            AddDrawings();
            return;
        }

        var planMaterial = new Material
        {
            Id = session.NextMaterialId(),
            Kind = MaterialKinds.ReceivedPlan,
            Title = $"{DeveloperPlan.Heading} received from {brief.Sender}",
            Origin = material.Origin,
            Text = SentBriefDocument.BuildPlan(brief).ToMarkdown(),
            AddedAt = now,
        };
        session.Materials.Add(planMaterial);
        foreach (var sent in brief.Plan ?? [])
        {
            if (!Sections.TryParseSection(sent.Section, out var section) || !Sections.IsPlan(section))
            {
                continue;
            }

            foreach (var line in sent.Lines)
            {
                AddLine(section, null, line.Text, line.WhoMightKnow, LensResult.NotRun, planMaterial, line.Key);
            }
        }

        AddDrawings();
    }

    /// <summary>
    /// The receiver goes through a brief they had accepted as it was. One way: every locked line
    /// becomes a suggestion again, with no Tester verdict, and what they confirm from here on is
    /// theirs. The sender's Challenge Log and technical notes stay with the feature as material only.
    /// </summary>
    public void ReopenReceived(FeatureSession session, PickedUpRole role)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Received is not { Mode: ReceivedMode.Accepted } received)
        {
            throw new BriefRuleException("Only a brief that was accepted as received can be gone through again.");
        }

        var now = clock.GetUtcNow();
        foreach (var item in session.Items.Where(session.IsLocked).ToList())
        {
            if (item.Status == ItemStatus.Confirmed)
            {
                item.Status = ItemStatus.Suggested;
            }

            item.ConfirmedRevision = null;
            item.Tester = LensResult.NotRun;
            item.UpdatedAt = now;
        }

        // A drawing that came with the brief waits again too, like the lines it shows.
        foreach (var drawing in (session.Drawings ?? []).Where(d => d is { Received: true, Status: ItemStatus.Confirmed }))
        {
            drawing.Status = ItemStatus.Suggested;
            drawing.SourceRevisions = [];
            drawing.UpdatedAt = now;
        }

        received.Mode = ReceivedMode.Reviewed;
        received.OpenedAt = now;
        session.PickedUpBy = role;
    }

    private Answer RecordEdit(FeatureSession session, string question, string text, bool inPlan)
    {
        var answer = new Answer
        {
            Id = session.NextAnswerId(),
            Kind = AnswerKind.BriefEdit,
            Question = question,
            Text = text.Trim(),
            Stage = session.Stage,
            At = clock.GetUtcNow(),
            InPlan = inPlan,
        };
        session.Answers.Add(answer);
        return answer;
    }

    private static void SupersedePrevious(FeatureSession session, BriefItem confirmed)
    {
        if (confirmed.Replaces is { } replacedId && session.FindItem(replacedId) is { } replaced && replaced.Id != confirmed.Id)
        {
            // Another new version of the same line may have been accepted first: this one replaces that.
            var current = replaced;
            for (var hops = 0; current.Status == ItemStatus.Superseded && hops < session.Items.Count; hops++)
            {
                // A version in between may itself have been replaced since: follow it to the one that stands.
                var successor = session.Items.Find(i => i.Id != confirmed.Id && i.Replaces == current.Id && i.Status == ItemStatus.Confirmed)
                    ?? session.Items.Find(i => i.Id != confirmed.Id && i.Replaces == current.Id && i.Status == ItemStatus.Superseded);
                if (successor is null)
                {
                    break;
                }

                current = successor;
            }

            replaced.Status = ItemStatus.Superseded;
            if (current.Status == ItemStatus.Confirmed)
            {
                current.Status = ItemStatus.Superseded;
            }

            // A suggestion still waiting to replace the same line now replaces this one, so it shows what it changes.
            foreach (var waiting in session.Items.Where(i => i.Id != confirmed.Id && i.Status == ItemStatus.Suggested && i.Replaces == replacedId))
            {
                waiting.Replaces = confirmed.Id;
            }
        }

        if (confirmed.Section == BriefSection.Header)
        {
            foreach (var older in session.Items.Where(i =>
                         i.Id != confirmed.Id
                         && i.Section == BriefSection.Header
                         && i.Field == confirmed.Field
                         && i.Status == ItemStatus.Confirmed))
            {
                older.Status = ItemStatus.Superseded;
            }
        }
    }

    private static BriefItem RequireUnlocked(FeatureSession session, string itemId)
    {
        var item = Require(session, itemId);
        return session.IsLocked(item) ? throw new BriefRuleException(AcceptedAsReceived) : item;
    }

    private static BriefItem Require(FeatureSession session, string itemId)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.FindItem(itemId) ?? throw new BriefRuleException($"Line {itemId} does not exist.");
    }
}

/// <summary>A brief change that would break the scribe rule or an item's lifecycle.</summary>
/// <summary>A suggested line as the requester was shown it: which line, and which wording of it.</summary>
public sealed record ShownLine(string Id, int Revision);

/// <summary>What one press on "Accept all" did: the lines it accepted, and those it left waiting.</summary>
public sealed record AcceptedLines(IReadOnlyList<string> Accepted, IReadOnlyList<string> StillWaiting);

public sealed class BriefRuleException(string message) : InvalidOperationException(message);
