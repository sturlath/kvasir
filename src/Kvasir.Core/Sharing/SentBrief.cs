using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Sharing;

/// <summary>Who sends a brief, when, and from which feature. The name is typed by the sender: it is not proven.</summary>
public sealed record SendStamp(string Sender, DateTimeOffset SentAt, string FeatureId, long Revision);

/// <summary>One change in an update, as it is kept with the page it was written to.</summary>
public sealed class SentChange
{
    public required BriefChangeKind Kind { get; init; }

    /// <summary>The part of the brief it is in, as <see cref="BriefChanges.PartTitle"/> reads it.</summary>
    public required string Part { get; init; }

    public required string Text { get; init; }

    /// <summary>What a changed line said before.</summary>
    public string? Before { get; init; }
}

/// <summary>One time a brief was written to a page that keeps its history: who, when, and what changed.</summary>
public sealed class SentUpdate
{
    public required DateTimeOffset At { get; init; }

    public required string By { get; init; }

    public int DorLevel { get; init; }

    /// <summary>True for the first time the page was written.</summary>
    public bool First { get; init; }

    /// <summary>True when this update replaced a page that had changed since its writer last read it.</summary>
    public bool Replaced { get; init; }

    public int Added { get; init; }

    public int Changed { get; init; }

    public int Removed { get; init; }

    /// <summary>The changes themselves. Kept for the newest updates only; an older one keeps its counts.</summary>
    public List<SentChange>? Changes { get; init; }
}

/// <summary>An accepted drawing as it travels: what it holds and the lines it shows, by their keys.</summary>
public sealed class SentDrawing
{
    public required string Id { get; init; }

    public required DrawingKind Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>The key of the section it is shown under.</summary>
    public required string Section { get; init; }

    public required DrawingData Data { get; init; }

    /// <summary>The keys of the lines it shows.</summary>
    public required List<string> Lines { get; init; }

    /// <summary>A line it shows was changed after the sender accepted the drawing.</summary>
    public bool OutOfDate { get; init; }
}

/// <summary>One confirmed line as it travels.</summary>
public sealed class SentLine
{
    /// <summary>
    /// The line's own id in the sender's feature, such as <c>B12</c>. The receiver's feature keeps
    /// it, so two versions of a brief can be compared line by line. Not in a file of format 1 or 2.
    /// </summary>
    public string? Key { get; init; }

    public required string Text { get; init; }

    public string? WhoMightKnow { get; init; }

    /// <summary>The Tester's remark, only when the sender kept the line with that remark showing.</summary>
    public string? TesterNote { get; init; }

    /// <summary>The Tester read the line in the sender's Kvasir and found nothing.</summary>
    public bool TesterPassed { get; init; }

    /// <summary>True for a key as Kvasir writes one: <c>B</c> and a number without a leading zero, at most six digits.</summary>
    public static bool IsKey(string? key) => TryKeyNumber(key, out _);

    /// <summary>The number in a key, when it is one.</summary>
    public static bool TryKeyNumber(string? key, out int number)
    {
        number = 0;
        return key is { Length: >= 2 and <= 7 }
            && key[0] == 'B'
            && key[1] is >= '1' and <= '9'
            && key.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
            && int.TryParse(key.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number);
    }
}

/// <summary>The confirmed lines of one section, under the section's protocol key.</summary>
public sealed class SentSection
{
    public required string Section { get; init; }

    public required List<SentLine> Lines { get; init; }
}

/// <summary>One confirmed detail of the brief's header, under the field's protocol key.</summary>
public sealed class SentDetail
{
    public required string Field { get; init; }

    public required string Value { get; init; }
}

/// <summary>A critic question the sender answered and filed.</summary>
public sealed class SentAnswer
{
    public required string Critic { get; init; }

    public required string Question { get; init; }

    public required string Answer { get; init; }

    public required ChallengeOutcome Outcome { get; init; }
}

/// <summary>A technical note from the sender's Kvasir, with the ids of the sender's reference notes it cites.</summary>
public sealed class SentNote
{
    public required string Text { get; init; }

    public required List<string> NoteIds { get; init; }
}

/// <summary>
/// A brief as one person sends it to another: what the sender confirmed, and nothing else. It is
/// built from a <see cref="ConfirmedBrief"/>, never from a feature, so the conversation, the
/// answers, imported text, reader findings and unconfirmed lines cannot travel.
/// </summary>
public sealed class SentBrief
{
    /// <summary>The version of this shape. A Kvasir that knows only a lower one refuses the file.</summary>
    public required int Format { get; init; }

