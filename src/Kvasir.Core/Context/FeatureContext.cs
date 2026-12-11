using System.Globalization;
using System.Text;
using Kvasir.Core.Model;

namespace Kvasir.Core.Context;

/// <summary>A context source chosen for a feature, with the label the model uses for it.</summary>
public sealed record SelectedSource(string Label, ContextSource Source);

/// <summary>A document the model may ask to read, by its key (<c>S1/D3</c>).</summary>
public sealed record LookupDocument(string Key, ContextSource Source, SourceDocumentInfo Document);

/// <summary>A note with an id that this run may cite, and where it stands.</summary>
public sealed record ReferenceNote(NoteClaim Claim, string SourceName, string DocumentTitle);

/// <summary>
/// What one run of the AI has to go on besides the conversation: the reference notes that are put
/// in front of it, the ids in them it may cite, and the documents it may look up. It is built once
/// per run from the sources chosen for the feature, so everything that checks a reply in that run
/// uses the same notes the model was shown.
/// </summary>
public sealed class FeatureContext
{
    private FeatureContext(
        IReadOnlyList<SelectedSource> sources,
        string notesText,
        IReadOnlyDictionary<string, ReferenceNote> notes,
        IReadOnlyList<string> duplicateIds,
        IReadOnlyList<string> leftOut,
        IReadOnlyList<LookupDocument> lookupDocuments,
        string? notesDate)
    {
        Sources = sources;
        NotesText = notesText;
        Notes = notes;
        DuplicateIds = duplicateIds;
        LeftOut = leftOut;
        LookupDocuments = lookupDocuments;
        NotesDate = notesDate;
    }

    /// <summary>A feature with no sources at all.</summary>
    public static FeatureContext None { get; } = new([], string.Empty, new Dictionary<string, ReferenceNote>(), [], [], [], null);

    /// <summary>The sources chosen for the feature that still exist, labelled S1, S2… by their place in the feature's list.</summary>
    public IReadOnlyList<SelectedSource> Sources { get; }

    /// <summary>The reference notes read on every turn, each document under its own heading. Empty when there are none.</summary>
    public string NotesText { get; }

    /// <summary>The notes that may be cited: every id that is defined exactly once in <see cref="NotesText"/>.</summary>
    public IReadOnlyDictionary<string, ReferenceNote> Notes { get; }

    /// <summary>Ids defined more than once in the notes. Nobody can tell which note is meant, so none of them can be cited.</summary>
    public IReadOnlyList<string> DuplicateIds { get; }

    /// <summary>Notes documents that did not fit in what is read on every turn. They can only be looked up.</summary>
    public IReadOnlyList<string> LeftOut { get; }

    /// <summary>The documents the model may ask for: every chosen document that is not already in <see cref="NotesText"/>.</summary>
    public IReadOnlyList<LookupDocument> LookupDocuments { get; }

    /// <summary>The day the newest of the notes was read into Kvasir (<c>yyyy-MM-dd</c>), or null without notes.</summary>
    public string? NotesDate { get; }

    public bool HasNotes => NotesText.Length > 0;

    /// <summary>True when there is at least one note a line could cite.</summary>
    public bool HasClaims => Notes.Count > 0;

    /// <summary>
    /// True when the id is a note this run may cite. Only notes whose text was in front of the model
    /// in this run count: an id from anywhere else is not a source.
    /// </summary>
    public bool CanCite(string? id) => id is not null && Notes.ContainsKey(id);

    /// <summary>
    /// Records on the feature which notes it reads now: the notes date while it reads notes, and no
    /// date once it reads none and cites none.
    /// </summary>
    public void StampOn(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (HasNotes)
        {
            session.NotesDate = NotesDate;
        }
        else if (!session.CitesNotes)
        {
            session.NotesDate = null;
        }
    }

