using System.Collections.Concurrent;
using Kvasir.Core.Context;
using Microsoft.AspNetCore.Components.Forms;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>One line of a shared source, as the user will see it before adding.</summary>
/// <param name="Text">The link or file name.</param>
/// <param name="CanAdd">True when Kvasir can add it now.</param>
/// <param name="Note">What it is, or why it can't be added, in plain words.</param>
public sealed record SharePreviewLine(string Text, bool CanAdd, string Note);

/// <summary>What a pasted source would add, shown before anything is created or read.</summary>
public sealed record SharePreview(SharedSource Source, IReadOnlyList<SharePreviewLine> Lines, IReadOnlyList<string> Unread);

/// <summary>A source as text to paste.</summary>
/// <param name="Text">The text, or null when the source is gone.</param>
/// <param name="LeftOut">Items Kvasir has no link for, so they are not in the text.</param>
/// <param name="Problem">Why there is no text, in plain words.</param>
public sealed record SharedText(string? Text, IReadOnlyList<string> LeftOut, string? Problem);

/// <summary>What happened to one uploaded file.</summary>
/// <param name="Name">The file's name.</param>
/// <param name="Problem">What went wrong, or null when the file was added.</param>
public sealed record UploadResult(string Name, string? Problem);

/// <summary>What adding a pasted source did.</summary>
/// <param name="Source">The new source, or null when it could not be created.</param>
/// <param name="Problems">What could not be added, one line each. The rest was added.</param>
/// <param name="FilesToUpload">Files the source had that were not in the text; they have to be uploaded.</param>
public sealed record ShareImport(ContextSource? Source, IReadOnlyList<string> Problems, IReadOnlyList<string> FilesToUpload);