    public required string Sender { get; init; }

    public required DateTimeOffset SentAt { get; init; }

    public required string FeatureId { get; init; }

    public long Revision { get; init; }

    public required string Title { get; init; }

    public required List<SentDetail> Details { get; init; }

    public required List<SentSection> Sections { get; init; }

    /// <summary>
    /// The developer's part, by section, when the sender's feature has one. Not in a file of
    /// format 1, which was written before there was a developer's part.
    /// </summary>
    public List<SentSection>? Plan { get; init; }

    public required List<SentAnswer> ChallengeLog { get; init; }

    public required List<SentNote> TechnicalNotes { get; init; }

    /// <summary>The readiness the sender's Kvasir worked out, for the summary. The receiver's Kvasir works out its own.</summary>
    public required int DorLevel { get; init; }

    public required List<string> Missing { get; init; }

    public string? NotesDate { get; init; }

    /// <summary>The lines were confirmed by a reviewer of an existing feature, not by the person who asked for it.</summary>
    public bool CheckedByReviewer { get; init; }

    /// <summary>The times the brief already went from person to person and was accepted as it was, oldest first.</summary>
    public required List<Hop> Hops { get; init; }

    /// <summary>
    /// The updates of the page this data is written on, newest first. Only the data on such a page
    /// has them; a file that is sent has none. They are history to read, never lines of the brief.
    /// </summary>
    public List<SentUpdate>? Updates { get; set; }

    /// <summary>
    /// The version of the page this data was written as. A page whose own version is higher was
    /// changed after Kvasir wrote it.
    /// </summary>
    public int? PageVersion { get; set; }

    /// <summary>The most updates a page keeps.</summary>
    public const int MaxUpdates = 200;

    /// <summary>The accepted drawings, of the brief and of the developer's part. Absent when there is none.</summary>
    public List<SentDrawing>? Drawings { get; init; }

    /// <summary>
    /// The language of the brief: "is" for Icelandic, nothing for English. A receiver's feature
    /// takes it, so the brief's headings stay in the language its lines were written in.
    /// </summary>
    public string? Language { get; init; }

    /// <summary>Kvasir's own texts in the brief's language.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Text.Texts Texts => Text.Texts.For(Language);

    /// <summary>The drawings shown under a section.</summary>
    public IReadOnlyList<SentDrawing> DrawingsOf(BriefSection section) =>
        [.. (Drawings ?? []).Where(d => string.Equals(d.Section, Model.Sections.Key(section), StringComparison.Ordinal))];

    /// <summary>The lines of a section of the brief or of the developer's part, or none.</summary>
    public IReadOnlyList<SentLine> Lines(BriefSection section) =>
        (Model.Sections.IsPlan(section) ? Plan : Sections)
            ?.Find(s => string.Equals(s.Section, Model.Sections.Key(section), StringComparison.Ordinal))?.Lines ?? [];

    /// <summary>True when the developer's part holds at least one line.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasPlan => Plan is { } plan && plan.Exists(s => s.Lines.Count > 0);

