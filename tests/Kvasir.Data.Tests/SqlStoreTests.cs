using System.Security.Cryptography;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Data.Tests;

/// <summary>
/// A throwaway database on the developer's LocalDB, created from the real migrations. Without
/// LocalDB (a build agent, another OS) the tests are skipped, not failed.
/// </summary>
public sealed class SqlDatabaseFixture : IAsyncLifetime
{
    private readonly string _database = "KvasirTests_" + Guid.NewGuid().ToString("N");

    public string? Unavailable { get; private set; }

    public string ConnectionString =>
        $"Server=(localdb)\\MSSQLLocalDB;Database={_database};Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=15";

    public IDbContextFactory<KvasirDbContext> Contexts { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Contexts = Services().GetRequiredService<IDbContextFactory<KvasirDbContext>>();
        try
        {
            await using var db = await Contexts.CreateDbContextAsync();
            await db.Database.MigrateAsync();
        }
        catch (Exception ex) when (ex is SqlException or PlatformNotSupportedException or InvalidOperationException)
        {
            Unavailable = $"LocalDB is not available here: {ex.Message}";
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Unavailable is not null)
        {
            return;
        }

        await using var db = await Contexts.CreateDbContextAsync();
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>A fresh set of services on the same database, as a second copy of the app would have.</summary>
    public ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddDbContextFactory<KvasirDbContext>(options => options.UseSqlServer(ConnectionString));
        services.AddDataProtection().SetApplicationName("Kvasir").PersistKeysToDbContext<KvasirDbContext>();
        return services.BuildServiceProvider();
    }
}

internal sealed class TestUser(string id) : IUserContext
{
    public bool IsHosted => true;

    public ValueTask<UserIdentity> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(new UserIdentity(id, id));
}

