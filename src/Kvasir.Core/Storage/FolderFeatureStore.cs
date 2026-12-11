using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Drawings;
using Kvasir.Core.Settings;

namespace Kvasir.Core.Storage;

/// <summary>
/// One folder per feature under a root folder (default <c>Documents\Kvasir</c>):
/// <c>session.json</c> (source of truth), <c>brief.md</c> and the other brief files the user wants
/// (regenerated), <c>attachments\</c>. Writes are atomic (temp file, then replace) and serialized
/// per feature; a save from a stale revision is refused. One active writer per feature is the
/// supported mode.
/// </summary>
/// <param name="rootFolder">The features folder.</param>
/// <param name="clock">The time stamps of saves.</param>
/// <param name="files">The brief files Kvasir knows, besides <c>brief.md</c>.</param>
/// <param name="settings">The user's settings, read on every save, which say which files are on.</param>
public sealed class FolderFeatureStore(
    string rootFolder,
    TimeProvider clock,
    IReadOnlyList<IBriefFile>? files = null,
    Func<KvasirSettings>? settings = null) : IFeatureStore, IDisposable
{
    public const string SessionFileName = "session.json";
    public const string BriefFileName = BriefMarkdownRenderer.FileName;

    private readonly List<IBriefFile> _files = Checked(files);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _createGate = new(1, 1);

    public void Dispose()
    {
        _createGate.Dispose();
        foreach (var gate in _locks.Values)
        {
            gate.Dispose();
        }
    }

    public string Location => rootFolder;

    public async Task<IReadOnlyList<FeatureSummary>> ListAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(rootFolder))
        {
            return [];
        }

        var summaries = new List<FeatureSummary>();
        foreach (var folder in Directory.EnumerateDirectories(rootFolder))
        {
            var sessionPath = Path.Combine(folder, SessionFileName);
            if (!File.Exists(sessionPath))
            {
                continue;
            }

            var slug = Path.GetFileName(folder);
            var conflicts = HasConflictCopies(folder);
            try
            {
                var session = SessionJson.Deserialize(await File.ReadAllTextAsync(sessionPath, cancellationToken).ConfigureAwait(false));
                summaries.Add(new FeatureSummary(
                    slug,
                    session.Title,
                    session.Stage,
                    ReadinessEvaluator.Evaluate(session),
                    session.UpdatedAt,
                    session.Header(HeaderField.TargetRelease),
                    session.Header(HeaderField.Application),
                    conflicts,
                    PublishedUrl: session.Published?.PageUrl,
                    ContextSourceIds: [.. session.ContextSourceIds]));
            }
            catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException)
            {
                summaries.Add(new FeatureSummary(slug, slug, Stage.Idea, new Readiness(0, [], 0, []), DateTimeOffset.MinValue, null, null, conflicts, ex.Message));
            }
        }

        return [.. summaries.OrderByDescending(s => s.UpdatedAt)];
    }

    public async Task<FeatureSession> CreateAsync(string title, string? notesDate, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        // One creation at a time, so two tabs with the same title can't pick the same folder.
        await _createGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(rootFolder);

            var baseSlug = Slugify(title);
            var slug = baseSlug;
            for (var n = 2; Directory.Exists(Path.Combine(rootFolder, slug)); n++)
            {
                slug = $"{baseSlug}-{n.ToString(CultureInfo.InvariantCulture)}";
            }

            var folder = Path.Combine(rootFolder, slug);
            Directory.CreateDirectory(folder);
            Directory.CreateDirectory(Path.Combine(folder, "attachments"));

            var now = clock.GetUtcNow();
            var session = new FeatureSession
            {
                Id = Guid.NewGuid().ToString("N"),
                Slug = slug,
                Title = title.Trim(),
                CreatedAt = now,
                UpdatedAt = now,
                NotesDate = notesDate,
                Revision = 0,
                StoreLocation = rootFolder,
            };

            await WriteAsync(folder, session, cancellationToken).ConfigureAwait(false);
            return session;
        }
        finally
        {
            _createGate.Release();
        }
    }

    public async Task<FeatureSession?> LoadAsync(string slug, CancellationToken cancellationToken)
    {
        var path = Path.Combine(FolderOf(slug), SessionFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        var session = SessionJson.Deserialize(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
        session.StoreLocation = rootFolder;
        return session;
    }

    public async Task SaveAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.StoreLocation is { } location && !string.Equals(Path.GetFullPath(location), Path.GetFullPath(rootFolder), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Feature '{session.Slug}' belongs to the features folder '{location}', not '{rootFolder}'.");
        }

        var folder = FolderOf(session.Slug);
        var gate = _locks.GetOrAdd(session.Slug, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var path = Path.Combine(folder, SessionFileName);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Feature '{session.Slug}' is no longer in '{rootFolder}'. It may have been moved or deleted.", path);
            }

            var stored = SessionJson.Deserialize(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
            if (!string.Equals(stored.Id, session.Id, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Folder '{session.Slug}' now holds a different feature. Nothing was overwritten.");
            }

            if (stored.Revision != session.Revision)
            {
                throw new StaleRevisionException(session.Slug, session.Revision, stored.Revision);
            }

            var previousUpdate = session.UpdatedAt;
            session.Revision++;
            session.UpdatedAt = clock.GetUtcNow();
            try
            {
                await AtomicFile.WriteAsync(path, SessionJson.Serialize(session), CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
                session.Revision--;
                session.UpdatedAt = previousUpdate;
                throw;
            }

            // brief.md and the other brief files are derived; the session is already saved, so a
            // failure here leaves a stale file that the next save rewrites.
            await WriteBriefFilesAsync(folder, session, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task WriteAsync(string folder, FeatureSession session, CancellationToken cancellationToken)
    {
        await AtomicFile.WriteAsync(Path.Combine(folder, SessionFileName), SessionJson.Serialize(session), cancellationToken).ConfigureAwait(false);
        await WriteBriefFilesAsync(folder, session, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes brief.md and every other brief file that is on and applies to this brief. A file that is off, or that the brief has nothing for, is removed: Kvasir
    /// owns that name and rewrites the file on every save, so a copy left behind would only go stale.
    /// </summary>
    private async Task WriteBriefFilesAsync(string folder, FeatureSession session, CancellationToken cancellationToken)
    {
        var brief = ConfirmedBrief.From(session);
        await AtomicFile.WriteAsync(Path.Combine(folder, BriefFileName), BriefMarkdownRenderer.Render(brief), cancellationToken).ConfigureAwait(false);
        await WriteDrawingsAsync(folder, brief, cancellationToken).ConfigureAwait(false);
        if (_files.Count == 0)
        {
            return;
        }

        var current = settings?.Invoke() ?? new KvasirSettings();
        foreach (var file in _files)
        {
            var path = Path.Combine(folder, file.FileName);
            if (file.IsOn(current) && file.AppliesTo(brief))
            {
                await AtomicFile.WriteAsync(path, file.Build(brief).ToMarkdown(), cancellationToken).ConfigureAwait(false);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    /// Writes each accepted drawing as a picture in the feature's <c>drawings</c> folder, where
    /// brief.md links to it, and removes the pictures of drawings that no longer count. A name is
    /// built here from an id of the one fixed shape, so no file is written or removed outside that
    /// folder, and only files Kvasir would have written are removed.
    /// </summary>
    private static async Task WriteDrawingsAsync(string folder, ConfirmedBrief brief, CancellationToken cancellationToken)
    {
        var drawings = Path.Combine(folder, MarkdownDrawing.Folder);

        // A link in place of the folder would lead somewhere else: leave it alone.
        if (Directory.Exists(drawings) && new DirectoryInfo(drawings).Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return;
        }

        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var drawing in brief.Drawings.Select(d => d.Drawing).Where(d => DrawingRules.IsId(d.Id)))
        {
            Directory.CreateDirectory(drawings);
            var name = SvgDrawing.FileName(drawing);
            await AtomicFile.WriteAsync(Path.Combine(drawings, name), SvgDrawing.Render(drawing), cancellationToken).ConfigureAwait(false);
            kept.Add(name);
        }

        if (!Directory.Exists(drawings))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(drawings, "D*.svg"))
        {
            var name = Path.GetFileName(path);
            if (!kept.Contains(name) && DrawingRules.IsId(Path.GetFileNameWithoutExtension(name)))
            {
                File.Delete(path);
            }
        }

        if (!Directory.EnumerateFileSystemEntries(drawings).Any())
        {
            Directory.Delete(drawings);
        }
    }

    /// <summary>Takes brief.md out (it is always written) and refuses a name that is not a plain Markdown file name.</summary>
    private static List<IBriefFile> Checked(IReadOnlyList<IBriefFile>? files)
    {
        var checkedFiles = new List<IBriefFile>();
        foreach (var file in files ?? [])
        {
            if (!BriefFileNames.IsValid(file.FileName))
            {
                throw new ArgumentException($"'{file.FileName}' is not a file name Kvasir can write a brief file to.", nameof(files));
            }

            if (!string.Equals(file.FileName, BriefFileName, StringComparison.OrdinalIgnoreCase))
            {
                checkedFiles.Add(file);
            }
        }

        return checkedFiles;
    }

    private string FolderOf(string slug)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || slug.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{slug}' is not a feature folder name.", nameof(slug));
        }

        return Path.Combine(rootFolder, slug);
    }

    /// <summary>OneDrive and similar tools keep both copies on a conflict, e.g. "session-LAPTOP.json".</summary>
    private static bool HasConflictCopies(string folder) =>
        Directory.EnumerateFiles(folder, "session*.json")
            .Select(Path.GetFileName)
            .Any(name => !string.Equals(name, SessionFileName, StringComparison.OrdinalIgnoreCase));

    public static string Slugify(string title)
    {
        var sb = new StringBuilder();
        foreach (var ch in title.Trim().Normalize(NormalizationForm.FormD))
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
            else if (sb.Length > 0 && sb[^1] != '-')
            {
                sb.Append('-');
            }
        }

        var slug = sb.ToString().Trim('-');
        slug = slug
            .Replace("ð", "d", StringComparison.Ordinal)
            .Replace("þ", "th", StringComparison.Ordinal)
            .Replace("æ", "ae", StringComparison.Ordinal)
            .Replace("ø", "o", StringComparison.Ordinal);
        if (slug.Length > 60)
        {
            slug = slug[..60].TrimEnd('-');
        }

        return slug.Length == 0 ? "feature" : slug;
    }
}
