using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class FolderFeatureStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(TestData.Start);
    private readonly FolderFeatureStore _store;

    public FolderFeatureStoreTests() => _store = new FolderFeatureStore(_root, _clock);

    public void Dispose()
    {
        _store.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task A_created_feature_round_trips_through_session_json()
    {
        var created = await _store.CreateAsync("Piece data in registration", "2026-11-07", TestContext.Current.CancellationToken);
        var editor = new BriefEditor(_clock);
        editor.AddByRequester(created, BriefSection.Goals, null, "Quality managers see piece weights per batch.");
        await _store.SaveAsync(created, TestContext.Current.CancellationToken);

        var loaded = await _store.LoadAsync(created.Slug, TestContext.Current.CancellationToken);

        loaded.ShouldNotBeNull();
        loaded.Title.ShouldBe("Piece data in registration");
        loaded.Revision.ShouldBe(1);
        loaded.NotesDate.ShouldBe("2026-11-07");
        loaded.Confirmed(BriefSection.Goals).Single().Text.ShouldBe("Quality managers see piece weights per batch.");
    }

    [Fact]
    public async Task A_save_from_a_stale_revision_is_refused()
    {
        var created = await _store.CreateAsync("Feature", null, TestContext.Current.CancellationToken);
        var tabA = (await _store.LoadAsync(created.Slug, TestContext.Current.CancellationToken))!;
        var tabB = (await _store.LoadAsync(created.Slug, TestContext.Current.CancellationToken))!;

        await _store.SaveAsync(tabA, TestContext.Current.CancellationToken);

        await Should.ThrowAsync<StaleRevisionException>(() => _store.SaveAsync(tabB, TestContext.Current.CancellationToken));
        tabB.Revision.ShouldBe(0);
    }

    [Fact]
    public async Task Brief_md_holds_confirmed_lines_only_with_their_sources()
    {
        var session = await _store.CreateAsync("Feature", null, TestContext.Current.CancellationToken);
        var editor = new BriefEditor(_clock);
        var answer = session.AddAnswer("We lose 40 minutes a shift.");
        var confirmed = editor.AddSuggestion(session, BriefSection.ProblemAndContext, null, "About 40 minutes per shift are lost.", [answer.Id]);
        editor.Confirm(session, confirmed.Id, 1);
        editor.AddSuggestion(session, BriefSection.Goals, null, "An unconfirmed goal.", [answer.Id]);
        await _store.SaveAsync(session, TestContext.Current.CancellationToken);

        var brief = await File.ReadAllTextAsync(Path.Combine(_root, session.Slug, FolderFeatureStore.BriefFileName), TestContext.Current.CancellationToken);

        brief.ShouldContain("About 40 minutes per shift are lost.");
        brief.ShouldNotContain("An unconfirmed goal.");
    }

    [Fact]
    public async Task The_board_notices_a_sync_conflict_copy()
    {
        var session = await _store.CreateAsync("Feature", null, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_root, session.Slug, "session-LAPTOP.json"), "{}", TestContext.Current.CancellationToken);

        var list = await _store.ListAsync(TestContext.Current.CancellationToken);

        list.Single().HasConflictCopies.ShouldBeTrue();
    }

    [Fact]
    public async Task The_board_knows_which_context_sources_each_feature_reads()
    {
        var session = await _store.CreateAsync("Feature", null, TestContext.Current.CancellationToken);
        session.ContextSourceIds = ["s1", "s2"];
        await _store.SaveAsync(session, TestContext.Current.CancellationToken);

        var list = await _store.ListAsync(TestContext.Current.CancellationToken);

        list.Single().ContextSourceIds.ShouldBe(["s1", "s2"]);
    }

    [Fact]
    public async Task A_newer_schema_is_refused_rather_than_misread()
    {
        var session = await _store.CreateAsync("Feature", null, TestContext.Current.CancellationToken);
        var path = Path.Combine(_root, session.Slug, FolderFeatureStore.SessionFileName);
        var json = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("\"schemaVersion\": 2", "\"schemaVersion\": 99", StringComparison.Ordinal);
        await File.WriteAllTextAsync(path, json, TestContext.Current.CancellationToken);

        await Should.ThrowAsync<InvalidDataException>(() => _store.LoadAsync(session.Slug, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Piece data in registration", "piece-data-in-registration")]
    [InlineData("Þyngd á bitum — skráning", "thyngd-a-bitum-skraning")]
    [InlineData("  ", "feature")]
    public void Titles_become_safe_folder_names(string title, string expected) =>
        FolderFeatureStore.Slugify(title).ShouldBe(expected);

    [Fact]
    public async Task Two_features_with_the_same_title_get_separate_folders_even_when_created_at_once()
    {
        var created = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => _store.CreateAsync("Same", null, TestContext.Current.CancellationToken)));

        created.Select(c => c.Slug).Distinct().Count().ShouldBe(5);
    }

    [Fact]
    public async Task A_save_never_overwrites_a_different_feature_in_the_same_folder()
    {
        var original = await _store.CreateAsync("Feature", null, TestContext.Current.CancellationToken);
        var impostor = new FeatureSession { Id = "someone-else", Slug = original.Slug, Title = "Other", StoreLocation = _root };

        await Should.ThrowAsync<InvalidOperationException>(() => _store.SaveAsync(impostor, TestContext.Current.CancellationToken));

        (await _store.LoadAsync(original.Slug, TestContext.Current.CancellationToken))!.Id.ShouldBe(original.Id);
    }

    [Fact]
    public async Task A_session_from_another_features_folder_is_not_saved_here()
    {
        var created = await _store.CreateAsync("Feature", null, TestContext.Current.CancellationToken);
        created.StoreLocation = Path.Combine(_root, "elsewhere");

        await Should.ThrowAsync<InvalidOperationException>(() => _store.SaveAsync(created, TestContext.Current.CancellationToken));
    }
}
