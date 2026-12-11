using System.Globalization;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Storage;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Kvasir.Data;

/// <summary>
/// Features in the database, one row per feature, keyed by the signed-in user. It keeps the folder
/// store's rules: every read and write is for the current user only, and a save succeeds only when
/// the stored revision is the one the caller loaded. That check and the write are one statement,
/// so it also holds with several copies of the app running.
/// </summary>
public sealed class SqlFeatureStore(IDbContextFactory<KvasirDbContext> contexts, IUserContext user, TimeProvider clock) : IFeatureStore
{
    private const int SqlDuplicateKey = 2627;
    private const int SqlDuplicateIndex = 2601;

    public string Location => "your Kvasir account";

    public async Task<IReadOnlyList<FeatureSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var rows = await db.Features.AsNoTracking()
                .Where(f => f.OwnerId == owner)
                .OrderByDescending(f => f.UpdatedAt)
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            var summaries = new List<FeatureSummary>(rows.Count);
            foreach (var row in rows)
            {
                try
                {
                    var session = SessionJson.Deserialize(row.Json);
                    summaries.Add(new FeatureSummary(
                        row.Slug,
                        session.Title,
                        session.Stage,
                        ReadinessEvaluator.Evaluate(session),
                        row.UpdatedAt,
                        session.Header(HeaderField.TargetRelease),
                        session.Header(HeaderField.Application),
                        HasConflictCopies: false,
                        PublishedUrl: session.Published?.PageUrl,
                        ContextSourceIds: [.. session.ContextSourceIds]));
                }
                catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
                {
                    summaries.Add(new FeatureSummary(row.Slug, row.Title, Stage.Idea, new Readiness(0, [], 0, []), row.UpdatedAt, null, null, false, ex.Message));
                }
            }

            return summaries;
        }
    }

    public async Task<FeatureSession> CreateAsync(string title, string? notesDate, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var baseSlug = FolderFeatureStore.Slugify(title);
        var now = clock.GetUtcNow();

        // The primary key (owner, slug) settles a race between two tabs: the loser takes the next name.
        for (var n = 1; n <= 200; n++)
        {
            var slug = n == 1 ? baseSlug : $"{baseSlug}-{n.ToString(CultureInfo.InvariantCulture)}";
            var session = new FeatureSession
            {
                Id = Guid.NewGuid().ToString("N"),
                Slug = slug,
                Title = title.Trim(),
                CreatedAt = now,
                UpdatedAt = now,
                NotesDate = notesDate,
                Revision = 0,
                StoreLocation = LocationOf(owner),
            };

            var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using (db.ConfigureAwait(false))
            {
                db.Features.Add(ToRow(owner, session));
                try
                {
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    return session;
                }
                catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: SqlDuplicateKey or SqlDuplicateIndex })
                {
                    // Taken; try the next name.
                }
            }
        }

        throw new InvalidOperationException($"Too many features are called '{title}'. Give this one another title.");
    }

    public async Task<FeatureSession?> LoadAsync(string slug, CancellationToken cancellationToken)
    {
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var row = await db.Features.AsNoTracking()
                .SingleOrDefaultAsync(f => f.OwnerId == owner && f.Slug == slug, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                return null;
            }

            var session = SessionJson.Deserialize(row.Json);
            session.StoreLocation = LocationOf(owner);
            return session;
        }
    }

    public async Task SaveAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var owner = await OwnerAsync(cancellationToken).ConfigureAwait(false);
        if (session.StoreLocation is { } location && !string.Equals(location, LocationOf(owner), StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Feature '{session.Slug}' belongs to another account. Nothing was saved.");
        }

        var expected = session.Revision;
        var previousUpdate = session.UpdatedAt;
        session.Revision = expected + 1;
        session.UpdatedAt = clock.GetUtcNow();
        var json = SessionJson.Serialize(session);
        var title = Shorten(session.Title, 300);
        var stage = (int)session.Stage;
        var updatedAt = session.UpdatedAt;
        var newRevision = session.Revision;
        var featureId = session.Id;
        var slug = session.Slug;

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            int changed;
            try
            {
                // One statement: the row is written only if it is still this user's feature at the revision that was loaded.
                changed = await db.Features
                    .Where(f => f.OwnerId == owner && f.Slug == slug && f.FeatureId == featureId && f.Revision == expected)
                    .ExecuteUpdateAsync(set => set
                        .SetProperty(f => f.Json, json)
                        .SetProperty(f => f.Revision, newRevision)
                        .SetProperty(f => f.Title, title)
                        .SetProperty(f => f.Stage, stage)
                        .SetProperty(f => f.UpdatedAt, updatedAt), cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                session.Revision = expected;
                session.UpdatedAt = previousUpdate;
                throw;
            }

            if (changed == 1)
            {
                return;
            }

            session.Revision = expected;
            session.UpdatedAt = previousUpdate;

            var stored = await db.Features.AsNoTracking()
                .Where(f => f.OwnerId == owner && f.Slug == slug)
                .Select(f => new { f.FeatureId, f.Revision })
                .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (stored is null)
            {
                throw new InvalidOperationException($"Feature '{slug}' no longer exists. It may have been deleted.");
            }

            if (!string.Equals(stored.FeatureId, featureId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"'{slug}' now holds a different feature. Nothing was overwritten.");
            }

            throw new StaleRevisionException(slug, expected, stored.Revision);
        }
    }

    private static FeatureRow ToRow(string owner, FeatureSession session) => new()
    {
        OwnerId = owner,
        Slug = session.Slug,
        FeatureId = session.Id,
        Title = Shorten(session.Title, 300),
        Stage = (int)session.Stage,
        Revision = session.Revision,
        UpdatedAt = session.UpdatedAt,
        Json = SessionJson.Serialize(session),
    };

    private async Task<string> OwnerAsync(CancellationToken cancellationToken) =>
        Owners.Id(await user.GetAsync(cancellationToken).ConfigureAwait(false));

    private static string LocationOf(string owner) => $"account:{owner}";

    private static string Shorten(string value, int max) => value.Length > max ? value[..max] : value;
}

/// <summary>The owner key of a user's rows.</summary>
internal static class Owners
{
    public static string Id(UserIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (string.IsNullOrWhiteSpace(identity.Id) || identity.Id.Length > KvasirDbContext.OwnerIdLength)
        {
            throw new InvalidOperationException("Kvasir doesn't know who is signed in, so it can't open or save anything.");
        }

        return identity.Id;
    }
}
