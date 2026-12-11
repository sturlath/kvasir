using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kvasir.Core.Model;

/// <summary>
/// Everything Kvasir knows about one feature. Stored as <c>session.json</c>, the single source of
/// truth; <c>brief.md</c> is regenerated from it and never read back.
/// </summary>
public sealed class FeatureSession
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>
    /// The schema of a feature that was opened from a Kvasir file. It is higher so that a Kvasir
    /// from before received briefs refuses the feature, and cannot open it with its locks off.
    /// </summary>
    public const int ReceivedSchemaVersion = 3;

    /// <summary>
    /// The schema of a feature that holds an attempt to update a page. A Kvasir from before page
    /// updates would read such an attempt as a create and make a second page; it refuses this instead.
    /// </summary>
    public const int PageUpdateSchemaVersion = 4;

    /// <summary>
    /// The schema of a feature that holds an In numbers line, or a critic question whose Challenge Log
    /// row needs a topic the requester filed. A Kvasir from before either would fail on the section,
    /// or drop the topic and print the critic's own question; it refuses this instead.
    /// </summary>
    public const int FiguresSchemaVersion = 5;

    /// <summary>The highest schema this version reads.</summary>
    public const int NewestSchemaVersion = FiguresSchemaVersion;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>The schema this feature is written with: the lowest one that holds everything it has.</summary>
    [JsonIgnore]
    public int SchemaToWrite =>
        Items?.Exists(i => i.Section == BriefSection.Figures) == true
        || Challenge?.Questions?.Exists(q => q.TopicNeeded == true) == true ? FiguresSchemaVersion
        : PublishAttempts?.Exists(a => a.IsUpdate) == true ? PageUpdateSchemaVersion
        : Received is null ? CurrentSchemaVersion
        : ReceivedSchemaVersion;

    public required string Id { get; init; }

    /// <summary>Folder name of the feature. Never changes after creation.</summary>
    public required string Slug { get; init; }

    public required string Title { get; set; }

    public Stage Stage { get; set; } = Stage.Idea;

    /// <summary>Incremented on every save; a save from an older revision is refused.</summary>
    public long Revision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// The date of the reference notes the feature reads, or last read while a line of it still
    /// cites one. Null for a feature that uses no notes.
    /// </summary>
    public string? NotesDate { get; set; }

    /// <summary>
    /// The language of the brief: its headings and every file and page made from it. "is" for
    /// Icelandic; nothing means English, so a feature from before there was a choice is English
    /// and is written back unchanged. It is chosen when the feature is created and kept.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// How the requester chose to share this brief in the Export step: the id of the place, such as
    /// the files or a page in a connected tool. Nothing until they choose, so a feature from before
    /// there was a choice is written back unchanged. Choosing sends nothing anywhere.
    /// </summary>
    public string? ShareAs { get; set; }

    /// <summary>The features folder this session was loaded from. Not saved; saves go back there.</summary>
    [JsonIgnore]
    public string? StoreLocation { get; set; }

    public List<ConversationTurn> Conversation { get; set; } = [];

    public List<Answer> Answers { get; set; } = [];

    public List<BriefItem> Items { get; set; } = [];

    /// <summary>
    /// What the feature was started from when it was imported, in words for the requester, such as
    /// a key and the name of the tool it came from. Null for an idea that started in Kvasir.
    /// </summary>
    public string? ImportedFrom { get; set; }

    /// <summary>
    /// Who checks the feature, when it was picked up from a feature that already existed (a link or
    /// pasted text). Null for an idea that started in Kvasir.
    /// </summary>
    public PickedUpRole? PickedUpBy { get; set; }

    /// <summary>Imported text (from an import, or from source documents) that lines may cite. Unreviewed.</summary>
    public List<Material> Materials { get; set; } = [];

    /// <summary>The requester's own context sources chosen for this feature, in the order shown to the model.</summary>
    public List<string> ContextSourceIds { get; set; } = [];

    /// <summary>
    /// The reference notes this feature's lines cite, each as it read when it was first cited. Kept
    /// with the feature so a line still shows what it rests on after the notes change or go away.
    /// Nothing checks them against the notes again. Not set for a feature that cites none.
    /// </summary>
    public List<CitedNote>? CitedNotes { get; set; }

    /// <summary>The interviewer said the basics are covered and offered the Gaps stage.</summary>
    public bool ReadyForGaps { get; set; }

    public GapsState Gaps { get; set; } = new();

    public ChallengeState Challenge { get; set; } = new();

    public List<PublishAttempt> PublishAttempts { get; set; } = [];

    /// <summary>
    /// The times the brief was handed on as a file, one per module that offers it: the latest for
    /// each. Not set for a feature that was never handed over.
    /// </summary>
    public List<Handover>? Handovers { get; set; }

    /// <summary>
    /// The Kvasir file this feature was opened from: who sent it and how the receiver took it. Not
    /// set for a feature that started here.
    /// </summary>
    public Received? Received { get; set; }

    /// <summary>
    /// The developer's part: the conversation in which a developer who received the brief plans from
    /// it. Null until they open the Plan step. Its lines are ordinary items in the plan sections.
    /// </summary>
    public PlanState? Plan { get; set; }

    /// <summary>
    /// The design the developers wrote from the brief, as they gave it back. Kept apart from the brief
    /// and its materials: it is shown to the requester and read by the design reader on their press,
    /// and to nothing else. No line cites it and no output holds it. Null until someone adds one.
    /// </summary>
    public ReturnedDesign? Design { get; set; }

    /// <summary>True when the feature may have a developer's part: it came from someone else as a Kvasir file.</summary>
    [JsonIgnore]
    public bool CanPlan => Received is not null;

    /// <summary>True while a received brief is taken as it is: its lines cannot be changed.</summary>
    [JsonIgnore]
    public bool IsAcceptedAsReceived => Received is { Mode: ReceivedMode.Accepted };

    /// <summary>
    /// True for a line that came in a Kvasir file and was accepted as it is. Such a line cannot be
    /// edited, removed or replaced until the receiver chooses to go through the brief again. The
    /// link to the feature in another tool is not locked: it says where a copy lives, and the
    /// receiver's copy may live somewhere else.
    /// </summary>
    public bool IsLocked(BriefItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return IsAcceptedAsReceived
               && item.Origin == ItemOrigin.Import
               && item is not { Section: BriefSection.Header, Field: HeaderField.FeatureLink };
    }

    /// <summary>
    /// Everything in the file that this version has no name for: values a module keeps with the
    /// feature, and values an earlier version wrote. They are kept and written back as they are.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? More { get; set; }

    /// <summary>A text value a module keeps with the feature, or null.</summary>
    public string? Extra(string name) =>
        More is not null && More.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// Keeps a text value with the feature for a module. The name must not be one of the feature's
    /// own values: a module can add to a feature, never change what Kvasir itself keeps.
    /// </summary>
    public void SetExtra(string name, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(value);
        if (IsOwnName(name))
        {
            throw new ArgumentException($"'{name}' is one of the feature's own values.", nameof(name));
        }

        (More ??= [])[name] = JsonSerializer.SerializeToElement(value);
    }

    /// <summary>True when the name is one the feature itself is stored under. Stored names are read without regard to case.</summary>
    public static bool IsOwnName(string name) => OwnNames.Contains(name);

    private static readonly HashSet<string> OwnNames = new(
        typeof(FeatureSession).GetProperties().Select(p => p.Name),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>True when the feature holds text that came in with an import.</summary>
    [JsonIgnore]
    public bool HasImportedText => Materials.Exists(m => m.IsImported);

    /// <summary>
    /// The drawings Kvasir suggested for this feature, in every state. Null when there is none, so
    /// a feature without drawings is stored as it always was.
    /// </summary>
    public List<Drawing>? Drawings { get; set; }

    public Drawing? FindDrawing(string id) => Drawings?.Find(d => d.Id == id);

    /// <summary>The id for a new drawing: one above the highest in use.</summary>
    public string NextDrawingId()
    {
        var highest = 0;
        foreach (var drawing in Drawings ?? [])
        {
            if (DrawingRules.TryNumber(drawing.Id, out var number) && number > highest)
            {
                highest = number;
            }
        }

        string id;
        do
        {
            id = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"D{++highest}");
        }
        while (Drawings?.Exists(d => string.Equals(d.Id, id, StringComparison.Ordinal)) == true);

        return id;
    }

    public BriefItem? FindItem(string id) => Items.Find(i => i.Id == id);

    public Answer? FindAnswer(string id) => Answers.Find(a => a.Id == id);

    public Material? FindMaterial(string id) => Materials.Find(m => m.Id == id);

    public CitedNote? FindCitedNote(string id) => CitedNotes?.Find(n => n.Id == id);

    /// <summary>True when a line that is still in play cites a reference note.</summary>
    [JsonIgnore]
    public bool CitesNotes =>
        Items.Exists(i => i.Status is ItemStatus.Suggested or ItemStatus.Confirmed && i.SourceIds.Exists(Context.ClaimText.IsId));

    public string NextMaterialId() => $"M{Materials.Count + 1}";

    /// <summary>The page this feature was published to, if a publish attempt succeeded.</summary>
    [JsonIgnore]
    public PublishAttempt? Published => PublishAttempts.LastOrDefault(a => a.State == PublishState.Succeeded);

    public IEnumerable<BriefItem> Confirmed(BriefSection section) =>
        Items.Where(i => i.Section == section && i.Status == ItemStatus.Confirmed);

    /// <summary>The confirmed value of a header field, if any.</summary>
    public string? Header(HeaderField field) =>
        Items.LastOrDefault(i => i.Section == BriefSection.Header && i.Field == field && i.Status == ItemStatus.Confirmed)?.Text;

    public string NextAnswerId() => $"A{Answers.Count + 1}";

    /// <summary>
    /// The id for a new line: one above the highest in use. Lines of a brief that was received keep
    /// the ids they had where they were written, so the numbers need not start at one or be whole.
    /// </summary>
    public string NextItemId()
    {
        var highest = Items.Count;
        foreach (var item in Items)
        {
            if (TryItemNumber(item.Id, out var number) && number > highest)
            {
                highest = number;
            }
        }

        // Whatever ids are in use, one that is taken is never handed out again: a line is found by its id.
        string id;
        do
        {
            id = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"B{++highest}");
        }
        while (Items.Exists(i => string.Equals(i.Id, id, StringComparison.Ordinal)));

        return id;
    }

    /// <summary>
    /// The number in a line's id. It reads every id this class can hand out, which is more than a
    /// file may carry as a key (<c>SentLine.IsKey</c>): ids made here go on above the highest key.
    /// </summary>
    private static bool TryItemNumber(string? id, out int number)
    {
        number = 0;
        return id is { Length: >= 2 and <= 10 }
            && id[0] == 'B'
            && int.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number);
    }
}