/// <summary>
/// Adds, refreshes and removes a user's own context sources. A source is a set of text snapshots:
/// documents read through a tool the user connected, with their own access, and files they
/// uploaded. Nothing is fetched later during an interview. Every operation returns null when it
/// worked, or what went wrong in plain words.
/// </summary>
public sealed class ContextSourceService(
    IContextSourceStore store,
    IEnumerable<ILinkContextProvider> linkProviders,
    IUploadContextProvider uploads,
    TimeProvider clock)
{
    // Changes to one source run one at a time, across browser tabs: each change reads the source, hands
    // out document keys from its counter and writes it back, so two at once would reuse a key and one
    // document's text could end up under another's title. Keyed by source id only; holds no user data.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.Ordinal);

    private const string Gone = "That source no longer exists.";

    private static string Full =>
        T.Format("This source already has {0} documents, which is the most Kvasir keeps in one source.", ContextLimits.MaxDocumentsPerSource);

    private readonly IReadOnlyList<ILinkContextProvider> _linkProviders = [.. linkProviders];

    /// <summary>True when this copy of Kvasir has a tool that links can come from, connected or not.</summary>
    public bool HasLinkProviders => _linkProviders.Count > 0;

    /// <summary>The file types an upload may have, for the file picker.</summary>
    public string UploadAccept => uploads.Accept;

    public Task<IReadOnlyList<ContextSource>> ListAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);

    /// <summary>The tools the user connected that links can be added from.</summary>
    public async Task<IReadOnlyList<ILinkContextProvider>> AvailableLinkProvidersAsync(CancellationToken cancellationToken)
    {
        var available = new List<ILinkContextProvider>();
        foreach (var provider in _linkProviders)
        {
            if (await provider.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
            {
                available.Add(provider);
            }
        }

        return available;
    }

    /// <summary>One sentence under the link field: which links Kvasir can read, from the readers that are available.</summary>
    public static string LinkHint(IReadOnlyList<ILinkContextProvider> available)
    {
        ArgumentNullException.ThrowIfNull(available);
        var web = available.Any(p => p.Id == WebContextProvider.ProviderId);
        List<string> tools = [.. available.Where(p => p.Id != WebContextProvider.ProviderId).Select(p => p.Name)];
        var names = tools.Count <= 1 ? string.Concat(tools) : T.Format("{0} and {1}", string.Join(", ", tools[..^1]), tools[^1]);
        return (web, tools.Count) switch
        {
            (true, 0) => T["Kvasir reads public web pages (https links). A page that needs a sign-in can be saved and uploaded as a file."],
            (true, _) => T.Format("Kvasir reads public web pages (https links), and links from {0}.", names),
            _ => T.Format("Kvasir reads links from {0}.", names),
        };
    }

    /// <summary>The words for what an item is: "file", or what its tool calls it.</summary>
    public string KindName(SourceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Kind == SourceItemKinds.File ? T["File"] : ProviderOf(item)?.KindName(item.Kind) ?? T["Link"];
    }

    /// <summary>True when the item can be read again: it came through a tool that is here.</summary>
    public bool CanRefresh(SourceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return ProviderOf(item) is not null;
    }

    public Task<string?> RenameAsync(string sourceId, string? name, string? description, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => RenameCoreAsync(sourceId, name, description, cancellationToken), cancellationToken);

    /// <summary>Adds what a link points at: one document, or everything under it when the tool has that.</summary>
    public Task<string?> AddLinkAsync(string sourceId, string? link, bool withChildren, CancellationToken cancellationToken) =>
        AddLinkAsync(sourceId, link, withChildren, onlyIfUnreviewed: false, cancellationToken);

    /// <summary>
    /// Adds what a link points at. With <paramref name="onlyIfUnreviewed"/>, nothing is added when the
    /// source is reference notes by the time it is changed, so what is added never becomes citable
    /// without the user marking it.
    /// </summary>
    public Task<string?> AddLinkAsync(string sourceId, string? link, bool withChildren, bool onlyIfUnreviewed, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => AddLinkCoreAsync(sourceId, link, withChildren, null, onlyIfUnreviewed, cancellationToken), cancellationToken);

    /// <summary>Adds an uploaded file. Only its text is kept.</summary>
    public Task<string?> AddFileAsync(string sourceId, string fileName, Stream content, CancellationToken cancellationToken) =>
        AddFileAsync(sourceId, fileName, content, onlyIfUnreviewed: false, cancellationToken);

    /// <summary>Adds an uploaded file; with <paramref name="onlyIfUnreviewed"/>, not to a source that is reference notes.</summary>
    public Task<string?> AddFileAsync(string sourceId, string fileName, Stream content, bool onlyIfUnreviewed, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => AddFileCoreAsync(sourceId, fileName, content, onlyIfUnreviewed, cancellationToken), cancellationToken);

    /// <summary>What an add says when the source became reference notes before it could be changed.</summary>
    public const string NowReferenceNotes = "That source is marked as reference notes now, so Kvasir didn't add to it.";

    /// <summary>The most files one upload takes.</summary>
    public const int MaxFilesPerUpload = 10;

    /// <summary>
    /// Adds files the user picked, one after the other. Every file is tried, whatever happened to
    /// the one before; a file over the size limit is not read at all.
    /// </summary>
    /// <returns>Each file's name and what went wrong with it, or null when it was added.</returns>
    public Task<IReadOnlyList<UploadResult>> AddFilesAsync(string sourceId, IReadOnlyList<IBrowserFile> files, CancellationToken cancellationToken) =>
        AddFilesAsync(sourceId, files, onlyIfUnreviewed: false, cancellationToken);

    /// <summary>Adds files the user picked; with <paramref name="onlyIfUnreviewed"/>, not to a source that is reference notes.</summary>
    public async Task<IReadOnlyList<UploadResult>> AddFilesAsync(string sourceId, IReadOnlyList<IBrowserFile> files, bool onlyIfUnreviewed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        var results = new List<UploadResult>();
        foreach (var file in files.Take(MaxFilesPerUpload))
        {
            if (file.Size > ContextLimits.MaxUploadBytes)
            {
                results.Add(new(file.Name, T.Format("{0} is larger than 10 MB, so Kvasir didn't read it.", file.Name)));
                continue;
            }

            try
            {
                var stream = file.OpenReadStream(ContextLimits.MaxUploadBytes, cancellationToken);
                await using (stream.ConfigureAwait(false))
                {
                    results.Add(new(file.Name, await AddFileAsync(sourceId, file.Name, stream, onlyIfUnreviewed, cancellationToken).ConfigureAwait(false)));
                }
            }
            catch (IOException ex)
            {
                results.Add(new(file.Name, T.Format("{0} couldn't be uploaded: {1}", file.Name, ex.Message)));
            }
        }

        return results;
    }

    /// <summary>Notes that a feature now uses these sources, so they are listed first next time.</summary>
    public async Task MarkUsedAsync(IEnumerable<string> sourceIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceIds);
        var now = clock.GetUtcNow();
        foreach (var id in sourceIds.Distinct(StringComparer.Ordinal))
        {
            // A source deleted in the meantime is simply skipped.
            await OneAtATimeAsync(id, () => ChangeAsync(id, source =>
            {
                source.LastUsedAt = now;
                return null;
            }, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The user's sources in the order a feature picks from them: most recently used first, then by name.</summary>
    public async Task<IReadOnlyList<ContextSource>> ForPickingAsync(CancellationToken cancellationToken) =>
        [.. (await store.ListAsync(cancellationToken).ConfigureAwait(false))
            .OrderByDescending(s => s.LastUsedAt ?? DateTimeOffset.MinValue)
            .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Reads every linked item of the source again. Uploaded files stay as they are.</summary>
    public Task<string?> RefreshAsync(string sourceId, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => RefreshCoreAsync(sourceId, cancellationToken), cancellationToken);

    public Task<string?> RemoveItemAsync(string sourceId, string itemId, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => RemoveItemCoreAsync(sourceId, itemId, cancellationToken), cancellationToken);

    /// <summary>
    /// Says whether the source's documents are reference notes. Turning it on reads the documents
    /// once to list the notes with ids, and marks every item to be read on every turn.
    /// </summary>
    public Task<string?> SetNotesAsync(string sourceId, bool isNotes, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => SetNotesCoreAsync(sourceId, isNotes, cancellationToken), cancellationToken);

    /// <summary>For an item of a notes source: whether its documents are read on every turn.</summary>
    public Task<string?> SetAlwaysReadAsync(string sourceId, string itemId, bool alwaysRead, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => ChangeAsync(sourceId, source =>
        {
            if (source.FindItem(itemId) is not { } item)
            {
                return T["That item is no longer in this source."];
            }

            item.AlwaysRead = source.IsNotes && alwaysRead;
            return null;
        }, cancellationToken), cancellationToken);

    /// <summary>Whether a new feature starts with this source ticked.</summary>
    public Task<string?> SetUseForNewFeaturesAsync(string sourceId, bool use, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, () => ChangeAsync(sourceId, source =>
        {
            source.UseForNewFeatures = use;
            return null;
        }, cancellationToken), cancellationToken);

    /// <summary>The sources a new feature starts with, in the order they are listed.</summary>
    public async Task<IReadOnlyList<string>> DefaultSourceIdsAsync(CancellationToken cancellationToken) =>
        [.. (await store.ListAsync(cancellationToken).ConfigureAwait(false)).Where(s => s.UseForNewFeatures).Select(s => s.Id)];

    private static async Task<TResult> OneAtATimeAsync<TResult>(string sourceId, Func<Task<TResult>> change, CancellationToken cancellationToken)
    {
        var gate = Gates.GetOrAdd(sourceId ?? "", _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await change().ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task<(ContextSource? Source, string? Problem)> CreateAsync(string? name, string? description, CancellationToken cancellationToken) =>
        CreateAsync(name, description, isNotes: false, cancellationToken);

    private async Task<(ContextSource? Source, string? Problem)> CreateAsync(
        string? name, string? description, bool isNotes, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return (null, T["Give the source a name."]);
        }

        if ((await store.ListAsync(cancellationToken).ConfigureAwait(false)).Count >= ContextLimits.MaxSources)
        {
            return (null, T.Format("You already have {0} sources, which is the most Kvasir keeps. Delete one first.", ContextLimits.MaxSources));
        }

        var now = clock.GetUtcNow();
        var source = new ContextSource
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = Shorten(name, ShareText.MaxNameChars),
            Description = string.IsNullOrWhiteSpace(description) ? null : Shorten(description, ShareText.MaxDescriptionChars),
            IsNotes = isNotes,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await store.SaveAsync(source, cancellationToken).ConfigureAwait(false);
        return (source, null);
    }

    private async Task<string?> RenameCoreAsync(string sourceId, string? name, string? description, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return T["Give the source a name."];
        }

        return await ChangeAsync(sourceId, source =>
        {
            source.Name = Shorten(name, ShareText.MaxNameChars);
            source.Description = string.IsNullOrWhiteSpace(description) ? null : Shorten(description, ShareText.MaxDescriptionChars);
            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    public Task DeleteAsync(string sourceId, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, async () =>
        {
            await store.DeleteAsync(sourceId, cancellationToken).ConfigureAwait(false);
            return (string?)null;
        }, cancellationToken);

    /// <summary>
    /// Deletes the source only while nothing has been added to it. The check and the delete run
    /// under the source's gate, so an upload that finishes in between is never lost.
    /// </summary>
    public Task<bool> DeleteIfEmptyAsync(string sourceId, CancellationToken cancellationToken) =>
        OneAtATimeAsync(sourceId, async () =>
        {
            if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { Items.Count: 0 })
            {
                return false;
            }

            await store.DeleteAsync(sourceId, cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    private async Task<string?> ChangeAsync(string sourceId, Func<ContextSource, string?> change, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return Gone;
        }

        if (change(source) is { } problem)
        {
            return problem;
        }

        await store.SaveAsync(source, cancellationToken).ConfigureAwait(false);
        return null;
    }

    private async Task<string?> AddLinkCoreAsync(string sourceId, string? link, bool withChildren, bool? alwaysRead, bool onlyIfUnreviewed, CancellationToken cancellationToken)
    {
        var (provider, reading) = await ReadLinkAsync(link, withChildren, cancellationToken).ConfigureAwait(false);
        if (provider is null || reading.Target is not { } target)
        {
            return reading.Problem ?? NobodyReads;
        }

        if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return Gone;
        }

        if (onlyIfUnreviewed && source.IsNotes)
        {
            return NowReferenceNotes;
        }

        if (source.Items.Exists(i => i.Kind == target.Kind && i.Reference == target.Reference && (i.Site is null || i.Site == target.Site)))
        {
            return T["That is already in this source. Use Refresh to read it again."];
        }

        var item = new SourceItem
        {
            Id = source.NewItemId(),
            Kind = target.Kind,
            Reference = target.Reference,
            Label = target.Reference,
            Site = target.Site,
            Link = target.Link,
            AlwaysRead = source.IsNotes && (alwaysRead ?? true),
            AddedAt = clock.GetUtcNow(),
        };
        source.Items.Add(item);
        var problem = await FetchAsync(source, item, provider, cancellationToken).ConfigureAwait(false);
        if (problem is not null && !source.Documents.Exists(d => d.ItemId == item.Id))
        {
            // Nothing could be read, so the item isn't kept.
            source.Items.Remove(item);
        }

        await store.SaveAsync(source, cancellationToken).ConfigureAwait(false);
        return problem;
    }

    private const string NobodyReads =
        "Kvasir can't read that link. Paste the whole link from your browser, or upload the page as a file.";

    /// <summary>Asks each provider whether the link is its own. The first one that says so answers.</summary>
    private async Task<(ILinkContextProvider? Provider, LinkReading Reading)> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken)
    {
        foreach (var provider in _linkProviders)
        {
            var reading = await provider.ReadLinkAsync(link, withChildren && provider.ChildrenLabel is not null, cancellationToken).ConfigureAwait(false);
            if (reading.IsMine)
            {
                return (provider, reading);
            }
        }

        return (null, LinkReading.NotMine);
    }

    private async Task<string?> AddFileCoreAsync(string sourceId, string fileName, Stream content, bool onlyIfUnreviewed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return Gone;
        }

        if (onlyIfUnreviewed && source.IsNotes)
        {
            return NowReferenceNotes;
        }

        if (source.Documents.Count >= ContextLimits.MaxDocumentsPerSource)
        {
            return Full;
        }

        var name = Shorten(Path.GetFileName(fileName ?? "file"), 120);
        var read = await uploads.ReadAsync(name, content, ContextLimits.MaxUploadBytes, ContextLimits.MaxDocumentChars, cancellationToken).ConfigureAwait(false);
        if (read.Problem is not null || read.Documents.Count == 0)
        {
            return read.Problem ?? T.Format("Kvasir found no text in {0}.", name);
        }

        var now = clock.GetUtcNow();
        var item = new SourceItem
        {
            Id = source.NewItemId(),
            Kind = SourceItemKinds.File,
            Reference = name,
            Label = name,
            AlwaysRead = source.IsNotes,
            AddedAt = now,
            RefreshedAt = now,
        };
        source.Items.Add(item);
        await WriteDocumentAsync(source, item, read.Documents[0] with { Title = name, Origin = name }, now, cancellationToken).ConfigureAwait(false);
        await store.SaveAsync(source, cancellationToken).ConfigureAwait(false);
        return null;
    }

    private async Task<string?> RefreshCoreAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return Gone;
        }

        string? firstProblem = null;
        foreach (var item in source.Items.Where(i => i.Kind != SourceItemKinds.File).ToList())
        {
            // Every item is read, whatever happened to the one before; only the first problem is reported.
            var problem = ProviderOf(item) is { } provider
                ? await FetchAsync(source, item, provider, cancellationToken).ConfigureAwait(false)
                : Fail(item, T.Format("Kvasir can't read \"{0}\" again: the tool it came from is not available here.", item.Label));
            firstProblem ??= problem;
        }

        await store.SaveAsync(source, cancellationToken).ConfigureAwait(false);
        return firstProblem;
    }

    private async Task<string?> RemoveItemCoreAsync(string sourceId, string itemId, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return Gone;
        }

        await RemoveDocumentsAsync(source, itemId, cancellationToken).ConfigureAwait(false);
        source.Items.RemoveAll(i => i.Id == itemId);
        await store.SaveAsync(source, cancellationToken).ConfigureAwait(false);
        return null;
    }

    private async Task<string?> SetNotesCoreAsync(string sourceId, bool isNotes, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return Gone;
        }

        if (source.IsNotes == isNotes)
        {
            return null;
        }

        source.IsNotes = isNotes;
        foreach (var item in source.Items)
        {
            item.AlwaysRead = isNotes;
        }

        foreach (var document in source.Documents)
        {
            document.ClaimIds = isNotes
                ? ClaimIdsOf(await store.ReadDocumentAsync(source.Id, document.Key, cancellationToken).ConfigureAwait(false))
                : null;
        }

        await store.SaveAsync(source, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Reads one item through its provider and replaces its documents with what was read.</summary>
    private async Task<string?> FetchAsync(ContextSource source, SourceItem item, ILinkContextProvider provider, CancellationToken cancellationToken)
    {
        var room = ContextLimits.MaxDocumentsPerSource - source.Documents.Count(d => d.ItemId != item.Id);
        if (room <= 0)
        {
            return Fail(item, Full);
        }

        var outcome = await provider
            .FetchAsync(item, OriginsOf(source, item), room, ContextLimits.MaxDocumentChars, cancellationToken).ConfigureAwait(false);
        if (outcome.Problem is not null || outcome.Documents.Count == 0)
        {
            return Fail(item, outcome.Problem ?? T.Format("{0} has nothing there that you can open.", provider.Name));
        }

        // Only now, with the new text in hand, replace what was there.
        await RemoveDocumentsAsync(source, item.Id, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        foreach (var document in outcome.Documents.Take(room))
        {
            await WriteDocumentAsync(source, item, document, now, cancellationToken).ConfigureAwait(false);
        }

        item.Label = Shorten(outcome.Label ?? outcome.Documents[0].Title, 200);
        item.Capped = outcome.Capped || outcome.Documents.Count > room;
        item.Site ??= outcome.Site;
        item.Link ??= outcome.Link;
        item.RefreshedAt = now;
        item.LastError = null;
        return null;
    }

    private async Task WriteDocumentAsync(ContextSource source, SourceItem item, FetchedDocument fetched, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var cut = fetched.Text.Length > ContextLimits.MaxDocumentChars;
        var text = cut ? fetched.Text[..ContextLimits.MaxDocumentChars] : fetched.Text;
        var document = new SourceDocumentInfo
        {
            Key = source.NewDocumentKey(),
            ItemId = item.Id,
            Title = Shorten(fetched.Title, 200),
            Origin = fetched.Origin,
            FetchedAt = now,
            Chars = text.Length,
            Truncated = cut || fetched.Truncated,
            ClaimIds = source.IsNotes ? ClaimIdsOf(text) : null,
        };
        await store.WriteDocumentAsync(source.Id, document.Key, text, cancellationToken).ConfigureAwait(false);
        source.Documents.Add(document);
    }

    private async Task RemoveDocumentsAsync(ContextSource source, string itemId, CancellationToken cancellationToken)
    {
        foreach (var document in source.Documents.Where(d => d.ItemId == itemId).ToList())
        {
            await store.DeleteDocumentAsync(source.Id, document.Key, cancellationToken).ConfigureAwait(false);
            source.Documents.Remove(document);
        }
    }

    // ---- Sharing

    /// <summary>
    /// The source as text a teammate can paste: its name, what it is about and its links. Uploaded
    /// files are listed by name only. Holds no document text and no key.
    /// </summary>
    public async Task<SharedText> ShareTextAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (await store.GetAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } source)
        {
            return new SharedText(null, [], Gone);
        }

        var links = new List<SharedLink>();
        var files = new List<SharedFile>();
        var leftOut = new List<string>();
        foreach (var item in source.Items)
        {
            if (item.Kind == SourceItemKinds.File)
            {
                files.Add(new SharedFile(item.Reference, item.AlwaysRead));
            }
            else if (ProviderOf(item) is { } provider && provider.ShareLink(item, OriginsOf(source, item)) is { } link)
            {
                links.Add(new SharedLink(link, provider.WithChildren(item), item.AlwaysRead));
            }
            else
            {
                leftOut.Add(item.Label);
            }
        }

        return new SharedText(ShareText.Write(new SharedSource(source.Name, source.Description, source.IsNotes, links, files)), leftOut, null);
    }

    /// <summary>Looks at pasted text and says what adding it would do. Creates and reads nothing.</summary>
    public async Task<(SharePreview? Preview, string? Problem)> PreviewAsync(string? text, CancellationToken cancellationToken)
    {
        if (!ShareText.TryRead(text, out var shared, out var unread))
        {
            return (null, T.Format("Kvasir can't find a source in that text. It should start with \"{0}\" and the name of the source.", ShareText.NamePrefix));
        }

        var lines = new List<SharePreviewLine>();
        foreach (var link in shared.Links)
        {
            var (provider, reading) = await ReadLinkAsync(link.Link, link.WithChildren, cancellationToken).ConfigureAwait(false);
            lines.Add(provider is not null && reading.Target is { } target
                ? new SharePreviewLine(link.Link, true, shared.IsNotes && link.AlwaysRead ? T.Format("{0}, read on every turn", provider.KindName(target.Kind)) : provider.KindName(target.Kind))
                : new SharePreviewLine(link.Link, false, reading.Problem ?? NobodyReads));
        }

        foreach (var file in shared.Files)
        {
            lines.Add(new SharePreviewLine(file.Name, false, T["A file. Ask your teammate for it and upload it to the source afterwards."]));
        }

        return (new SharePreview(shared, lines, unread), null);
    }

    /// <summary>
    /// Creates a source from pasted text and reads its links with the user's own access. A link
    /// that fails is reported and the rest are still added.
    /// </summary>
    public async Task<ShareImport> ImportAsync(string? text, CancellationToken cancellationToken)
    {
        if (!ShareText.TryRead(text, out var shared, out _))
        {
            return new ShareImport(null, [T["Kvasir can't find a source in that text."]], []);
        }

        var (created, problem) = await CreateAsync(shared.Name, shared.Description, shared.IsNotes, cancellationToken).ConfigureAwait(false);
        if (created is null)
        {
            return new ShareImport(null, [problem ?? T["Kvasir couldn't create the source."]], []);
        }

        var problems = new List<string>();
        foreach (var link in shared.Links)
        {
            var failed = await OneAtATimeAsync(
                created.Id,
                () => AddLinkCoreAsync(created.Id, link.Link, link.WithChildren, link.AlwaysRead, onlyIfUnreviewed: false, cancellationToken),
                cancellationToken).ConfigureAwait(false);
            if (failed is not null)
            {
                problems.Add($"{link.Link}: {T.Message(failed)}");
            }
        }

        var source = await store.GetAsync(created.Id, cancellationToken).ConfigureAwait(false) ?? created;
        return new ShareImport(source, problems, [.. shared.Files.Select(f => f.Name)]);
    }

    // ---- Helpers

    private ILinkContextProvider? ProviderOf(SourceItem item) => _linkProviders.FirstOrDefault(p => p.Owns(item.Kind));

    private static List<string> OriginsOf(ContextSource source, SourceItem item) =>
        [.. source.Documents.Where(d => d.ItemId == item.Id).Select(d => d.Origin)];

    private static List<string>? ClaimIdsOf(string? text) =>
        ClaimText.Parse(text) is { Count: > 0 } notes ? [.. notes.Select(n => n.Id)] : null;

    private static string Fail(SourceItem item, string problem)
    {
        item.LastError = problem;
        return problem;
    }

    private static string Shorten(string value, int max)
    {
        var trimmed = value.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
