using System.Text.Json.Serialization;
using Kvasir.Core.Storage;

namespace Kvasir.Core.Context;

/// <summary>
/// What kind of thing a source item is. A kind is a name: files are built in, and a module that
/// can read links from a tool brings its own kinds.
/// </summary>
public static class SourceItemKinds
{
    /// <summary>A file the user uploaded.</summary>
    public const string File = "file";
}

/// <summary>
/// A named set of documents a user gathered as background for their features. Private to that
/// user. Kvasir keeps a text snapshot of each document; nothing is fetched during an interview.
/// </summary>
public sealed class ContextSource
{
    public required string Id { get; init; }

    public required string Name { get; set; }

    public string? Description { get; set; }

    /// <summary>
    /// True when the user said these documents are reference notes: reviewed text about how things
    /// are today. Only notes of such a source can be cited by id, and only they can support a
    /// technical note. Documents of any other source are unreviewed material.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsNotes { get; set; }

    /// <summary>True when a new feature starts with this source ticked.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseForNewFeatures { get; set; }

    public List<SourceItem> Items { get; set; } = [];

    /// <summary>The documents the items expanded to. Their text is stored separately.</summary>
    public List<SourceDocumentInfo> Documents { get; set; } = [];

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>When a feature last started with this source, or had it chosen. Null for a source no feature has used yet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? LastUsedAt { get; set; }

    /// <summary>Last number handed out for an item id or a document key; never reused.</summary>
    public int Counter { get; set; }

    public string NewItemId() => $"I{++Counter}";

    public string NewDocumentKey() => $"D{++Counter}";

    public SourceItem? FindItem(string itemId) => Items.Find(i => i.Id == itemId);

    /// <summary>
    /// The documents that are put in front of the model on every turn: those of a notes source
    /// whose item is marked to be read every time. Empty for a source that is not notes.
    /// </summary>
    public IEnumerable<SourceDocumentInfo> AlwaysReadDocuments() =>
        IsNotes ? Documents.Where(d => FindItem(d.ItemId) is { AlwaysRead: true }) : [];
}

/// <summary>What the user added: a link or a file.</summary>
public sealed class SourceItem
{
    public required string Id { get; init; }

    /// <summary><see cref="SourceItemKinds.File"/>, or a kind of the module that reads the link.</summary>
    [JsonConverter(typeof(SourceItemKindConverter))]
    public required string Kind { get; init; }

    /// <summary>What the kind needs to find the item again: an id in the tool it came from, or the file name.</summary>
    public required string Reference { get; init; }

    public required string Label { get; set; }

    /// <summary>The site the item was read from, for a kind that has sites. Not set for an item added before sites were kept.</summary>
    public string? Site { get; set; }

    /// <summary>A link to the item that a teammate can paste to add the same item. Not set for a file.</summary>
    public string? Link { get; set; }

    /// <summary>For an item of a notes source: its documents are read on every turn, so their notes can be cited.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AlwaysRead { get; set; }

    public DateTimeOffset AddedAt { get; init; }

    public DateTimeOffset? RefreshedAt { get; set; }

    /// <summary>Why the last refresh failed, in plain words.</summary>
    public string? LastError { get; set; }

    /// <summary>True when a tree had more pages than Kvasir reads.</summary>
    public bool Capped { get; set; }
}

/// <summary>One document of a source, without its text.</summary>
public sealed class SourceDocumentInfo
{
    /// <summary>Unique within the source, e.g. <c>D3</c>.</summary>
    public required string Key { get; init; }

    public required string ItemId { get; init; }

    public required string Title { get; set; }

    /// <summary>A link or file name, for display.</summary>
    public required string Origin { get; set; }

    public DateTimeOffset FetchedAt { get; set; }

    public int Chars { get; set; }

    public bool Truncated { get; set; }

    /// <summary>
    /// For a document of a notes source: the ids of the notes it defines, in order, an id twice
    /// when it is defined twice. Kept so the lists can say what a document holds without reading
    /// it; what may be cited is always decided from the text itself.
    /// </summary>
    public List<string>? ClaimIds { get; set; }
}

/// <summary>Limits on what one user may keep, so one person can't fill the store or the prompt.</summary>
public static class ContextLimits
{
    public const int MaxSources = 100;
    public const int MaxDocumentsPerSource = 60;
    public const int MaxTreePages = 50;
    public const int MaxDocumentChars = 200_000;
    public const long MaxUploadBytes = 10 * 1024 * 1024;

    /// <summary>The most reference notes text one feature reads on every turn, over all its sources.</summary>
    public const int MaxAlwaysReadChars = 120_000;
}

/// <summary>One user's context sources. An implementation only ever sees its own user's data.</summary>
public interface IContextSourceStore
{
    Task<IReadOnlyList<ContextSource>> ListAsync(CancellationToken cancellationToken);

    Task<ContextSource?> GetAsync(string sourceId, CancellationToken cancellationToken);

    /// <summary>Creates or replaces the source's description (not its document text).</summary>
    Task SaveAsync(ContextSource source, CancellationToken cancellationToken);

    /// <summary>Deletes the source and its documents.</summary>
    Task DeleteAsync(string sourceId, CancellationToken cancellationToken);

    Task<string?> ReadDocumentAsync(string sourceId, string documentKey, CancellationToken cancellationToken);

    Task WriteDocumentAsync(string sourceId, string documentKey, string text, CancellationToken cancellationToken);

    Task DeleteDocumentAsync(string sourceId, string documentKey, CancellationToken cancellationToken);
}
