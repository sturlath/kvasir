using System.Text.Json;
using Kvasir.Core.Context;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Microsoft.EntityFrameworkCore;

namespace Kvasir.Data;

/// <summary>The signed-in user's settings, in the database. No secrets.</summary>
public sealed class SqlUserSettingsStore(IDbContextFactory<KvasirDbContext> contexts, IUserContext user) : IUserSettingsStore
{
    public async Task<KvasirSettings> LoadAsync(CancellationToken cancellationToken)
    {
        var owner = Owners.Id(await user.GetAsync(cancellationToken).ConfigureAwait(false));
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db.UserSettings.AsNoTracking().SingleOrDefaultAsync(s => s.OwnerId == owner, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                return new KvasirSettings();
            }

            try
            {
                return JsonSerializer.Deserialize<KvasirSettings>(row.Json, SessionJson.Options) ?? new KvasirSettings();
            }
            catch (JsonException)
            {
                return new KvasirSettings();
            }
        }
    }

    public async Task SaveAsync(KvasirSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var owner = Owners.Id(await user.GetAsync(cancellationToken).ConfigureAwait(false));
        var json = JsonSerializer.Serialize(settings, SessionJson.Options);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db.UserSettings.SingleOrDefaultAsync(s => s.OwnerId == owner, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                db.UserSettings.Add(new UserSettingsRow { OwnerId = owner, Json = json });
            }
            else
            {
                row.Json = json;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>The signed-in user's context sources and their document text, in the database.</summary>
public sealed class SqlContextSourceStore(IDbContextFactory<KvasirDbContext> contexts, IUserContext user, TimeProvider clock) : IContextSourceStore
{
    public async Task<IReadOnlyList<ContextSource>> ListAsync(CancellationToken cancellationToken)
    {
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var rows = await db.ContextSources.AsNoTracking()
                .Where(s => s.OwnerId == owner)
                .OrderBy(s => s.Name)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            return [.. rows.Select(Read).OfType<ContextSource>()];
        }
    }

    public async Task<ContextSource?> GetAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (!FolderContextSourceStore.IsSourceId(sourceId))
        {
            return null;
        }

        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db.ContextSources.AsNoTracking()
                .SingleOrDefaultAsync(s => s.OwnerId == owner && s.SourceId == sourceId, cancellationToken).ConfigureAwait(false);
            return row is null ? null : Read(row);
        }
    }

    public async Task SaveAsync(ContextSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        RequireSourceId(source.Id);
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        source.UpdatedAt = clock.GetUtcNow();
        var json = JsonSerializer.Serialize(source, SessionJson.Options);
        var name = source.Name.Length > 100 ? source.Name[..100] : source.Name;

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db.ContextSources.SingleOrDefaultAsync(s => s.OwnerId == owner && s.SourceId == source.Id, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                db.ContextSources.Add(new ContextSourceRow { OwnerId = owner, SourceId = source.Id, Name = name, UpdatedAt = source.UpdatedAt, Json = json });
            }
            else
            {
                row.Name = name;
                row.UpdatedAt = source.UpdatedAt;
                row.Json = json;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task DeleteAsync(string sourceId, CancellationToken cancellationToken)
    {
        RequireSourceId(sourceId);
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            await db.ContextDocuments.Where(d => d.OwnerId == owner && d.SourceId == sourceId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await db.ContextSources.Where(s => s.OwnerId == owner && s.SourceId == sourceId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<string?> ReadDocumentAsync(string sourceId, string documentKey, CancellationToken cancellationToken)
    {
        if (!FolderContextSourceStore.IsSourceId(sourceId) || !FolderContextSourceStore.IsDocumentKey(documentKey))
        {
            return null;
        }

        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            return await db.ContextDocuments.AsNoTracking()
                .Where(d => d.OwnerId == owner && d.SourceId == sourceId && d.DocumentKey == documentKey)
                .Select(d => d.Text)
                .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task WriteDocumentAsync(string sourceId, string documentKey, string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        RequireSourceId(sourceId);
        RequireDocumentKey(documentKey);
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db.ContextDocuments
                .SingleOrDefaultAsync(d => d.OwnerId == owner && d.SourceId == sourceId && d.DocumentKey == documentKey, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                db.ContextDocuments.Add(new ContextDocumentRow { OwnerId = owner, SourceId = sourceId, DocumentKey = documentKey, Text = text });
            }
            else
            {
                row.Text = text;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task DeleteDocumentAsync(string sourceId, string documentKey, CancellationToken cancellationToken)
    {
        RequireSourceId(sourceId);
        RequireDocumentKey(documentKey);
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            await db.ContextDocuments
                .Where(d => d.OwnerId == owner && d.SourceId == sourceId && d.DocumentKey == documentKey)
                .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static ContextSource? Read(ContextSourceRow row)
    {
        try
        {
            var source = JsonSerializer.Deserialize<ContextSource>(row.Json, SessionJson.Options);
            if (source is null || !string.Equals(source.Id, row.SourceId, StringComparison.Ordinal))
            {
                return null;
            }

            source.Items ??= [];
            source.Documents ??= [];
            return source;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<string> OwnerAsync(CancellationToken cancellationToken) =>
        Owners.Id(await user.GetAsync(cancellationToken).ConfigureAwait(false));

    private static void RequireSourceId(string sourceId)
    {
        if (!FolderContextSourceStore.IsSourceId(sourceId))
        {
            throw new ArgumentException($"'{sourceId}' is not a source id.", nameof(sourceId));
        }
    }

    private static void RequireDocumentKey(string documentKey)
    {
        if (!FolderContextSourceStore.IsDocumentKey(documentKey))
        {
            throw new ArgumentException($"'{documentKey}' is not a document key.", nameof(documentKey));
        }
    }
}
