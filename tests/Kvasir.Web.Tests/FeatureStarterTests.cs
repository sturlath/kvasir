using Kvasir.Core.Context;
using Kvasir.TestSupport;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>A new feature starts with the sources its owner marked for every new feature, chosen once, at creation.</summary>
public sealed class FeatureStarterTests : IDisposable
{
    private readonly KvasirHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<ContextSource> PlainSourceAsync(string name, bool useForNewFeatures)
    {
        var source = await SampleNotes.AddAsync(_h.Sources, name, [("research.txt", "What we heard from the depots.")], _h.Clock.GetUtcNow(), Ct, isNotes: false);
        source.UseForNewFeatures = useForNewFeatures;
        await _h.Sources.SaveAsync(source, Ct);
        return source;
    }

    [Fact]
    public async Task A_new_feature_starts_with_the_sources_marked_for_it_and_the_date_of_its_notes()
    {
        var notes = await _h.AddNotesAsync(useForNewFeatures: true);
        var research = await PlainSourceAsync("Research", useForNewFeatures: true);
        await PlainSourceAsync("Something else", useForNewFeatures: false);

        var session = await _h.Starter.CreateAsync("Parcel tracking", Ct);

        var stored = await _h.StoredAsync(session.Slug);
        stored.Title.ShouldBe("Parcel tracking");
        stored.ContextSourceIds.ShouldBe([notes.Id, research.Id]);
        stored.NotesDate.ShouldBe("2026-11-10", "the day the notes it reads were last read in");
        var context = await _h.Contexts.LoadAsync(stored, Ct);
        context.CanCite(SampleNotes.Current).ShouldBeTrue();
        context.LookupDocuments.Select(d => d.Document.Title).ShouldBe(["research.txt"]);
    }

    [Fact]
    public async Task With_no_source_marked_a_new_feature_has_no_context_and_no_notes_date()
    {
        await _h.AddNotesAsync();
        await PlainSourceAsync("Research", useForNewFeatures: false);

        var session = await _h.Starter.CreateAsync("Parcel tracking", Ct);

        var stored = await _h.StoredAsync(session.Slug);
        stored.ContextSourceIds.ShouldBeEmpty();
        stored.NotesDate.ShouldBeNull();
    }

    [Fact]
    public async Task Marking_a_source_later_does_not_change_a_feature_that_already_exists()
    {
        var session = await _h.Starter.CreateAsync("Parcel tracking", Ct);

        await _h.AddNotesAsync(useForNewFeatures: true);

        (await _h.StoredAsync(session.Slug)).ContextSourceIds.ShouldBeEmpty();
        (await _h.Starter.CreateAsync("Locker sizes", Ct)).ContextSourceIds.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Chosen_sources_are_used_as_given_and_one_that_is_gone_is_left_out()
    {
        await PlainSourceAsync("Always", useForNewFeatures: true);
        var research = await PlainSourceAsync("Research", useForNewFeatures: false);

        var chosen = await _h.Starter.CreateAsync("Parcel tracking", [research.Id, "0123456789abcdef0123456789abcdef"], Ct);
        var none = await _h.Starter.CreateAsync("Locker sizes", [], Ct);

        (await _h.StoredAsync(chosen.Slug)).ContextSourceIds.ShouldBe([research.Id]);
        (await _h.StoredAsync(none.Slug)).ContextSourceIds.ShouldBeEmpty("an empty choice is no context, not the defaults");
        (await _h.Sources.GetAsync(research.Id, Ct))!.LastUsedAt.ShouldBe(_h.Clock.GetUtcNow());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_feature_needs_a_title(string title)
    {
        await Should.ThrowAsync<ArgumentException>(() => _h.Starter.CreateAsync(title, Ct));

        (await _h.Store.ListAsync(Ct)).ShouldBeEmpty();
    }
}
