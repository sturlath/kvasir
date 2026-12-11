using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Core.Storage;
using Kvasir.TestSupport;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>What one run has to go on: which notes are read, which ids may be cited, what can be looked up.</summary>
public sealed class FeatureContextTests
{
    private static readonly DateTimeOffset Fetched = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    private readonly MemorySourceStore _store = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FeatureContextLoader Loader => new(_store);

    private static string Note(string id, string title = "A note", string status = "current", string text = "Some text.") =>
        $"### {id} {title}\n- Status: {status}\n\n{text}\n";

    private Task<ContextSource> AddNotesAsync(string name, bool alwaysRead, params (string Title, string Text)[] documents) =>
        SampleNotes.AddAsync(_store, name, documents, Fetched, Ct, alwaysRead);

    [Fact]
    public async Task A_feature_without_sources_has_nothing_to_go_on()
    {
        var context = await Loader.LoadAsync([], Ct);

        context.ShouldBeSameAs(FeatureContext.None);
        context.HasNotes.ShouldBeFalse();
        context.HasClaims.ShouldBeFalse();
        context.NotesDate.ShouldBeNull();
        context.Sources.ShouldBeEmpty();
        context.LookupDocuments.ShouldBeEmpty();
        context.CanCite("OV-001").ShouldBeFalse();
        context.CanCite(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Notes_read_on_every_turn_are_put_in_whole_and_their_ids_can_be_cited()
    {
        var source = await SampleNotes.AddAsync(_store, Fetched, Ct);

        var context = await Loader.LoadAsync([source.Id], Ct);

        context.HasNotes.ShouldBeTrue();
        context.Notes.Count.ShouldBe(26);
        context.NotesDate.ShouldBe("2026-11-20");
        context.DuplicateIds.ShouldBeEmpty("GL-005 mentions OV-006 in a sentence, which defines nothing");
        context.LeftOut.ShouldBeEmpty();
        context.LookupDocuments.ShouldBeEmpty("a document that is already in front of the model is not offered again");
        context.NotesText.ShouldContain("<<< notes: Parcel lockers · overview.md >>>");
        context.NotesText.ShouldContain("<<< notes: Parcel lockers · glossary.md >>>");
        foreach (var file in SampleNotes.Files)
        {
            context.NotesText.ShouldContain(SampleNotes.Read(file).Trim());
        }

        context.CanCite(SampleNotes.Current).ShouldBeTrue();
        context.CanCite("OV-006").ShouldBeTrue();
        context.CanCite("IN-006").ShouldBeTrue("a draft note can be cited; its status says what it is");
        context.CanCite(SampleNotes.Unknown).ShouldBeFalse();
        context.CanCite("ov-001").ShouldBeFalse();
        context.Notes[SampleNotes.Planned].Claim.Status.ShouldBe("planned");
        context.Notes[SampleNotes.Current].SourceName.ShouldBe("Parcel lockers");
        context.Notes[SampleNotes.Current].DocumentTitle.ShouldBe("overview.md");
    }

    [Fact]
    public async Task Notes_that_are_only_looked_up_cannot_be_cited()
    {
        var source = await SampleNotes.AddAsync(_store, Fetched, Ct, alwaysRead: false);

        var context = await Loader.LoadAsync([source.Id], Ct);

        context.HasNotes.ShouldBeFalse();
        context.NotesDate.ShouldBeNull();
        context.CanCite(SampleNotes.Current).ShouldBeFalse("its text was never in front of the model");
        context.LookupDocuments.Select(d => d.Key).ShouldBe([.. source.Documents.Select(d => $"S1/{d.Key}")]);
    }

    [Fact]
    public async Task A_source_that_is_not_marked_as_notes_gives_no_claims_whatever_it_holds()
    {
        var source = await SampleNotes.AddAsync(_store, "Site handbook", [("handbook.md", Note("OV-001"))], Fetched, Ct, isNotes: false);

        var context = await Loader.LoadAsync([source.Id], Ct);

        context.HasNotes.ShouldBeFalse();
        context.CanCite("OV-001").ShouldBeFalse();
        context.LookupDocuments.ShouldHaveSingleItem().Document.Title.ShouldBe("handbook.md");
    }

    [Fact]
    public async Task Only_the_items_marked_to_be_read_every_time_are_read()
    {
        var source = await AddNotesAsync("Notes", alwaysRead: true, ("one.md", Note("AB-001")), ("two.md", Note("AB-002")));
        source.Items[1].AlwaysRead = false;
        await _store.SaveAsync(source, Ct);

        var context = await Loader.LoadAsync([source.Id], Ct);

        context.CanCite("AB-001").ShouldBeTrue();
        context.CanCite("AB-002").ShouldBeFalse();
        context.NotesText.ShouldNotContain("AB-002");
        context.LookupDocuments.ShouldHaveSingleItem().Document.Title.ShouldBe("two.md");
    }

    [Fact]
    public async Task An_id_defined_more_than_once_cannot_be_cited_wherever_the_second_one_stands()
    {
        var first = await AddNotesAsync(
            "First",
            alwaysRead: true,
            ("one.md", Note("AB-001") + "\n" + Note("AB-002") + "\n" + Note("AB-002", "Again")),
            ("two.md", Note("AB-003") + "\n" + Note("AB-004")));
        var second = await AddNotesAsync("Second", alwaysRead: true, ("three.md", Note("AB-003", status: "planned") + "\n" + Note("AB-005")));

        var context = await Loader.LoadAsync([first.Id, second.Id], Ct);

        context.DuplicateIds.ShouldBe(["AB-002", "AB-003"]);
        context.CanCite("AB-002").ShouldBeFalse("twice in one document");
        context.CanCite("AB-003").ShouldBeFalse("once in each of two sources");
        context.Notes.Keys.ShouldBe(["AB-001", "AB-004", "AB-005"], ignoreOrder: true);

        // With only one of the sources chosen, the id stands for one note again.
        (await Loader.LoadAsync([second.Id], Ct)).CanCite("AB-003").ShouldBeTrue();
    }

    [Fact]
    public async Task Notes_that_do_not_fit_are_left_out_whole_and_can_only_be_looked_up()
    {
        var big = Note("AB-001", text: new string('a', 100_000));
        var tooMuch = Note("AB-002", text: new string('b', 30_000));
        var small = Note("AB-003", text: "Short.");
        var source = await AddNotesAsync("Notes", alwaysRead: true, ("big.md", big), ("too-much.md", tooMuch), ("small.md", small));

        var context = await Loader.LoadAsync([source.Id], Ct);

        context.LeftOut.ShouldBe(["Notes: too-much.md"]);
        context.NotesText.Length.ShouldBeLessThanOrEqualTo(ContextLimits.MaxAlwaysReadChars + 500);
        context.NotesText.ShouldNotContain("bbbbbbbb", customMessage: "nothing of the document that did not fit is read, not even its start");
        context.CanCite("AB-001").ShouldBeTrue();
        context.CanCite("AB-002").ShouldBeFalse();
        context.CanCite("AB-003").ShouldBeTrue("a later document that still fits is read");
        context.LookupDocuments.ShouldHaveSingleItem().Document.Title.ShouldBe("too-much.md");
    }

    [Fact]
    public async Task The_cap_counts_the_text_that_is_stored_not_the_number_kept_with_the_document()
    {
        var source = await AddNotesAsync("Notes", alwaysRead: true, ("grown.md", Note("AB-001", text: new string('a', ContextLimits.MaxAlwaysReadChars))));
        source.Documents[0].Chars = 10;
        await _store.SaveAsync(source, Ct);

        var context = await Loader.LoadAsync([source.Id], Ct);

        context.HasNotes.ShouldBeFalse();
        context.LeftOut.ShouldBe(["Notes: grown.md"]);
        context.CanCite("AB-001").ShouldBeFalse();
    }

    [Fact]
    public async Task Sources_are_labelled_by_their_place_in_the_features_list()
    {
        var a = await SampleNotes.AddAsync(_store, "Handbook A", [("a.md", "Text A.")], Fetched, Ct, isNotes: false);
        var b = await SampleNotes.AddAsync(_store, "Handbook B", [("b.md", "Text B.")], Fetched, Ct, isNotes: false);

        var context = await Loader.LoadAsync(["0123456789abcdef0123456789abcdef", a.Id, "../../somewhere", b.Id, a.Id], Ct);

        context.Sources.Select(s => (s.Label, s.Source.Name)).ShouldBe([("S2", "Handbook A"), ("S4", "Handbook B")]);
        context.LookupDocuments.Select(d => d.Key).ShouldBe([$"S2/{a.Documents[0].Key}", $"S4/{b.Documents[0].Key}"]);
    }

    [Fact]
    public async Task The_notes_date_is_the_day_the_newest_notes_were_read_in()
    {
        var source = await AddNotesAsync("Notes", alwaysRead: true, ("old.md", Note("AB-001")), ("new.md", Note("AB-002")));
        source.Documents[0].FetchedAt = new DateTimeOffset(2026, 3, 1, 23, 30, 0, TimeSpan.FromHours(-5));
        source.Documents[1].FetchedAt = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        await _store.SaveAsync(source, Ct);

        (await Loader.LoadAsync([source.Id], Ct)).NotesDate.ShouldBe("2026-03-02", "the date is the UTC day");
    }

    [Fact]
    public async Task A_feature_is_stamped_with_the_notes_it_reads()
    {
        var notes = await SampleNotes.AddAsync(_store, Fetched, Ct);
        var withNotes = await Loader.LoadAsync([notes.Id], Ct);
        var session = TestData.NewSession();
        session.NotesDate = "2025-01-01";

        withNotes.StampOn(session);
        session.NotesDate.ShouldBe("2026-11-20");

        // The notes are taken away while nothing cites one: no date is left.
        FeatureContext.None.StampOn(session);
        session.NotesDate.ShouldBeNull();
    }

    [Fact]
    public async Task A_feature_that_still_cites_a_note_keeps_its_notes_date_when_the_notes_go()
    {
        var notes = await SampleNotes.AddAsync(_store, Fetched, Ct);
        var session = TestData.NewSession();
        (await Loader.LoadAsync([notes.Id], Ct)).StampOn(session);
        session.Items.Add(new BriefItem { Id = "B1", Section = BriefSection.TechnicalNotes, Text = "Touches the label service.", SourceIds = [SampleNotes.Current], Status = ItemStatus.Suggested });

        FeatureContext.None.StampOn(session);

        session.NotesDate.ShouldBe("2026-11-20");

        session.Items[0].Status = ItemStatus.Rejected;
        FeatureContext.None.StampOn(session);

        session.NotesDate.ShouldBeNull("a rejected line cites nothing any more");
    }

    [Fact]
    public async Task A_cited_note_is_kept_with_the_feature_as_it_read_then()
    {
        var notes = await SampleNotes.AddAsync(_store, Fetched, Ct);
        var context = await Loader.LoadAsync([notes.Id], Ct);
        var session = TestData.NewSession();
        var first = new DateTimeOffset(2026, 11, 21, 9, 0, 0, TimeSpan.Zero);

        context.Remember(session, [SampleNotes.Planned, "A1", SampleNotes.Unknown, SampleNotes.Planned], first);
        context.Remember(session, [SampleNotes.Planned, SampleNotes.Current], first.AddDays(1));

        session.CitedNotes.ShouldNotBeNull().Select(n => n.Id).ShouldBe([SampleNotes.Planned, SampleNotes.Current]);
        var kept = session.FindCitedNote(SampleNotes.Planned).ShouldNotBeNull();
        kept.Status.ShouldBe("planned");
        kept.Title.ShouldNotBeNullOrWhiteSpace();
        kept.Text.ShouldStartWith($"### {SampleNotes.Planned} ");
        kept.Source.ShouldBe("Parcel lockers: overview.md");
        kept.At.ShouldBe(first, "the copy is from the first time it was cited");

        var loaded = SessionJson.Deserialize(SessionJson.Serialize(session));
        loaded.FindCitedNote(SampleNotes.Planned).ShouldNotBeNull().Text.ShouldBe(kept.Text);
    }

    [Fact]
    public void A_feature_that_cites_nothing_keeps_no_list_of_cited_notes()
    {
        var session = TestData.NewSession();

        FeatureContext.None.Remember(session, ["OV-001"], Fetched);

        session.CitedNotes.ShouldBeNull();
        SessionJson.Serialize(session).ShouldNotContain("citedNotes");
    }
}
