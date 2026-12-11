using System.Text;
using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

public sealed class ContextSourceServiceTests : IDisposable
{
    private const string PageLink = "https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Weighing";

    private readonly KvasirHarness _h = new KvasirHarness().ConnectConfluence();
    private readonly ContextSourceService _service;

    public ContextSourceServiceTests() =>
        _service = _h.NewSourceService();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<ContextSource> NewSourceAsync(string name = "Weighing")
    {
        var (source, problem) = await _service.CreateAsync(name, null, Ct);
        problem.ShouldBeNull();
        return source.ShouldNotBeNull();
    }

    private async Task<ContextSource> StoredAsync(string sourceId) => (await _h.Sources.GetAsync(sourceId, Ct)).ShouldNotBeNull();

    private void PageIs(string id, string title, string html) =>
        A.CallTo(() => _h.Confluence.GetPageAsync(A<ConfluenceCredential>._, id, A<CancellationToken>._))
            .Returns(new ConfluencePage(id, title, "55", null, 1, html, new Uri($"https://acme.atlassian.net/wiki/spaces/OPS/pages/{id}")));

    private void EveryPageExists() =>
        _h.Confluence.GetPageCalls().ReturnsLazily(call =>
        {
            var id = call.GetArgument<string>(1)!;
            return Task.FromResult<ConfluencePage?>(
                new ConfluencePage(id, $"Page {id}", "55", null, 1, $"<p>Text of page {id}</p>", new Uri($"https://acme.atlassian.net/wiki/spaces/OPS/pages/{id}")));
        });

    private void TreeIs(string rootId, bool rootIsFolder, int descendants)
    {
        A.CallTo(() => _h.Confluence.GetContainerAsync(A<ConfluenceCredential>._, rootId, A<CancellationToken>._))
            .Returns(new ConfluenceContainer(rootId, "Weighing handbook", "55", rootIsFolder));
        IReadOnlyList<ConfluencePageRef> pages = [.. Enumerable.Range(1, descendants).Select(i => new ConfluencePageRef($"{1000 + i}", $"Page {1000 + i}"))];
        A.CallTo(() => _h.Confluence.GetDescendantPagesAsync(A<ConfluenceCredential>._, rootId, A<int>._, A<CancellationToken>._)).Returns(pages);
    }