public sealed class SqlStoreTests(SqlDatabaseFixture database) : IClassFixture<SqlDatabaseFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Each test uses its own pair of users, so tests don't see each other's rows.
    private readonly string _alice = "alice-" + Guid.NewGuid().ToString("N");
    private readonly string _bob = "bob-" + Guid.NewGuid().ToString("N");

    private SqlFeatureStore Features(string user)
    {
        Assert.SkipWhen(database.Unavailable is not null, database.Unavailable ?? "");
        return new SqlFeatureStore(database.Contexts, new TestUser(user), TimeProvider.System);
    }

    private SqlContextSourceStore Sources(string user)
    {
        Assert.SkipWhen(database.Unavailable is not null, database.Unavailable ?? "");
        return new SqlContextSourceStore(database.Contexts, new TestUser(user), TimeProvider.System);
    }

    private SqlUserSettingsStore Settings(string user)
    {
        Assert.SkipWhen(database.Unavailable is not null, database.Unavailable ?? "");
        return new SqlUserSettingsStore(database.Contexts, new TestUser(user));
    }

    [Fact]
    public async Task A_feature_round_trips_for_its_owner()
    {
        var store = Features(_alice);
        var created = await store.CreateAsync("Piece data in registration", "2026-11-07", Ct);
        created.Answers.Add(new Answer { Id = "A1", Kind = AnswerKind.Answer, Text = "Operators type weights from paper." });
        created.ContextSourceIds = ["s1"];
        await store.SaveAsync(created, Ct);

        var loaded = await store.LoadAsync(created.Slug, Ct);

        loaded.ShouldNotBeNull();
        loaded.Title.ShouldBe("Piece data in registration");
        loaded.Revision.ShouldBe(1);
        loaded.Answers.Single().Text.ShouldBe("Operators type weights from paper.");
        (await store.ListAsync(Ct)).Single().Slug.ShouldBe(created.Slug);
        (await store.ListAsync(Ct)).Single().ContextSourceIds.ShouldBe(["s1"], "the board knows which context sources a feature reads");
    }

    [Fact]
    public async Task One_user_cannot_list_or_open_another_users_feature()
    {
        var created = await Features(_alice).CreateAsync("Secret plan", null, Ct);
        var bob = Features(_bob);

        (await bob.ListAsync(Ct)).ShouldBeEmpty();
        (await bob.LoadAsync(created.Slug, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task One_user_cannot_save_over_another_users_feature()
    {
        var alice = Features(_alice);
        var created = await alice.CreateAsync("Secret plan", null, Ct);
        var bob = Features(_bob);

        // As loaded by Alice: it carries her location, so Bob's store refuses it outright.
        created.Title = "Bob was here";
        await Should.ThrowAsync<InvalidOperationException>(() => bob.SaveAsync(created, Ct));

        // Even a forged session without a location finds no row of Bob's to write to.
        var forged = new FeatureSession { Id = created.Id, Slug = created.Slug, Title = "Bob was here", Revision = created.Revision };
        await Should.ThrowAsync<InvalidOperationException>(() => bob.SaveAsync(forged, Ct));

        (await alice.LoadAsync(created.Slug, Ct))!.Title.ShouldBe("Secret plan");
    }

    [Fact]
    public async Task Two_users_can_have_features_with_the_same_title()
    {
        var a = await Features(_alice).CreateAsync("Same title", null, Ct);
        var b = await Features(_bob).CreateAsync("Same title", null, Ct);

        b.Slug.ShouldBe(a.Slug);
        b.Id.ShouldNotBe(a.Id);
    }

    [Fact]
    public async Task A_save_from_a_stale_revision_is_refused_and_changes_nothing()
    {
        var store = Features(_alice);
        var created = await store.CreateAsync("Feature", null, Ct);
        var tabA = (await store.LoadAsync(created.Slug, Ct))!;
        var tabB = (await store.LoadAsync(created.Slug, Ct))!;
        tabA.Title = "From tab A";
        await store.SaveAsync(tabA, Ct);

        tabB.Title = "From tab B";
        await Should.ThrowAsync<StaleRevisionException>(() => store.SaveAsync(tabB, Ct));

        tabB.Revision.ShouldBe(0);
        (await store.LoadAsync(created.Slug, Ct))!.Title.ShouldBe("From tab A");
    }

    [Fact]
    public async Task Features_created_at_once_with_one_title_get_separate_names()
    {
        var store = Features(_alice);

        var created = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => store.CreateAsync("Same", null, Ct)));

        created.Select(c => c.Slug).Distinct().Count().ShouldBe(5);
    }

    [Fact]
    public async Task A_save_never_overwrites_a_different_feature_with_the_same_name()
    {
        var store = Features(_alice);
        var original = await store.CreateAsync("Feature", null, Ct);
        var impostor = new FeatureSession { Id = "someone-else", Slug = original.Slug, Title = "Other" };

        await Should.ThrowAsync<InvalidOperationException>(() => store.SaveAsync(impostor, Ct));

        (await store.LoadAsync(original.Slug, Ct))!.Id.ShouldBe(original.Id);
    }

    [Fact]
    public async Task Settings_are_kept_per_user()
    {
        var settings = new KvasirSettings();
        settings.Set("toolSite", "alice-site");
        settings.Set("toolEmail", "alice@example.com");
        await Settings(_alice).SaveAsync(settings, Ct);

        (await Settings(_alice).LoadAsync(Ct)).Get("toolSite").ShouldBe("alice-site");
        var bob = await Settings(_bob).LoadAsync(Ct);
        bob.Get("toolSite").ShouldBeNull();
        bob.Get("toolEmail").ShouldBeNull();
        bob.More.ShouldBeNull();
    }

    [Fact]
    public async Task Context_sources_and_their_documents_are_kept_per_user()
    {
        var alice = Sources(_alice);
        var source = new ContextSource { Id = Guid.NewGuid().ToString("N"), Name = "Label research", CreatedAt = DateTimeOffset.UtcNow };
        var key = source.NewDocumentKey();
        source.Documents.Add(new SourceDocumentInfo { Key = key, ItemId = "I1", Title = "Notes", Origin = "notes.txt" });
        await alice.SaveAsync(source, Ct);
        await alice.WriteDocumentAsync(source.Id, key, "Alice's private notes.", Ct);

        (await alice.ListAsync(Ct)).Single().Name.ShouldBe("Label research");
        (await alice.ReadDocumentAsync(source.Id, key, Ct)).ShouldBe("Alice's private notes.");

        var bob = Sources(_bob);
        (await bob.ListAsync(Ct)).ShouldBeEmpty();
        (await bob.GetAsync(source.Id, Ct)).ShouldBeNull();
        (await bob.ReadDocumentAsync(source.Id, key, Ct)).ShouldBeNull();

        // Bob deleting "that id" removes nothing of Alice's.
        await bob.DeleteAsync(source.Id, Ct);
        await bob.DeleteDocumentAsync(source.Id, key, Ct);
        (await alice.ReadDocumentAsync(source.Id, key, Ct)).ShouldBe("Alice's private notes.");

        await alice.DeleteAsync(source.Id, Ct);
        (await alice.ListAsync(Ct)).ShouldBeEmpty();
        (await alice.ReadDocumentAsync(source.Id, key, Ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("abc")]
    [InlineData("0123456789abcdef0123456789abcdef\n")]
    public async Task Ids_that_Kvasir_did_not_generate_are_never_looked_up(string id)
    {
        var store = Sources(_alice);

        (await store.GetAsync(id, Ct)).ShouldBeNull();
        (await store.ReadDocumentAsync(id, "D1", Ct)).ShouldBeNull();
        await Should.ThrowAsync<ArgumentException>(() => store.WriteDocumentAsync(id, "D1", "x", Ct));
    }

    [Fact]
    public async Task A_user_without_an_id_can_neither_read_nor_write()
    {
        Assert.SkipWhen(database.Unavailable is not null, database.Unavailable ?? "");
        var store = new SqlFeatureStore(database.Contexts, new TestUser(" "), TimeProvider.System);

        await Should.ThrowAsync<InvalidOperationException>(() => store.ListAsync(Ct));
        await Should.ThrowAsync<InvalidOperationException>(() => store.CreateAsync("x", null, Ct));
    }

    [Fact]
    public void A_secret_protected_by_one_copy_of_the_app_is_readable_by_another_and_only_for_the_same_user()
    {
        Assert.SkipWhen(database.Unavailable is not null, database.Unavailable ?? "");

        // Two service sets on one database stand for two copies of the app, or one copy before and after a restart.
        using var first = database.Services();
        using var second = database.Services();
        var secret = first.GetRequiredService<IDataProtectionProvider>().CreateProtector("Kvasir.Secrets.v1:alice").Protect("aha-key-123");

        secret.ShouldNotContain("aha-key-123");
        second.GetRequiredService<IDataProtectionProvider>().CreateProtector("Kvasir.Secrets.v1:alice").Unprotect(secret).ShouldBe("aha-key-123");
        Should.Throw<CryptographicException>(() =>
            second.GetRequiredService<IDataProtectionProvider>().CreateProtector("Kvasir.Secrets.v1:bob").Unprotect(secret));
    }
}
