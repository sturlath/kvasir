using Kvasir.Core.Context;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class FolderContextSourceStoreTests : IDisposable
{
    private readonly string _sandbox = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly ManualClock _clock = new(TestData.Start);
    private readonly FolderContextSourceStore _store;

    public FolderContextSourceStoreTests()
    {
        _root = Path.Combine(_sandbox, "sources");
        _store = new FolderContextSourceStore(_root, _clock);
    }

    public void Dispose()
    {
        if (Directory.Exists(_sandbox))
        {
            Directory.Delete(_sandbox, recursive: true);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static ContextSource NewSource(string name, string? id = null) => new()
    {
        Id = id ?? NewId(),
        Name = name,
        Description = "Background for the piece data features.",
        CreatedAt = TestData.Start,
    };

    /// <summary>Every file and folder under the sandbox, relative to it.</summary>
    private List<string> Disk() =>
        Directory.Exists(_sandbox)
            ? [.. Directory.EnumerateFileSystemEntries(_sandbox, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(_sandbox, p)).Order(StringComparer.Ordinal)]
            : [];

    [Fact]
    public async Task A_store_without_a_folder_lists_nothing()
    {
        (await _store.ListAsync(Ct)).ShouldBeEmpty();
        (await _store.GetAsync(NewId(), Ct)).ShouldBeNull();
        Directory.Exists(_root).ShouldBeFalse("reading never creates the folder");
    }

    [Fact]
    public async Task A_saved_source_round_trips()
    {
        var source = NewSource("Site handbook");
        var item = new SourceItem { Id = source.NewItemId(), Kind = SourceItemKinds.File, Reference = "handbook.docx", Label = "handbook.docx", AddedAt = TestData.Start };
        source.Items.Add(item);
        source.Documents.Add(new SourceDocumentInfo
        {
            Key = source.NewDocumentKey(), ItemId = item.Id, Title = "Site handbook", Origin = "handbook.docx", FetchedAt = TestData.Start, Chars = 1200, Truncated = true,
        });
        _clock.Advance(TimeSpan.FromMinutes(5));

        await _store.SaveAsync(source, Ct);
        var loaded = await _store.GetAsync(source.Id, Ct);

        loaded.ShouldNotBeNull();
        loaded.Id.ShouldBe(source.Id);
        loaded.Name.ShouldBe("Site handbook");
        loaded.Description.ShouldBe("Background for the piece data features.");
        loaded.CreatedAt.ShouldBe(TestData.Start);
        loaded.UpdatedAt.ShouldBe(TestData.Start + TimeSpan.FromMinutes(5));
        loaded.Counter.ShouldBe(2);
        var loadedItem = loaded.Items.ShouldHaveSingleItem();
        loadedItem.Id.ShouldBe("I1");
        loadedItem.Kind.ShouldBe(SourceItemKinds.File);
        loadedItem.Reference.ShouldBe("handbook.docx");
        var document = loaded.Documents.ShouldHaveSingleItem();
        document.Key.ShouldBe("D2");
        document.ItemId.ShouldBe("I1");
        document.Title.ShouldBe("Site handbook");
        document.Chars.ShouldBe(1200);
        document.Truncated.ShouldBeTrue();
        loaded.NewDocumentKey().ShouldBe("D3", "a key is never handed out twice");
    }

    [Fact]
    public async Task Saving_again_replaces_the_description_of_the_source()
    {
        var source = NewSource("Old name");
        await _store.SaveAsync(source, Ct);

        source.Name = "New name";
        await _store.SaveAsync(source, Ct);

        (await _store.GetAsync(source.Id, Ct))!.Name.ShouldBe("New name");
        (await _store.ListAsync(Ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Sources_are_listed_by_name()
    {
        await _store.SaveAsync(NewSource("zebra notes"), Ct);
        await _store.SaveAsync(NewSource("Apple notes"), Ct);
        await _store.SaveAsync(NewSource("mango notes"), Ct);

        var list = await _store.ListAsync(Ct);

        list.Select(s => s.Name).ShouldBe(["Apple notes", "mango notes", "zebra notes"]);
    }

    [Fact]
    public async Task A_deleted_source_is_gone_with_its_documents()
    {
        var keep = NewSource("Keep");
        var drop = NewSource("Drop");
        await _store.SaveAsync(keep, Ct);
        await _store.SaveAsync(drop, Ct);
        await _store.WriteDocumentAsync(drop.Id, "D1", "Text of the document.", Ct);

        await _store.DeleteAsync(drop.Id, Ct);

        (await _store.GetAsync(drop.Id, Ct)).ShouldBeNull();
        (await _store.ReadDocumentAsync(drop.Id, "D1", Ct)).ShouldBeNull();
        Directory.Exists(Path.Combine(_root, drop.Id)).ShouldBeFalse();
        (await _store.ListAsync(Ct)).Single().Id.ShouldBe(keep.Id);
    }

    [Fact]
    public async Task Deleting_a_source_that_is_not_there_does_nothing()
    {
        await Should.NotThrowAsync(async () => await _store.DeleteAsync(NewId(), Ct));
        await Should.NotThrowAsync(async () => await _store.DeleteDocumentAsync(NewId(), "D1", Ct));
    }

    [Fact]
    public async Task A_document_can_be_written_read_replaced_and_deleted()
    {
        var source = NewSource("Site handbook");
        await _store.SaveAsync(source, Ct);
        const string Text = "Vigtin sendir þyngd á fimm mínútna fresti.\nLine two with a | pipe and an emoji 🐟.";

        await _store.WriteDocumentAsync(source.Id, "D1", Text, Ct);
        await _store.WriteDocumentAsync(source.Id, "D2", "Another document.", Ct);

        (await _store.ReadDocumentAsync(source.Id, "D1", Ct)).ShouldBe(Text);
        (await _store.ReadDocumentAsync(source.Id, "D2", Ct)).ShouldBe("Another document.");
        (await _store.ReadDocumentAsync(source.Id, "D3", Ct)).ShouldBeNull();

        await _store.WriteDocumentAsync(source.Id, "D1", "Replaced.", Ct);
        (await _store.ReadDocumentAsync(source.Id, "D1", Ct)).ShouldBe("Replaced.");

        await _store.DeleteDocumentAsync(source.Id, "D1", Ct);
        (await _store.ReadDocumentAsync(source.Id, "D1", Ct)).ShouldBeNull();
        (await _store.ReadDocumentAsync(source.Id, "D2", Ct)).ShouldBe("Another document.");
        (await _store.GetAsync(source.Id, Ct)).ShouldNotBeNull("deleting a document leaves the source");
    }

    [Fact]
    public async Task A_document_of_one_source_is_not_readable_through_another()
    {
        var a = NewSource("A");
        var b = NewSource("B");
        await _store.SaveAsync(a, Ct);
        await _store.SaveAsync(b, Ct);
        await _store.WriteDocumentAsync(a.Id, "D1", "Only in A.", Ct);

        (await _store.ReadDocumentAsync(b.Id, "D1", Ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("..\\x")]
    [InlineData("abc")]
    [InlineData("D1/../..")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("C:\\Windows")]
    [InlineData("/etc")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("0123456789abcdef0123456789abcdef/../x")]
    [InlineData("0123456789abcdef0123456789abcde")]
    [InlineData("0123456789abcdef0123456789abcdef0")]
    public async Task An_id_Kvasir_did_not_generate_never_touches_the_disk(string badId)
    {
        // A real source next to where a path-like id would point, so a wrong read or write would show.
        var real = NewSource("Real");
        await _store.SaveAsync(real, Ct);
        await _store.WriteDocumentAsync(real.Id, "D1", "Real text.", Ct);
        await File.WriteAllTextAsync(Path.Combine(_sandbox, "x"), "outside the store", Ct);
        var before = Disk();

        FolderContextSourceStore.IsSourceId(badId).ShouldBeFalse();
        (await _store.GetAsync(badId, Ct)).ShouldBeNull();
        (await _store.ReadDocumentAsync(badId, "D1", Ct)).ShouldBeNull();
        await Should.ThrowAsync<ArgumentException>(async () => await _store.SaveAsync(NewSource("Bad", badId), Ct));
        await Should.ThrowAsync<ArgumentException>(async () => await _store.WriteDocumentAsync(badId, "D1", "text", Ct));
        await Should.ThrowAsync<ArgumentException>(async () => await _store.DeleteAsync(badId, Ct));
        await Should.ThrowAsync<ArgumentException>(async () => await _store.DeleteDocumentAsync(badId, "D1", Ct));

        Disk().ShouldBe(before);
        (await File.ReadAllTextAsync(Path.Combine(_sandbox, "x"), Ct)).ShouldBe("outside the store");
        (await _store.ReadDocumentAsync(real.Id, "D1", Ct)).ShouldBe("Real text.");
        (await _store.ListAsync(Ct)).Single().Id.ShouldBe(real.Id);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("abc")]
    [InlineData("D1/../..")]
    [InlineData("../../source")]
    [InlineData("D")]
    [InlineData("d1")]
    [InlineData("D1.txt")]
    [InlineData("D1234567")]
    [InlineData("D-1")]
    [InlineData("")]
    public async Task A_document_key_Kvasir_did_not_generate_never_touches_the_disk(string badKey)
    {
        var real = NewSource("Real");
        await _store.SaveAsync(real, Ct);
        await _store.WriteDocumentAsync(real.Id, "D1", "Real text.", Ct);
        var before = Disk();
        var sourceFile = await File.ReadAllTextAsync(Path.Combine(_root, real.Id, "source.json"), Ct);

        FolderContextSourceStore.IsDocumentKey(badKey).ShouldBeFalse();
        (await _store.ReadDocumentAsync(real.Id, badKey, Ct)).ShouldBeNull();
        await Should.ThrowAsync<ArgumentException>(async () => await _store.WriteDocumentAsync(real.Id, badKey, "text", Ct));
        await Should.ThrowAsync<ArgumentException>(async () => await _store.DeleteDocumentAsync(real.Id, badKey, Ct));

        Disk().ShouldBe(before);
        (await File.ReadAllTextAsync(Path.Combine(_root, real.Id, "source.json"), Ct)).ShouldBe(sourceFile);
        (await _store.ReadDocumentAsync(real.Id, "D1", Ct)).ShouldBe("Real text.");
    }

    [Fact]
    public void Null_is_not_an_id_or_a_key()
    {
        FolderContextSourceStore.IsSourceId(null).ShouldBeFalse();
        FolderContextSourceStore.IsDocumentKey(null).ShouldBeFalse();
    }

    [Fact]
    public void A_source_id_holds_ascii_hex_digits_only() =>
        FolderContextSourceStore.IsSourceId("0123456789abcdef0123456789abcde\u0661").ShouldBeFalse();

    [Fact]
    public async Task A_source_id_followed_by_a_line_break_is_not_a_source_id()
    {
        const string Id = "0123456789abcdef0123456789abcdef\n";

        FolderContextSourceStore.IsSourceId(Id).ShouldBeFalse();
        (await _store.GetAsync(Id, Ct)).ShouldBeNull();
        await Should.ThrowAsync<ArgumentException>(async () => await _store.SaveAsync(NewSource("Bad", Id), Ct));
    }

    [Theory]
    [InlineData("D1\n")]
    [InlineData("D\u0661")]
    public void A_generated_looking_key_with_a_stray_character_is_not_a_document_key(string key) =>
        FolderContextSourceStore.IsDocumentKey(key).ShouldBeFalse();

    [Fact]
    public async Task A_source_file_whose_id_does_not_match_its_folder_is_ignored()
    {
        var real = NewSource("Real");
        await _store.SaveAsync(real, Ct);
        var folderId = NewId();
        Directory.CreateDirectory(Path.Combine(_root, folderId));
        var copied = (await File.ReadAllTextAsync(Path.Combine(_root, real.Id, "source.json"), Ct))
            .Replace("\"Real\"", "\"Copied\"", StringComparison.Ordinal);
        await File.WriteAllTextAsync(Path.Combine(_root, folderId, "source.json"), copied, Ct);

        (await _store.GetAsync(folderId, Ct)).ShouldBeNull();
        (await _store.ListAsync(Ct)).Select(s => s.Name).ShouldBe(["Real"]);
    }

    [Fact]
    public async Task A_damaged_or_foreign_folder_is_ignored()
    {
        var real = NewSource("Real");
        await _store.SaveAsync(real, Ct);
        var damaged = NewId();
        Directory.CreateDirectory(Path.Combine(_root, damaged));
        await File.WriteAllTextAsync(Path.Combine(_root, damaged, "source.json"), "{ not json", Ct);
        Directory.CreateDirectory(Path.Combine(_root, "notes-from-someone"));
        Directory.CreateDirectory(Path.Combine(_root, NewId()));

        (await _store.GetAsync(damaged, Ct)).ShouldBeNull();
        (await _store.ListAsync(Ct)).Select(s => s.Name).ShouldBe(["Real"]);
    }

    [Fact]
    public async Task A_source_file_with_null_lists_loads_with_empty_lists()
    {
        var id = NewId();
        Directory.CreateDirectory(Path.Combine(_root, id));
        await File.WriteAllTextAsync(
            Path.Combine(_root, id, "source.json"),
            $$"""{ "id": "{{id}}", "name": "Hand-edited", "items": null, "documents": null }""",
            Ct);

        var source = await _store.GetAsync(id, Ct);

        source.ShouldNotBeNull();
        source.Items.ShouldBeEmpty();
        source.Documents.ShouldBeEmpty();
    }
}