/// <summary>One message in the interview, as shown in the conversation panel.</summary>
public sealed class ConversationTurn
{
    public required TurnRole Role { get; init; }

    public required string Text { get; init; }

    /// <summary>For requester turns, the answer this turn recorded.</summary>
    public string? AnswerId { get; init; }

    /// <summary>For Kvasir's turns: how many lines and drawings the turn added as suggestions. Null for none.</summary>
    public int? NewLines { get; init; }

    /// <summary>
    /// For Kvasir's turns: the question it asks, which is the end of <see cref="Text"/>, so the screen
    /// can make it stand out. Null for a turn that asks nothing, and for turns saved before it was kept.
    /// </summary>
    public string? Question { get; init; }

    public DateTimeOffset At { get; init; }
}

/// <summary>A requester answer, kept verbatim. Answer ids are the sources brief lines cite.</summary>
public sealed class Answer
{
    public required string Id { get; init; }

    public required AnswerKind Kind { get; init; }

    /// <summary>The question it answered, as asked.</summary>
    public string? Question { get; init; }

    /// <summary>The requester's words, verbatim, in the language they used.</summary>
    public required string Text { get; init; }

    public Stage Stage { get; init; }

    public DateTimeOffset At { get; init; }

    /// <summary>
    /// Said or written in the Plan step, by the developer. It supports lines of the developer's
    /// part only, and no other step is shown it. Left out of the stored feature when false.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool InPlan { get; init; }
}