    /// <summary>
    /// Keeps each newly cited note with the feature, as it read when it was first cited, so the
    /// feature can still show what a line rests on after the notes change or go away.
    /// </summary>
    public void Remember(FeatureSession session, IEnumerable<string> citedIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(citedIds);
        foreach (var id in citedIds)
        {
            if (!Notes.TryGetValue(id, out var note) || session.FindCitedNote(id) is not null)
            {
                continue;
            }

            (session.CitedNotes ??= []).Add(new CitedNote
            {
                Id = id,
                Title = note.Claim.Title,
                Status = note.Claim.Status,
                Text = note.Claim.Text,
                Source = $"{note.SourceName}: {note.DocumentTitle}",
                At = now,
            });
        }
    }

    internal static async Task<FeatureContext> BuildAsync(
        IContextSourceStore store, IReadOnlyList<string> sourceIds, CancellationToken cancellationToken)
    {
        var selected = new List<SelectedSource>();
        for (var i = 0; i < sourceIds.Count; i++)
        {
            // The store only knows the current user's sources, so an id from anywhere else finds nothing.
            if (await store.GetAsync(sourceIds[i], cancellationToken).ConfigureAwait(false) is { } source
                && !selected.Exists(s => s.Source.Id == source.Id))
            {
                selected.Add(new SelectedSource($"S{(i + 1).ToString(CultureInfo.InvariantCulture)}", source));
            }
        }

        if (selected.Count == 0)
        {
            return None;
        }

        var text = new StringBuilder();
        var found = new List<ReferenceNote>();
        var leftOut = new List<string>();
        var lookups = new List<LookupDocument>();
        DateTimeOffset? newest = null;
        var used = 0;
        foreach (var (label, source) in selected)
        {
            var always = source.AlwaysReadDocuments().Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var document in source.Documents)
            {
                string? body = null;
                if (always.Contains(document.Key))
                {
                    // A whole document goes in or stays out: half a note would be worse than none.
                    if (used + document.Chars > ContextLimits.MaxAlwaysReadChars)
                    {
                        leftOut.Add($"{source.Name}: {document.Title}");
                    }
                    else
                    {
                        body = await store.ReadDocumentAsync(source.Id, document.Key, cancellationToken).ConfigureAwait(false);
                        if (body is not null && used + body.Length > ContextLimits.MaxAlwaysReadChars)
                        {
                            leftOut.Add($"{source.Name}: {document.Title}");
                            body = null;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(body))
                {
                    lookups.Add(new LookupDocument($"{label}/{document.Key}", source, document));
                    continue;
                }

                used += body.Length;
                text.Append("<<< notes: ").Append(OneLine(source.Name)).Append(" · ").Append(OneLine(document.Title)).AppendLine(" >>>");
                text.AppendLine(body).AppendLine();
                found.AddRange(ClaimText.Parse(body).Select(claim => new ReferenceNote(claim, source.Name, document.Title)));
                newest = newest is null || document.FetchedAt > newest ? document.FetchedAt : newest;
            }
        }

        var byId = found.GroupBy(n => n.Claim.Id, StringComparer.Ordinal).ToList();
        return new FeatureContext(
            selected,
            text.ToString().TrimEnd(),
            byId.Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal),
            [.. byId.Where(g => g.Count() > 1).Select(g => g.Key).Order(StringComparer.Ordinal)],
            leftOut,
            lookups,
            newest?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static string OneLine(string value) => value.ReplaceLineEndings(" ").Replace(">>>", "> > >", StringComparison.Ordinal).Trim();
}

/// <summary>Builds the <see cref="FeatureContext"/> of a feature from the current user's own sources.</summary>
public sealed class FeatureContextLoader(IContextSourceStore sources)
{
    public Task<FeatureContext> LoadAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        return FeatureContext.BuildAsync(sources, session.ContextSourceIds, cancellationToken);
    }

    /// <summary>The text of a document in a feature's list, as the store has it now; null when it is gone.</summary>
    public Task<string?> ReadDocumentAsync(LookupDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return sources.ReadDocumentAsync(document.Source.Id, document.Document.Key, cancellationToken);
    }

    /// <summary>The context a feature would have with these sources chosen.</summary>
    public Task<FeatureContext> LoadAsync(IReadOnlyList<string> sourceIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceIds);
        return FeatureContext.BuildAsync(sources, sourceIds, cancellationToken);
    }
}