    // ---- Create

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_source_needs_a_name(string? name)
    {
        var (source, problem) = await _service.CreateAsync(name, "Some description", Ct);

        source.ShouldBeNull();
        problem.ShouldBe("Give the source a name.");
        (await _service.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_user_can_keep_only_so_many_sources()
    {
        for (var i = 0; i < ContextLimits.MaxSources; i++)
        {
            await NewSourceAsync($"Source {i}");
        }

        var (source, problem) = await _service.CreateAsync("One too many", null, Ct);

        source.ShouldBeNull();
        problem.ShouldNotBeNull().ShouldContain(ContextLimits.MaxSources.ToString(System.Globalization.CultureInfo.InvariantCulture));
        (await _service.ListAsync(Ct)).Count.ShouldBe(ContextLimits.MaxSources);
    }

    // ---- Confluence

    [Fact]
    public async Task Adding_a_Confluence_page_stores_its_text_without_the_markup()
    {
        var source = await NewSourceAsync();
        PageIs("111", "Weighing at registration", "<h1>Weighing</h1><p>Operators <strong>re-key</strong> the weight.</p>");

        var problem = await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        var item = stored.Items.Single();
        item.Kind.ShouldBe(ConfluenceContextProvider.PageKind);
        item.Reference.ShouldBe("111");
        item.Label.ShouldBe("Weighing at registration");
        item.LastError.ShouldBeNull();
        var document = stored.Documents.Single();
        document.ItemId.ShouldBe(item.Id);
        document.Title.ShouldBe("Weighing at registration");
        var text = (await _h.Sources.ReadDocumentAsync(source.Id, document.Key, Ct)).ShouldNotBeNull();
        text.ShouldContain("Operators re-key the weight.");
        text.ShouldNotContain("<");
        document.Chars.ShouldBe(text.Length);
        A.CallTo(() => _h.Confluence.GetPageAsync(
                new ConfluenceCredential("acme", "requester@example.com", KvasirHarness.ConfluenceToken), "111", A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_link_no_connected_tool_can_read_is_refused_without_a_call()
    {
        var source = await NewSourceAsync();

        var problem = await _service.AddLinkAsync(source.Id, "https://example.com/pages/111", withChildren: false, Ct);

        problem.ShouldNotBeNull().ShouldStartWith("Kvasir can't read that link.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        (await StoredAsync(source.Id)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Adding_a_tree_whose_root_is_a_page_includes_that_page()
    {
        var source = await NewSourceAsync();
        TreeIs("111", rootIsFolder: false, descendants: 2);
        EveryPageExists();

        var problem = await _service.AddLinkAsync(source.Id, PageLink, withChildren: true, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        var item = stored.Items.Single();
        item.Kind.ShouldBe(ConfluenceContextProvider.TreeKind);
        item.Capped.ShouldBeFalse();
        item.Label.ShouldBe("Weighing handbook and everything under it");
        stored.Documents.Select(d => d.Title).ShouldBe(["Page 111", "Page 1001", "Page 1002"]);
    }

    [Fact]
    public async Task Adding_a_tree_whose_root_is_a_folder_reads_only_the_pages_under_it()
    {
        var source = await NewSourceAsync();
        TreeIs("111", rootIsFolder: true, descendants: 2);
        EveryPageExists();

        await _service.AddLinkAsync(source.Id, PageLink, withChildren: true, Ct);

        (await StoredAsync(source.Id)).Documents.Select(d => d.Title).ShouldBe(["Page 1001", "Page 1002"]);
    }

    [Fact]
    public async Task A_tree_with_more_pages_than_Kvasir_reads_is_cut_and_marked()
    {
        var source = await NewSourceAsync();
        TreeIs("111", rootIsFolder: false, descendants: ContextLimits.MaxTreePages + 1);
        EveryPageExists();

        var problem = await _service.AddLinkAsync(source.Id, PageLink, withChildren: true, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        stored.Items.Single().Capped.ShouldBeTrue();
        stored.Documents.Count.ShouldBe(ContextLimits.MaxTreePages);
        _h.Confluence.GetPageCalls().MustHaveHappened(ContextLimits.MaxTreePages, Times.Exactly);
        A.CallTo(() => _h.Confluence.GetDescendantPagesAsync(A<ConfluenceCredential>._, "111", ContextLimits.MaxTreePages + 1, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_first_fetch_that_reads_nothing_leaves_no_empty_item_behind()
    {
        var source = await NewSourceAsync();
        _h.Confluence.GetPageCalls().Returns((ConfluencePage?)null);

        var problem = await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);

        problem.ShouldBe("Confluence has no page there that you can open.");
        var stored = await StoredAsync(source.Id);
        stored.Items.ShouldBeEmpty();
        stored.Documents.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_first_fetch_that_Confluence_refuses_leaves_no_empty_item_behind()
    {
        var source = await NewSourceAsync();
        _h.Confluence.GetPageCalls().ThrowsAsync(new IntegrationException(IntegrationFailure.Forbidden, "You are not allowed to read this page."));

        var problem = await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);

        problem.ShouldBe("You are not allowed to read this page.");
        (await StoredAsync(source.Id)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_Confluence_token_no_call_is_made_and_nothing_is_added()
    {
        var source = await NewSourceAsync();
        TestSecrets.Set(_h.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null));

        var page = await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);
        var tree = await _service.AddLinkAsync(source.Id, PageLink, withChildren: true, Ct);

        page.ShouldNotBeNull().ShouldContain("Open Settings");
        tree.ShouldNotBeNull().ShouldContain("Open Settings");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        (await StoredAsync(source.Id)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_same_page_cannot_be_added_twice()
    {
        var source = await NewSourceAsync();
        EveryPageExists();
        await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);

        var problem = await _service.AddLinkAsync(source.Id, "111", withChildren: false, Ct);

        problem.ShouldNotBeNull().ShouldContain("already in this source");
        (await StoredAsync(source.Id)).Documents.Count.ShouldBe(1);
    }

    // ---- Refresh and remove

    [Fact]
    public async Task Refresh_replaces_the_documents_with_what_was_read_again()
    {
        var source = await NewSourceAsync();
        PageIs("111", "Weighing", "<p>First version</p>");
        await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);
        var oldKey = (await StoredAsync(source.Id)).Documents.Single().Key;
        PageIs("111", "Weighing, revised", "<p>Second version</p>");

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        var document = stored.Documents.Single();
        document.Title.ShouldBe("Weighing, revised");
        (await _h.Sources.ReadDocumentAsync(source.Id, document.Key, Ct)).ShouldBe("Second version");
        if (document.Key != oldKey)
        {
            (await _h.Sources.ReadDocumentAsync(source.Id, oldKey, Ct)).ShouldBeNull();
        }

        stored.Items.Single().LastError.ShouldBeNull();
    }

    [Fact]
    public async Task A_page_that_fails_on_refresh_does_not_stop_the_pages_after_it()
    {
        var source = await NewSourceAsync();
        PageIs("111", "Weighing", "<p>First version</p>");
        PageIs("222", "Packing", "<p>Packing, first version</p>");
        await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);
        await _service.AddLinkAsync(source.Id, "https://acme.atlassian.net/wiki/spaces/OPS/pages/222/Packing", withChildren: false, Ct);
        A.CallTo(() => _h.Confluence.GetPageAsync(A<ConfluenceCredential>._, "111", A<CancellationToken>._))
            .Throws(new IntegrationException(IntegrationFailure.Forbidden, "You may not open that page."));
        PageIs("222", "Packing", "<p>Packing, second version</p>");

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBe("You may not open that page.");
        var stored = await StoredAsync(source.Id);
        var packing = stored.Documents.Single(d => d.Title == "Packing");
        (await _h.Sources.ReadDocumentAsync(source.Id, packing.Key, Ct)).ShouldBe("Packing, second version");
        var weighing = stored.Documents.Single(d => d.Title == "Weighing");
        (await _h.Sources.ReadDocumentAsync(source.Id, weighing.Key, Ct)).ShouldBe("First version");
    }

    [Fact]
    public async Task Files_added_at_the_same_moment_each_keep_their_own_text()
    {
        var source = await NewSourceAsync();

        // Two browser tabs: two services over the same store.
        var other = _h.NewSourceService();
        var uploads = Enumerable.Range(1, 8).Select(async i =>
        {
            using var content = new MemoryStream(Encoding.UTF8.GetBytes($"Text of file {i}."));
            return await (i % 2 == 0 ? _service : other).AddFileAsync(source.Id, $"file-{i}.txt", content, Ct);
        });
        var problems = await Task.WhenAll(uploads);

        problems.ShouldAllBe(p => p == null);
        var stored = await StoredAsync(source.Id);
        stored.Documents.Count.ShouldBe(8);
        stored.Documents.Select(d => d.Key).Distinct().Count().ShouldBe(8);
        foreach (var document in stored.Documents)
        {
            var number = document.Title.Replace("file-", "", StringComparison.Ordinal).Replace(".txt", "", StringComparison.Ordinal);
            (await _h.Sources.ReadDocumentAsync(source.Id, document.Key, Ct)).ShouldBe($"Text of file {number}.");
        }
    }

    [Fact]
    public async Task A_refresh_that_fails_keeps_the_old_documents_and_records_why()
    {
        var source = await NewSourceAsync();
        PageIs("111", "Weighing", "<p>First version</p>");
        await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);
        _h.Confluence.GetPageCalls().ThrowsAsync(new IntegrationException(IntegrationFailure.Network, "Confluence could not be reached."));

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBe("Confluence could not be reached.");
        var stored = await StoredAsync(source.Id);
        stored.Items.Single().LastError.ShouldBe("Confluence could not be reached.");
        var document = stored.Documents.Single();
        document.Title.ShouldBe("Weighing");
        (await _h.Sources.ReadDocumentAsync(source.Id, document.Key, Ct)).ShouldBe("First version");
    }

    [Fact]
    public async Task A_refresh_that_finds_the_page_gone_keeps_the_old_documents()
    {
        var source = await NewSourceAsync();
        PageIs("111", "Weighing", "<p>First version</p>");
        await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);
        _h.Confluence.GetPageCalls().Returns((ConfluencePage?)null);

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldNotBeNull();
        var stored = await StoredAsync(source.Id);
        stored.Items.Single().LastError.ShouldBe(problem);
        (await _h.Sources.ReadDocumentAsync(source.Id, stored.Documents.Single().Key, Ct)).ShouldBe("First version");
    }

    [Fact]
    public async Task A_refresh_without_a_token_makes_no_call_and_keeps_the_documents()
    {
        var source = await NewSourceAsync();
        PageIs("111", "Weighing", "<p>First version</p>");
        await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);
        Fake.ClearRecordedCalls(_h.Confluence);
        TestSecrets.Set(_h.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null, Unreadable: true));

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldNotBeNull().ShouldContain("Open Settings");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        var stored = await StoredAsync(source.Id);
        stored.Items.Single().LastError.ShouldBe(problem);
        (await _h.Sources.ReadDocumentAsync(source.Id, stored.Documents.Single().Key, Ct)).ShouldBe("First version");
    }

    [Fact]
    public async Task Removing_an_item_deletes_its_documents_and_leaves_the_others()
    {
        var source = await NewSourceAsync();
        EveryPageExists();
        await _service.AddLinkAsync(source.Id, "111", withChildren: false, Ct);
        await _service.AddLinkAsync(source.Id, "222", withChildren: false, Ct);
        var before = await StoredAsync(source.Id);
        var removed = before.Items[0];
        var removedKey = before.Documents.Single(d => d.ItemId == removed.Id).Key;

        var problem = await _service.RemoveItemAsync(source.Id, removed.Id, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        stored.Items.Single().Reference.ShouldBe("222");
        var kept = stored.Documents.Single();
        kept.Title.ShouldBe("Page 222");
        (await _h.Sources.ReadDocumentAsync(source.Id, removedKey, Ct)).ShouldBeNull();
        (await _h.Sources.ReadDocumentAsync(source.Id, kept.Key, Ct)).ShouldBe("Text of page 222");
    }

    // ---- Files

    [Fact]
    public async Task A_text_file_is_stored_as_its_text()
    {
        var source = await NewSourceAsync();
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("Operators weigh every piece.\r\nThe scale is by the door."));

        var problem = await _service.AddFileAsync(source.Id, @"C:\Users\someone\Documents\notes.txt", content, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        var item = stored.Items.Single();
        item.Kind.ShouldBe(SourceItemKinds.File);
        item.Label.ShouldBe("notes.txt");
        var document = stored.Documents.Single();
        document.Title.ShouldBe("notes.txt");
        document.Origin.ShouldBe("notes.txt");
        (await _h.Sources.ReadDocumentAsync(source.Id, document.Key, Ct)).ShouldBe("Operators weigh every piece.\nThe scale is by the door.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_file_of_a_kind_Kvasir_cannot_read_is_refused_in_plain_words()
    {
        var source = await NewSourceAsync();
        using var content = new MemoryStream([1, 2, 3]);

        var problem = await _service.AddFileAsync(source.Id, "scales.xlsx", content, Ct);

        problem.ShouldNotBeNull().ShouldStartWith("Kvasir can't read this kind of file.");
        problem.ShouldNotContain("Exception");
        var stored = await StoredAsync(source.Id);
        stored.Items.ShouldBeEmpty();
        stored.Documents.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_empty_file_is_refused_because_it_has_no_text()
    {
        var source = await NewSourceAsync();
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("  \r\n \n"));

        var problem = await _service.AddFileAsync(source.Id, "empty.txt", content, Ct);

        problem.ShouldNotBeNull().ShouldStartWith("Kvasir found no text in empty.txt.");
        var stored = await StoredAsync(source.Id);
        stored.Items.ShouldBeEmpty();
        stored.Documents.ShouldBeEmpty();
    }

    [Fact]
    public async Task Refresh_leaves_uploaded_files_as_they_are()
    {
        var source = await NewSourceAsync();
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("Operators weigh every piece."));
        await _service.AddFileAsync(source.Id, "notes.txt", content, Ct);

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        (await _h.Sources.ReadDocumentAsync(source.Id, stored.Documents.Single().Key, Ct)).ShouldBe("Operators weigh every piece.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Picked_files_are_added_one_by_one_and_a_file_over_the_limit_is_not_read()
    {
        var source = await NewSourceAsync();
        var small = A.Fake<Microsoft.AspNetCore.Components.Forms.IBrowserFile>();
        A.CallTo(() => small.Name).Returns("notes.txt");
        A.CallTo(() => small.Size).Returns(20);
        A.CallTo(() => small.OpenReadStream(A<long>._, A<CancellationToken>._)).ReturnsLazily(() => new MemoryStream(Encoding.UTF8.GetBytes("Operators weigh twice.")));
        var large = A.Fake<Microsoft.AspNetCore.Components.Forms.IBrowserFile>();
        A.CallTo(() => large.Name).Returns("scan.pdf");
        A.CallTo(() => large.Size).Returns(ContextLimits.MaxUploadBytes + 1);

        var results = await _service.AddFilesAsync(source.Id, [large, small], Ct);

        results.ShouldBe([new UploadResult("scan.pdf", "scan.pdf is larger than 10 MB, so Kvasir didn't read it."), new UploadResult("notes.txt", null)]);
        A.CallTo(() => large.OpenReadStream(A<long>._, A<CancellationToken>._)).MustNotHaveHappened();
        (await StoredAsync(source.Id)).Documents.Single().Title.ShouldBe("notes.txt");
    }

    [Fact]
    public async Task Marking_sources_used_lists_them_first_and_skips_one_that_is_gone()
    {
        var older = await NewSourceAsync("Alpha");
        var used = await NewSourceAsync("Zulu");

        await _service.MarkUsedAsync([used.Id, "0123456789abcdef0123456789abcdef"], Ct);

        (await _service.ForPickingAsync(Ct)).Select(s => s.Name).ShouldBe(["Zulu", "Alpha"]);
        (await StoredAsync(used.Id)).LastUsedAt.ShouldBe(_h.Clock.GetUtcNow());
        (await StoredAsync(older.Id)).LastUsedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Delete_if_empty_keeps_a_source_once_a_file_is_in_it()
    {
        var empty = await NewSourceAsync("Empty");
        var full = await NewSourceAsync("Full");
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("Operators weigh every piece."));
        (await _service.AddFileAsync(full.Id, "notes.txt", content, Ct)).ShouldBeNull();

        (await _service.DeleteIfEmptyAsync(empty.Id, Ct)).ShouldBeTrue();
        (await _service.DeleteIfEmptyAsync(full.Id, Ct)).ShouldBeFalse();

        (await _service.ListAsync(Ct)).Select(s => s.Name).ShouldBe(["Full"]);
    }
}