    public static SentBrief From(ConfirmedBrief brief, SendStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(stamp);
        ArgumentException.ThrowIfNullOrWhiteSpace(stamp.Sender);

        return new SentBrief
        {
            Format = KvasirFile.Format,
            Sender = OneLine(stamp.Sender),
            SentAt = stamp.SentAt,
            FeatureId = stamp.FeatureId,
            Revision = stamp.Revision,
            Title = brief.Title,
            Details =
            [
                .. Enum.GetValues<HeaderField>()
                    .Where(f => brief.HeaderValue(f) is not null)
                    .Select(f => new SentDetail { Field = Model.Sections.Key(f), Value = brief.HeaderValue(f)! }),
            ],
            Sections =
            [
                .. Model.Sections.BodySections.Select(section => new SentSection
                {
                    Section = Model.Sections.Key(section),
                    Lines =
                    [
                        .. brief.Lines(section).Select(l => new SentLine
                        {
                            Key = l.Id,
                            Text = l.Text,
                            WhoMightKnow = l.WhoMightKnow,
                            TesterNote = l.KeptTesterNote,
                            TesterPassed = l.TesterPassed,
                        }),
                    ],
                }),
            ],
            Plan = !brief.HasPlan
                ? null
                :
                [
                    .. Model.Sections.PlanSections.Select(section => new SentSection
                    {
                        Section = Model.Sections.Key(section),
                        Lines = [.. brief.Lines(section).Select(l => new SentLine { Key = l.Id, Text = l.Text, WhoMightKnow = l.WhoMightKnow })],
                    }),
                ],
            ChallengeLog = [.. brief.ChallengeLog.Select(r => new SentAnswer { Critic = r.Critic, Question = r.Question, Answer = r.Answer, Outcome = r.Outcome })],
            TechnicalNotes = [.. brief.TechnicalNotes.Select(n => new SentNote { Text = n.Text, NoteIds = [.. n.SourceIds] })],
            DorLevel = brief.Readiness.DorLevel,
            Missing = [.. brief.Readiness.MissingForNextLevel],
            NotesDate = brief.NotesDate,
            CheckedByReviewer = brief.CheckedByReviewer,
            Hops = [.. brief.Hops],
            Language = brief.Texts.Language == Text.Language.English ? null : brief.Texts.Code,
            Drawings = brief.Drawings.Count == 0
                ? null
                :
                [
                    .. brief.Drawings.Select(d => new SentDrawing
                    {
                        Id = d.Drawing.Id,
                        Kind = d.Drawing.Kind,
                        Title = d.Drawing.Title,
                        Section = Model.Sections.Key(d.Drawing.Section),
                        Data = d.Drawing.Data,
                        Lines = [.. d.Drawing.SourceIds],
                        OutOfDate = d.OutOfDate,
                    }),
                ],
        };
    }

    /// <summary>
    /// Checks the data whole, so that nothing is created from a file that holds something this
    /// version has no place for. Returns what is wrong, in plain words, or null.
    /// </summary>
    public string? Problem()
    {
        const string NotWhole = "The file's data is not whole. Ask the sender to send it again.";
        if (Format is < 1 or > KvasirFile.Format
            || (Format < KvasirFile.FirstFormatWithPlan && Plan is not null)
            || string.IsNullOrWhiteSpace(Sender) || Sender.Length > MaxNameChars || HasLineBreak(Sender)
            || string.IsNullOrWhiteSpace(Title) || Title.Length > MaxTitleChars || HasLineBreak(Title)
            || string.IsNullOrWhiteSpace(FeatureId) || FeatureId.Length > MaxNameChars
            || Details is null || Sections is null || ChallengeLog is null || TechnicalNotes is null || Missing is null || Hops is null
            || DorLevel is < 0 or > 2)
        {
            return NotWhole;
        }

        if ((Format < KvasirFile.FirstFormatWithKeys && (Updates is not null || PageVersion is not null || Language is not null))
            || (Language is not null && !Text.Texts.IsCode(Language))
            || PageVersion is < 1
            || Updates is { Count: > MaxUpdates }
            || Updates?.Exists(u => u is null
                || string.IsNullOrWhiteSpace(u.By) || u.By.Length > MaxNameChars || HasLineBreak(u.By)
                || u.DorLevel is < 0 or > 2 || u.Added < 0 || u.Changed < 0 || u.Removed < 0
                || u.Changes?.Exists(c => c is null || !Enum.IsDefined(c.Kind) || string.IsNullOrWhiteSpace(c.Part) || c.Part.Length > MaxNameChars || string.IsNullOrWhiteSpace(c.Text)) == true) == true)
        {
            return NotWhole;
        }

        var fields = new HashSet<HeaderField>();
        foreach (var detail in Details)
        {
            // A key counts only as this Kvasir writes it. What is shown before the choice and what
            // is added after it look the key up the same way, so nothing can be in one and not the other.
            if (detail is null
                || string.IsNullOrWhiteSpace(detail.Value)
                || !Model.Sections.TryParseField(detail.Field, out var field)
                || !string.Equals(detail.Field, Model.Sections.Key(field), StringComparison.Ordinal)
                || !fields.Add(field))
            {
                return NotWhole;
            }
        }

        var sections = new HashSet<BriefSection>();
        foreach (var section in Sections)
        {
            if (section?.Lines is null
                || !Model.Sections.TryParseSection(section.Section, out var parsed)
                || !string.Equals(section.Section, Model.Sections.Key(parsed), StringComparison.Ordinal)
                || !Model.Sections.BodySections.Contains(parsed)
                || (parsed == BriefSection.Figures && Format < KvasirFile.FirstFormatWithFigures)
                || !sections.Add(parsed)
                || section.Lines.Exists(l => l is null || string.IsNullOrWhiteSpace(l.Text) || (l.TesterNote is not null && l.TesterPassed)))
            {
                return NotWhole;
            }
        }

        // The developer's part has its own sections, and no Tester ever read it.
        var planSections = new HashSet<BriefSection>();
        foreach (var section in Plan ?? [])
        {
            if (section?.Lines is null
                || !Model.Sections.TryParseSection(section.Section, out var parsed)
                || !string.Equals(section.Section, Model.Sections.Key(parsed), StringComparison.Ordinal)
                || !Model.Sections.IsPlan(parsed)
                || !planSections.Add(parsed)
                || section.Lines.Exists(l => l is null || string.IsNullOrWhiteSpace(l.Text) || l.TesterNote is not null || l.TesterPassed))
            {
                return NotWhole;
            }
        }

        if (ChallengeLog.Exists(a => a is null || string.IsNullOrWhiteSpace(a.Critic) || string.IsNullOrWhiteSpace(a.Question) || string.IsNullOrWhiteSpace(a.Answer) || !Enum.IsDefined(a.Outcome))
            || TechnicalNotes.Exists(n => n is null || string.IsNullOrWhiteSpace(n.Text) || n.NoteIds is null || n.NoteIds.Exists(string.IsNullOrWhiteSpace))
            || Missing.Exists(string.IsNullOrWhiteSpace)
            || Hops.Count > MaxHops
            || Hops.Exists(h => h is null || !h.Accepted || string.IsNullOrWhiteSpace(h.From) || h.From.Length > MaxNameChars || HasLineBreak(h.From)))
        {
            return NotWhole;
        }

        // From the format that has them, every line carries its key: the fixed shape, and no two
        // alike in the brief and the developer's part together. An earlier format has none.
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in Sections.Concat(Plan ?? []).SelectMany(s => s.Lines))
        {
            if (Format < KvasirFile.FirstFormatWithKeys ? line.Key is not null : !SentLine.IsKey(line.Key) || !keys.Add(line.Key!))
            {
                return NotWhole;
            }
        }

