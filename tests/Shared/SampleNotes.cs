using Kvasir.Core.Context;

namespace Kvasir.TestSupport;

/// <summary>
/// The made-up reference notes in <c>docs/examples/notes</c> (a parcel-locker platform), copied next
/// to the test binaries. Tests use them wherever a feature needs notes with ids, so no test rests on
/// anyone's real notes.
/// </summary>
internal static class SampleNotes
{
    public const string SourceName = "Parcel lockers";

    /// <summary>A note in the overview with the status "current".</summary>
    public const string Current = "OV-001";

    /// <summary>A note in the overview with the status "planned".</summary>
    public const string Planned = "OV-008";

    /// <summary>An id that is in none of the sample files.</summary>
    public const string Unknown = "OV-999";

    public static IReadOnlyList<string> Files { get; } = ["overview.md", "glossary.md", "integrations.md"];

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "sample-notes");

    public static string Read(string file) => File.ReadAllText(Path.Combine(Folder, file));

    /// <summary>
    /// Adds the sample notes to a store as one reference-notes source, one uploaded file per document,
    /// the way a user who uploaded the three files and ticked "Use as reference notes" would have it.
    /// </summary>
    /// <param name="alwaysRead">False for notes that are only looked up, which no line can cite.</param>
    public static Task<ContextSource> AddAsync(
        IContextSourceStore store, DateTimeOffset now, CancellationToken cancellationToken, bool alwaysRead = true) =>
        AddAsync(store, SourceName, [.. Files.Select(f => (f, Read(f)))], now, cancellationToken, alwaysRead);

    /// <summary>Adds a reference-notes source with the given documents.</summary>
    public static async Task<ContextSource> AddAsync(
        IContextSourceStore store,
        string name,
        IReadOnlyList<(string Title, string Text)> documents,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        bool alwaysRead = true,
        bool isNotes = true)
    {
        var source = new ContextSource
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            IsNotes = isNotes,
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var (title, text) in documents)
        {
            var item = new SourceItem
            {
                Id = source.NewItemId(),
                Kind = SourceItemKinds.File,
                Reference = title,
                Label = title,
                AlwaysRead = isNotes && alwaysRead,
                AddedAt = now,
            };
            source.Items.Add(item);
            var key = source.NewDocumentKey();
            source.Documents.Add(new SourceDocumentInfo
            {
                Key = key,
                ItemId = item.Id,
                Title = title,
                Origin = title,
                FetchedAt = now,
                Chars = text.Length,
                ClaimIds = isNotes ? [.. ClaimText.Parse(text).Select(c => c.Id)] : null,
            });
            await store.WriteDocumentAsync(source.Id, key, text, cancellationToken);
        }

        await store.SaveAsync(source, cancellationToken);
        return source;
    }
}

/// <summary>One user's context sources, kept in memory.</summary>
internal sealed class MemorySourceStore : IContextSourceStore
{
    private readonly Dictionary<string, ContextSource> _sources = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Source, string Key), string> _documents = [];

    public Task<IReadOnlyList<ContextSource>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ContextSource>>([.. _sources.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)]);

    public Task<ContextSource?> GetAsync(string sourceId, CancellationToken cancellationToken) =>
        Task.FromResult(_sources.GetValueOrDefault(sourceId));

    public Task SaveAsync(ContextSource source, CancellationToken cancellationToken)
    {
        _sources[source.Id] = source;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string sourceId, CancellationToken cancellationToken)
    {
        _sources.Remove(sourceId);
        foreach (var key in _documents.Keys.Where(k => k.Source == sourceId).ToList())
        {
            _documents.Remove(key);
        }

        return Task.CompletedTask;
    }

    public Task<string?> ReadDocumentAsync(string sourceId, string documentKey, CancellationToken cancellationToken) =>
        Task.FromResult(_documents.GetValueOrDefault((sourceId, documentKey)));

    public Task WriteDocumentAsync(string sourceId, string documentKey, string text, CancellationToken cancellationToken)
    {
        _documents[(sourceId, documentKey)] = text;
        return Task.CompletedTask;
    }

    public Task DeleteDocumentAsync(string sourceId, string documentKey, CancellationToken cancellationToken)
    {
        _documents.Remove((sourceId, documentKey));
        return Task.CompletedTask;
    }
}

/// <summary>Builds what a run has to go on, for tests that check a reply without running an engine.</summary>
internal static class TestContexts
{
    /// <summary>The context of a feature that reads the sample notes on every turn.</summary>
    public static async Task<FeatureContext> WithSampleNotesAsync(CancellationToken cancellationToken)
    {
        var store = new MemorySourceStore();
        var source = await SampleNotes.AddAsync(store, DateTimeOffset.UnixEpoch.AddDays(20_000), cancellationToken);
        return await new FeatureContextLoader(store).LoadAsync([source.Id], cancellationToken);
    }

    /// <summary>The context of a feature whose notes are the given documents, read on every turn.</summary>
    public static async Task<FeatureContext> WithNotesAsync(CancellationToken cancellationToken, params (string Title, string Text)[] documents)
    {
        var store = new MemorySourceStore();
        var source = await SampleNotes.AddAsync(store, "Notes", documents, DateTimeOffset.UnixEpoch.AddDays(20_000), cancellationToken);
        return await new FeatureContextLoader(store).LoadAsync([source.Id], cancellationToken);
    }
}
