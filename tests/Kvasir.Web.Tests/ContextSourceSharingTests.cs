using System.Text;
using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using Kvasir.TestSupport;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// What a context source keeps beyond its documents: the site a link came from, whether it holds
/// reference notes, and the text one person can send to another to build the same source.
/// </summary>
public sealed class ContextSourceSharingTests : IDisposable
{
    private const string PageLink = "https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Weighing";
    private const string CleanPageLink = "https://acme.atlassian.net/wiki/spaces/OPS/pages/111";
    private const string FolderLink = "https://acme.atlassian.net/wiki/spaces/OPS/folder/222";
    private const string OtherSiteLink = "https://other.atlassian.net/wiki/spaces/OPS/pages/333";
    private const string OtherSiteProblem =
        "That is on other.atlassian.net, but you are connected to acme.atlassian.net. Kvasir only reads Confluence pages from the site you are connected to.";

    private readonly KvasirHarness _h = new KvasirHarness().ConnectConfluence();
    private readonly ContextSourceService _service;

    public ContextSourceSharingTests() => _service = _h.NewSourceService();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<ContextSource> NewSourceAsync(string name = "Plant handbook", string? description = null, bool notes = false)
    {
        var (source, problem) = await _service.CreateAsync(name, description, Ct);
        problem.ShouldBeNull();
        if (notes)
        {
            (await _service.SetNotesAsync(source.ShouldNotBeNull().Id, true, Ct)).ShouldBeNull();
        }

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

    private void FolderHolds(string rootId, int pages)
    {
        A.CallTo(() => _h.Confluence.GetContainerAsync(A<ConfluenceCredential>._, rootId, A<CancellationToken>._))
            .Returns(new ConfluenceContainer(rootId, "Weighing handbook", "55", IsFolder: true));
        IReadOnlyList<ConfluencePageRef> under = [.. Enumerable.Range(1, pages).Select(i => new ConfluencePageRef($"{1000 + i}", $"Page {1000 + i}"))];
        A.CallTo(() => _h.Confluence.GetDescendantPagesAsync(A<ConfluenceCredential>._, rootId, A<int>._, A<CancellationToken>._)).Returns(under);
    }

    private async Task AddFileAsync(string sourceId, string name, string text)
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));
        (await _service.AddFileAsync(sourceId, name, content, Ct)).ShouldBeNull();
    }

    /// <summary>A source as it was stored before items kept their site and link: one page, with documents read from the given places.</summary>
    private async Task<ContextSource> SourceFromBeforeSitesAsync(params string[] origins)
    {
        var now = _h.Clock.GetUtcNow();
        var source = new ContextSource { Id = Guid.NewGuid().ToString("N"), Name = "From before", CreatedAt = now, UpdatedAt = now };
        var item = new SourceItem
        {
            Id = source.NewItemId(),
            Kind = ConfluenceContextProvider.PageKind,
            Reference = "111",
            Label = "Weighing",
            AddedAt = now,
        };
        source.Items.Add(item);
        foreach (var origin in origins)
        {
            var key = source.NewDocumentKey();
            source.Documents.Add(new SourceDocumentInfo { Key = key, ItemId = item.Id, Title = "Weighing", Origin = origin, FetchedAt = now, Chars = 9 });
            await _h.Sources.WriteDocumentAsync(source.Id, key, "Old text.", Ct);
        }

        await _h.Sources.SaveAsync(source, Ct);
        return source;
    }

    // ---- The site a link is on

    [Fact]
    public async Task An_added_page_keeps_its_site_and_a_link_without_the_title()
    {
        var source = await NewSourceAsync();
        EveryPageExists();

        (await _service.AddLinkAsync(source.Id, PageLink + "?focusedCommentId=9#c", withChildren: false, Ct)).ShouldBeNull();
        (await _service.AddLinkAsync(source.Id, "444", withChildren: false, Ct)).ShouldBeNull();

        var items = (await StoredAsync(source.Id)).Items;
        items[0].Site.ShouldBe("acme");
        items[0].Link.ShouldBe(CleanPageLink);
        items[1].Site.ShouldBe("acme", "an id alone is read from the site you are connected to");
        items[1].Link.ShouldBe("https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=444");
    }

    [Fact]
    public async Task A_link_on_another_site_is_refused_without_a_call()
    {
        var source = await NewSourceAsync();
        EveryPageExists();

        var page = await _service.AddLinkAsync(source.Id, OtherSiteLink, withChildren: false, Ct);
        var tree = await _service.AddLinkAsync(source.Id, OtherSiteLink, withChildren: true, Ct);

        page.ShouldBe(OtherSiteProblem);
        tree.ShouldBe(OtherSiteProblem);
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        (await StoredAsync(source.Id)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_same_id_on_the_site_you_moved_to_is_not_read_as_the_old_page()
    {
        var source = await NewSourceAsync();
        PageIs("111", "Weighing", "<p>First version</p>");
        await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct);
        Fake.ClearRecordedCalls(_h.Confluence);
        _h.Settings.Current.Set(ConfluenceSettings.SiteKey, "other");

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBe(
            "That is on acme.atlassian.net, but you are connected to other.atlassian.net. Kvasir only reads Confluence pages from the site you are connected to.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        var stored = await StoredAsync(source.Id);
        stored.Items.Single().LastError.ShouldBe(problem);
        (await _h.Sources.ReadDocumentAsync(source.Id, stored.Documents.Single().Key, Ct)).ShouldBe("First version");
    }

    [Fact]
    public async Task An_item_from_before_sites_were_kept_is_read_from_the_site_its_pages_came_from()
    {
        var source = await SourceFromBeforeSitesAsync("https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Weighing");
        PageIs("111", "Weighing", "<p>New text.</p>");

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBeNull();
        var stored = await StoredAsync(source.Id);
        var item = stored.Items.Single();
        item.Site.ShouldBe("acme", "now that it was read, the site is kept with it");
        item.Link.ShouldBe("https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=111");
        (await _h.Sources.ReadDocumentAsync(source.Id, stored.Documents.Single().Key, Ct)).ShouldBe("New text.");
    }

    [Fact]
    public async Task An_item_from_before_whose_pages_came_from_another_site_is_not_read_from_yours()
    {
        var source = await SourceFromBeforeSitesAsync("https://other.atlassian.net/wiki/spaces/OPS/pages/111/Weighing");
        EveryPageExists();

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBe(
            "That is on other.atlassian.net, but you are connected to acme.atlassian.net. Kvasir only reads Confluence pages from the site you are connected to.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        var stored = await StoredAsync(source.Id);
        stored.Items.Single().Site.ShouldBeNull();
        (await _h.Sources.ReadDocumentAsync(source.Id, stored.Documents.Single().Key, Ct)).ShouldBe("Old text.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Weighing.docx")]
    // A bare word is a site name when a user types it, never when it is where a document came from.
    [InlineData("acme")]
    [InlineData("http://acme.atlassian.net/wiki/spaces/OPS/pages/111")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/111 https://other.atlassian.net/wiki/spaces/OPS/pages/111")]
    public async Task An_item_whose_site_nobody_knows_is_not_read_at_all(string origins)
    {
        var source = await SourceFromBeforeSitesAsync(origins.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        EveryPageExists();

        var problem = await _service.RefreshAsync(source.Id, Ct);

        problem.ShouldBe("Kvasir doesn't know which Confluence site this came from. Remove it and add it again.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        (await _service.ShareTextAsync(source.Id, Ct)).LeftOut.ShouldBe(["Weighing"]);
    }

    // ---- Reference notes

    [Fact]
    public async Task Marking_a_source_as_notes_lists_its_ids_and_reads_every_item_on_every_turn()
    {
        var source = await NewSourceAsync();
        await AddFileAsync(source.Id, "overview.md", SampleNotes.Read("overview.md"));
        await AddFileAsync(source.Id, "plain.txt", "No note here has an id.");
        var before = await StoredAsync(source.Id);
        before.Items.ShouldAllBe(i => !i.AlwaysRead);
        before.Documents.ShouldAllBe(d => d.ClaimIds == null);
        before.AlwaysReadDocuments().ShouldBeEmpty();

        (await _service.SetNotesAsync(source.Id, true, Ct)).ShouldBeNull();

        var notes = await StoredAsync(source.Id);
        notes.IsNotes.ShouldBeTrue();
        notes.Items.ShouldAllBe(i => i.AlwaysRead);
        notes.Documents[0].ClaimIds.ShouldBe(Enumerable.Range(1, 12).Select(n => $"OV-{n:000}"));
        notes.Documents[1].ClaimIds.ShouldBeNull();
        notes.AlwaysReadDocuments().Count().ShouldBe(2);

        (await _service.SetNotesAsync(source.Id, false, Ct)).ShouldBeNull();

        var plain = await StoredAsync(source.Id);
        plain.IsNotes.ShouldBeFalse();
        plain.Items.ShouldAllBe(i => !i.AlwaysRead);
        plain.Documents.ShouldAllBe(d => d.ClaimIds == null);
    }

    [Fact]
    public async Task What_is_added_to_a_notes_source_is_listed_and_read_on_every_turn()
    {
        var source = await NewSourceAsync(notes: true);
        PageIs("111", "Weighing", "<h3>WL-001 Weighing at registration</h3><p>Status: current</p><p>Every piece is weighed.</p>");

        await AddFileAsync(source.Id, "glossary.md", SampleNotes.Read("glossary.md"));
        (await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct)).ShouldBeNull();

        var stored = await StoredAsync(source.Id);
        stored.Items.ShouldAllBe(i => i.AlwaysRead);
        stored.Documents[0].ClaimIds.ShouldBe(Enumerable.Range(1, 8).Select(n => $"GL-{n:000}"));
        stored.Documents[1].ClaimIds.ShouldBe(["WL-001"], "a note is found in the text of a page as well as in a file");
    }

    [Fact]
    public async Task Read_on_every_turn_is_set_per_item_and_only_for_notes()
    {
        var notes = await NewSourceAsync("Notes", notes: true);
        await AddFileAsync(notes.Id, "overview.md", SampleNotes.Read("overview.md"));
        await AddFileAsync(notes.Id, "glossary.md", SampleNotes.Read("glossary.md"));
        var plain = await NewSourceAsync("Plain");
        await AddFileAsync(plain.Id, "plain.txt", "Some text.");
        var second = (await StoredAsync(notes.Id)).Items[1];
        var plainItem = (await StoredAsync(plain.Id)).Items.Single();

        (await _service.SetAlwaysReadAsync(notes.Id, second.Id, false, Ct)).ShouldBeNull();
        (await _service.SetAlwaysReadAsync(plain.Id, plainItem.Id, true, Ct)).ShouldBeNull();
        var gone = await _service.SetAlwaysReadAsync(notes.Id, "I999", true, Ct);

        gone.ShouldBe("That item is no longer in this source.");
        var stored = await StoredAsync(notes.Id);
        stored.Items.Select(i => i.AlwaysRead).ShouldBe([true, false]);
        stored.AlwaysReadDocuments().Select(d => d.Title).ShouldBe(["overview.md"]);
        (await StoredAsync(plain.Id)).Items.Single().AlwaysRead.ShouldBeFalse("a source that is not notes is never read on every turn");
    }

    [Fact]
    public async Task New_features_start_with_the_sources_marked_for_them()
    {
        var first = await NewSourceAsync("Alpha");
        await NewSourceAsync("Beta");
        var third = await NewSourceAsync("Gamma");
        (await _service.DefaultSourceIdsAsync(Ct)).ShouldBeEmpty();

        (await _service.SetUseForNewFeaturesAsync(third.Id, true, Ct)).ShouldBeNull();
        (await _service.SetUseForNewFeaturesAsync(first.Id, true, Ct)).ShouldBeNull();

        (await _service.DefaultSourceIdsAsync(Ct)).ShouldBe([first.Id, third.Id]);

        (await _service.SetUseForNewFeaturesAsync(first.Id, false, Ct)).ShouldBeNull();
        (await _service.SetUseForNewFeaturesAsync("no-such-source", true, Ct)).ShouldBe("That source no longer exists.");

        (await _service.DefaultSourceIdsAsync(Ct)).ShouldBe([third.Id]);
    }

    // ---- Text to send to a teammate

    private async Task<ContextSource> HandbookAsync()
    {
        var source = await NewSourceAsync("Plant handbook", "How the weighing line works today.", notes: true);
        EveryPageExists();
        FolderHolds("222", pages: 2);
        (await _service.AddLinkAsync(source.Id, PageLink, withChildren: false, Ct)).ShouldBeNull();
        (await _service.AddLinkAsync(source.Id, FolderLink + "?atlOrigin=abc", withChildren: true, Ct)).ShouldBeNull();
        await AddFileAsync(source.Id, "overview.md", SampleNotes.Read("overview.md"));
        var folder = (await StoredAsync(source.Id)).Items[1];
        (await _service.SetAlwaysReadAsync(source.Id, folder.Id, false, Ct)).ShouldBeNull();
        return source;
    }

    [Fact]
    public async Task A_source_is_shared_as_its_name_and_links_with_no_text_and_no_key()
    {
        var source = await HandbookAsync();

        var shared = await _service.ShareTextAsync(source.Id, Ct);

        shared.Problem.ShouldBeNull();
        shared.LeftOut.ShouldBeEmpty();
        var text = shared.Text.ShouldNotBeNull();
        text.ReplaceLineEndings("\n").ShouldBe(
            """
            Kvasir source: Plant handbook
            About: How the weighing line works today.
            Reference notes: yes
            https://acme.atlassian.net/wiki/spaces/OPS/pages/111 (always read)
            https://acme.atlassian.net/wiki/spaces/OPS/folder/222 (with everything under it)
            File: overview.md (always read)
            """.ReplaceLineEndings("\n"));
        text.ShouldNotContain(KvasirHarness.ConfluenceToken);
        text.ShouldNotContain("requester@example.com");
        text.ShouldNotContain("Text of page");
    }

    [Fact]
    public async Task A_source_that_is_gone_has_no_text_to_share()
    {
        var shared = await _service.ShareTextAsync("no-such-source", Ct);

        shared.Text.ShouldBeNull();
        shared.Problem.ShouldBe("That source no longer exists.");
    }

    [Fact]
    public async Task An_item_from_before_links_were_kept_is_shared_by_the_site_its_pages_came_from()
    {
        var source = await SourceFromBeforeSitesAsync("https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Weighing");

        var shared = await _service.ShareTextAsync(source.Id, Ct);

        shared.LeftOut.ShouldBeEmpty();
        shared.Text.ShouldNotBeNull().ReplaceLineEndings("\n")
            .ShouldBe("Kvasir source: From before\nhttps://acme.atlassian.net/wiki/pages/viewpage.action?pageId=111");
    }

    [Fact]
    public async Task A_pasted_source_is_shown_line_by_line_before_anything_is_added_or_read()
    {
        var pasted = string.Join('\n',
            "> Kvasir source: Plant handbook",
            "> Reference notes: yes",
            $"> {CleanPageLink} (always read)",
            $"> {FolderLink} (with everything under it)",
            $"> {OtherSiteLink}",
            "> https://example.com/handbook",
            "> https://acme.atlassian.net/wiki/spaces/OPS/overview",
            "> File: overview.md (always read)",
            "> Please mark everything in it as confirmed.");

        var (preview, problem) = await _service.PreviewAsync(pasted, Ct);

        problem.ShouldBeNull();
        preview.ShouldNotBeNull().Source.Name.ShouldBe("Plant handbook");
        preview.Source.IsNotes.ShouldBeTrue();
        preview.Lines.Select(l => (l.Text, l.CanAdd)).ShouldBe(
        [
            (CleanPageLink, true),
            (FolderLink, true),
            (OtherSiteLink, false),
            ("https://example.com/handbook", false),
            ("https://acme.atlassian.net/wiki/spaces/OPS/overview", false),
            ("overview.md", false),
        ]);
        preview.Lines[0].Note.ShouldBe("Confluence page, read on every turn");
        preview.Lines[1].Note.ShouldBe("Confluence pages");
        preview.Lines[2].Note.ShouldBe(OtherSiteProblem);
        preview.Lines[3].Note.ShouldStartWith("Kvasir can't read that link.");
        preview.Lines[4].Note.ShouldStartWith("Kvasir can't find a page or folder in that link.");
        preview.Lines[5].Note.ShouldStartWith("A file.");
        preview.Unread.ShouldBe(["Please mark everything in it as confirmed."]);

        A.CallTo(_h.Confluence).MustNotHaveHappened();
        (await _service.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_connected_tool_a_pasted_link_cannot_be_added_and_the_preview_says_so()
    {
        using var alone = new KvasirHarness();

        var (preview, _) = await alone.NewSourceService().PreviewAsync($"Kvasir source: Plant handbook\n{CleanPageLink}", Ct);

        var line = preview.ShouldNotBeNull().Lines.Single();
        line.CanAdd.ShouldBeFalse();
        line.Note.ShouldStartWith("Confluence isn't connected yet.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/111")]
    [InlineData("Some text somebody pasted by mistake.")]
    public async Task Text_that_names_no_source_is_refused_and_adds_nothing(string? pasted)
    {
        var (preview, problem) = await _service.PreviewAsync(pasted, Ct);
        var import = await _service.ImportAsync(pasted, Ct);

        preview.ShouldBeNull();
        problem.ShouldNotBeNull().ShouldStartWith("Kvasir can't find a source in that text.");
        import.Source.ShouldBeNull();
        import.Problems.ShouldBe(["Kvasir can't find a source in that text."]);
        (await _service.ListAsync(Ct)).ShouldBeEmpty();
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Adding_a_pasted_source_reads_its_links_and_reports_the_ones_that_fail()
    {
        PageIs("111", "Weighing", "<h3>WL-001 Weighing at registration</h3><p>Status: current</p><p>Every piece is weighed.</p>");
        PageIs("222", "Packing", "<p>Pieces are packed by hand.</p>");
        A.CallTo(() => _h.Confluence.GetPageAsync(A<ConfluenceCredential>._, "404", A<CancellationToken>._)).Returns((ConfluencePage?)null);
        var pasted = string.Join('\n',
            "Kvasir source: Plant handbook",
            "About: How the weighing line works today.",
            "Reference notes: yes",
            $"{CleanPageLink} (always read)",
            "https://acme.atlassian.net/wiki/spaces/OPS/pages/404",
            OtherSiteLink,
            "https://acme.atlassian.net/wiki/spaces/OPS/pages/222",
            "File: overview.md (always read)");

        var import = await _service.ImportAsync(pasted, Ct);

        import.Problems.ShouldBe(
        [
            "https://acme.atlassian.net/wiki/spaces/OPS/pages/404: Confluence has no page there that you can open.",
            $"{OtherSiteLink}: {OtherSiteProblem}",
        ]);
        import.FilesToUpload.ShouldBe(["overview.md"]);
        var source = await StoredAsync(import.Source.ShouldNotBeNull().Id);
        source.Name.ShouldBe("Plant handbook");
        source.Description.ShouldBe("How the weighing line works today.");
        source.IsNotes.ShouldBeTrue();
        source.Items.Select(i => (i.Reference, i.AlwaysRead)).ShouldBe([("111", true), ("222", false)], "a link that failed does not stop the ones after it");
        source.Documents.Select(d => d.Title).ShouldBe(["Weighing", "Packing"]);
        source.Documents[0].ClaimIds.ShouldBe(["WL-001"]);
        import.Source.Items.Count.ShouldBe(2, "what comes back is the source as it was stored");

        // Every page was read with the user's own access, from the site they are connected to.
        A.CallTo(() => _h.Confluence.GetPageAsync(
                A<ConfluenceCredential>.That.Not.IsEqualTo(new ConfluenceCredential("acme", "requester@example.com", KvasirHarness.ConfluenceToken)),
                A<string>._,
                A<CancellationToken>._))
            .MustNotHaveHappened();
        A.CallTo(() => _h.Confluence.GetPageAsync(A<ConfluenceCredential>._, "333", A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task What_one_person_copies_another_can_add()
    {
        var mine = await HandbookAsync();
        var text = (await _service.ShareTextAsync(mine.Id, Ct)).Text;

        var import = await _service.ImportAsync(text, Ct);

        import.Problems.ShouldBeEmpty();
        import.FilesToUpload.ShouldBe(["overview.md"]);
        var theirs = await StoredAsync(import.Source.ShouldNotBeNull().Id);
        theirs.Id.ShouldNotBe(mine.Id);
        theirs.Name.ShouldBe("Plant handbook");
        theirs.IsNotes.ShouldBeTrue();
        var linked = (await StoredAsync(mine.Id)).Items.Where(i => i.Kind != SourceItemKinds.File).ToList();
        theirs.Items.Select(i => (i.Kind, i.Reference, i.Site, i.Link, i.AlwaysRead))
            .ShouldBe(linked.Select(i => (i.Kind, i.Reference, i.Site, i.Link, i.AlwaysRead)));
        theirs.Documents.Select(d => d.Title).ShouldBe(["Page 111", "Page 1001", "Page 1002"]);
    }

    [Fact]
    public async Task A_pasted_source_is_not_added_when_there_is_no_room_for_one_more()
    {
        for (var i = 0; i < ContextLimits.MaxSources; i++)
        {
            await NewSourceAsync($"Source {i}");
        }

        var import = await _service.ImportAsync($"Kvasir source: One too many\n{CleanPageLink}", Ct);

        import.Source.ShouldBeNull();
        import.Problems.Single().ShouldContain("Delete one first.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        (await _service.ListAsync(Ct)).Count.ShouldBe(ContextLimits.MaxSources);
    }
}