        // A drawing is checked like one the model offers: an id of the one shape, what the rules
        // allow, under a section of lines, and showing only lines of its own part that are in the file.
        if (Drawings is null)
        {
            return null;
        }

        if (Format < KvasirFile.FirstFormatWithKeys || Drawings.Count > DrawingRules.MaxDrawings)
        {
            return NotWhole;
        }

        var briefKeys = Sections.SelectMany(s => s.Lines).Select(l => l.Key!).ToHashSet(StringComparer.Ordinal);
        var planKeys = (Plan ?? []).SelectMany(s => s.Lines).Select(l => l.Key!).ToHashSet(StringComparer.Ordinal);
        var drawingIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var drawing in Drawings)
        {
            if (drawing is null
                || !DrawingRules.IsId(drawing.Id) || !drawingIds.Add(drawing.Id)
                || !Model.Sections.TryParseSection(drawing.Section, out var under)
                || !string.Equals(drawing.Section, Model.Sections.Key(under), StringComparison.Ordinal)
                || under is BriefSection.Header or BriefSection.TechnicalNotes
                || DrawingRules.Problem(drawing.Kind, drawing.Title, drawing.Data) is not null
                || drawing.Lines is not { Count: > 0 }
                || drawing.Lines.Distinct(StringComparer.Ordinal).Count() != drawing.Lines.Count
                || !drawing.Lines.TrueForAll((Model.Sections.IsPlan(under) ? planKeys : briefKeys).Contains))
            {
                return NotWhole;
            }
        }

        return null;
    }

    public const int MaxNameChars = 120;

    public const int MaxTitleChars = 300;

    private const int MaxHops = 50;

    /// <summary>A name as it travels: one line, no longer than <see cref="MaxNameChars"/>.</summary>
    public static string OneLine(string value)
    {
        var line = value.ReplaceLineEndings(" ").Trim();
        return line.Length > MaxNameChars ? line[..MaxNameChars].Trim() : line;
    }

    private static bool HasLineBreak(string value) => value.AsSpan().IndexOfAny('\r', '\n') >= 0;
}