/// <summary>
/// One line of the brief. Its text has revisions; a confirmation applies to one exact revision,
/// and any edit makes it a new revision.
/// </summary>
public sealed class BriefItem
{
    public required string Id { get; init; }

    public required BriefSection Section { get; init; }

    /// <summary>Set for header items only.</summary>
    public HeaderField? Field { get; init; }

    public required string Text { get; set; }

    /// <summary>Answer ids, material ids or reference note ids this line rests on. Never empty.</summary>
    public List<string> SourceIds { get; set; } = [];

    public ItemStatus Status { get; set; } = ItemStatus.Suggested;

    public ItemOrigin Origin { get; set; } = ItemOrigin.AiSuggestion;

    public int Revision { get; set; } = 1;

    /// <summary>The revision the requester confirmed, or null.</summary>
    public int? ConfirmedRevision { get; set; }

    /// <summary>For an AI suggestion that would replace an existing line.</summary>
    public string? Replaces { get; set; }

    /// <summary>Open questions only: who might know, if the requester said.</summary>
    public string? WhoMightKnow { get; set; }

    /// <summary>Acceptance criteria only: the Tester lens result.</summary>
    public LensResult Tester { get; set; } = LensResult.NotRun;

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A fresh-eyes review result, valid only for the item revision it was made on.</summary>
public sealed record LensResult(LensState State, int ForRevision, string? Reason = null, bool KeptDespiteFlag = false)
{
    public static LensResult NotRun { get; } = new(LensState.NotRun, 0);

    public bool AppliesTo(BriefItem item) => State != LensState.NotRun && ForRevision == item.Revision;
}

/// <summary>A reference note as it read when a line of the feature first cited it.</summary>
public sealed class CitedNote
{
    public required string Id { get; init; }

    public string? Title { get; init; }

    /// <summary>The note's status then, such as <c>current</c> or <c>planned</c>.</summary>
    public required string Status { get; init; }

    public required string Text { get; init; }

    /// <summary>The source and document it stood in, for display.</summary>
    public string? Source { get; init; }

    public DateTimeOffset At { get; init; }
}
