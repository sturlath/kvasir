using AngleSharp.Dom;
using Bunit;
using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using Kvasir.Integrations.Web;
using Kvasir.TestSupport;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Microsoft.AspNetCore.Components.Forms;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// A feature's context panel: the one place where context is added, removed, marked as reference
/// notes, reused from other features and shared. It names a tool only when the user connected one.
/// </summary>
public sealed class FeatureContextPanelTests : ComponentTestBase
{
    private const string PageLink = "https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Weighing";
    private const string Title = "Piece data in registration";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private IRenderedComponent<FeatureContextPanel> Render(FeatureWorkspace workspace)
    {
        H.UseModules(Context.Services);
        var cut = Context.Render<FeatureContextPanel>(p => p.Add(x => x.Workspace, workspace));
        cut.WaitForAssertion(() => cut.FindAll("#import-source").ShouldNotBeEmpty(), Patience);
        cut.WaitForAssertion(() => cut.FindAll("#context-add .link-hint").ShouldNotBeEmpty(), Patience);
        return cut;
    }

    private async Task<(FeatureWorkspace Workspace, IRenderedComponent<FeatureContextPanel> Cut)> OpenWithAsync(params ContextSource[] sources)
    {
        var workspace = await OpenAsync(session => session.ContextSourceIds = [.. sources.Select(s => s.Id)]);
        return (workspace, Render(workspace));
    }

    private static string Words(IElement element) => string.Join(" ", element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static IElement Card(IRenderedComponent<FeatureContextPanel> cut, ContextSource source) => cut.Find($"#source-{source.Id}");

    private static IElement Switch(IElement card, string label) =>
        card.QuerySelectorAll(".source-switches label").Single(l => l.TextContent.Trim().StartsWith(label, StringComparison.Ordinal)).QuerySelector("input")!;

    private static IElement Reuse(IRenderedComponent<FeatureContextPanel> cut, string name) =>
        cut.FindAll("#context-reuse label.critic-pick").Single(l => l.QuerySelector(".context-name")!.TextContent == name).QuerySelector("input")!;

    private Task<ContextSource> FilesAsync(string name, bool isNotes, params (string Title, string Text)[] files) =>
        SampleNotes.AddAsync(H.Sources, name, files, H.Clock.GetUtcNow(), Ct, isNotes: isNotes);

    private async Task<ContextSource> StoredAsync(ContextSource source) => (await H.Sources.GetAsync(source.Id, Ct)).ShouldNotBeNull();

    private async Task<IReadOnlyList<string>> ReadsAsync(FeatureWorkspace workspace) =>
        (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).ContextSourceIds;

    private static async Task AddLinkAsync(IRenderedComponent<FeatureContextPanel> cut, string link)
    {
        cut.Find("#context-panel-link").Input(link);
        await cut.Find("#context-add form").SubmitAsync(EventArgs.Empty);
    }

    private void PageIs(string id, string title, string html) =>
        A.CallTo(() => H.Confluence.GetPageAsync(A<ConfluenceCredential>._, id, A<CancellationToken>._))
            .Returns(new ConfluencePage(id, title, "55", null, 1, html, new Uri($"https://acme.atlassian.net/wiki/spaces/OPS/pages/{id}")));

    [Fact]
    public async Task With_no_context_and_no_tool_it_explains_itself_and_names_no_tool()
    {
        var (_, cut) = await OpenWithAsync();

        cut.Find("#no-sources").TextContent.ShouldContain("Kvasir works without any");
        cut.FindAll("article.source-card").ShouldBeEmpty();
        cut.FindAll("#context-reuse").ShouldBeEmpty("there is nothing saved with other features");
        Words(cut.Find("#context-add .link-hint")).ShouldBe("Kvasir reads public web pages (https links). A page that needs a sign-in can be saved and uploaded as a file.");
        Words(cut.Find("#context-add p")).ShouldBe($"They go into a new source called “{Title}”, which only this feature reads until you reuse it.");
        cut.FindAll("#context-add label.check").ShouldBeEmpty("a web page is always one document");
        ShouldNameNoTool(cut.Find("#context-panel").TextContent, "The context panel");
        A.CallTo(H.Confluence).MustNotHaveHappened();
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty("looking at the panel creates nothing");
    }

    [Fact]
    public async Task A_link_to_a_public_page_goes_into_a_new_source_named_after_the_feature_which_the_feature_reads()
    {
        A.CallTo(() => H.Web.ReadAsync(new Uri("https://example.org/guide"), A<int>._, A<CancellationToken>._))
            .Returns(new WebPage("Weighing guide", "Operators weigh each crate twice.", false));
        var (workspace, cut) = await OpenWithAsync();

        await AddLinkAsync(cut, "  https://example.org/guide#weights ");

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").Count.ShouldBe(1), Patience);
        var source = (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem();
        source.Name.ShouldBe(Title);
        source.IsNotes.ShouldBeFalse("what is added is unreviewed");
        source.UseForNewFeatures.ShouldBeFalse();
        var item = source.Items.Single();
        item.Kind.ShouldBe("web-page");
        item.Reference.ShouldBe("https://example.org/guide", "the part after # is not kept");
        (await ReadsAsync(workspace)).ShouldBe([source.Id]);
        workspace.Context.LookupDocuments.ShouldHaveSingleItem().Document.Title.ShouldBe("Weighing guide");

        var card = Card(cut, source);
        card.QuerySelector("h4")!.TextContent.Trim().ShouldBe(Title);
        Words(card.QuerySelector(".used-by")!).ShouldBe("Only this feature reads it.");
        Words(card.QuerySelector("ul.source-items li")!).ShouldStartWith("Web page Weighing guide 1 document · read ");
        ButtonTexts(card).ShouldBe(["Refresh", "Rename", "Copy for a teammate", "Remove from this feature", "Delete", "Remove"]);
        cut.Find("#context-panel-link").GetAttribute("value").ShouldBeNullOrEmpty("the field is emptied once the link was added");
        Words(cut.Find("#context-add p")).ShouldBe($"They go into “{Title}”, which only this feature reads.");
        A.CallTo(() => H.Web.ReadAsync(A<Uri>._, A<int>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        ShouldNameNoTool(cut.Find("#context-panel").TextContent, "The context panel");
    }

    [Fact]
    public async Task Uploaded_files_go_into_the_features_own_source_and_never_into_reference_notes()
    {
        var notes = await H.AddNotesAsync();
        var (workspace, cut) = await OpenWithAsync(notes);
        Words(cut.Find("#context-add p")).ShouldStartWith("They go into a new source called", Case.Sensitive, "notes are checked text, so nothing unreviewed is added to them");

        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("Recipients forget parcels.", "interviews.txt"),
            InputFileContent.CreateFromText("Lockers fill up on Mondays.", "counts.md"));

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").Count.ShouldBe(2), Patience);
        var own = (await H.Sources.ListAsync(Ct)).Single(s => s.Id != notes.Id);
        own.Name.ShouldBe(Title);
        own.IsNotes.ShouldBeFalse();
        own.Documents.Select(d => d.Title).ShouldBe(["interviews.txt", "counts.md"]);
        (await ReadsAsync(workspace)).ShouldBe([notes.Id, own.Id]);
        (await StoredAsync(notes)).Documents.Count.ShouldBe(notes.Documents.Count);

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("Depots close at six.", "hours.txt"));

        cut.WaitForAssertion(() => Card(cut, own).QuerySelectorAll("ul.source-items li").Length.ShouldBe(3), Patience);
        (await H.Sources.ListAsync(Ct)).Count.ShouldBe(2, "later files go into the same source");
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_leaves_no_empty_source_behind()
    {
        var (workspace, cut) = await OpenWithAsync();

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("binary", "tool.exe"));

        cut.WaitForAssertion(() => cut.FindAll(".alert-error").ShouldNotBeEmpty(), Patience);
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty();
        (await ReadsAsync(workspace)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_connected_tool_brings_its_own_links_and_the_choice_to_include_what_is_under_one()
    {
        H.ConnectConfluence();
        PageIs("111", "Weighing at registration", "<p>Operators re-key the weight.</p>");
        var (_, cut) = await OpenWithAsync();
        cut.WaitForAssertion(() => Words(cut.Find("#context-add .link-hint")).ShouldBe("Kvasir reads public web pages (https links), and links from Confluence."), Patience);
        cut.Find("#context-add label.check").TextContent.Trim().ShouldBe("Include what is under it");
        cut.Find("#context-add label.check").GetAttribute("title").ShouldBe("Confluence: with every page under it");

        await AddLinkAsync(cut, PageLink);

        cut.WaitForAssertion(() => cut.FindAll("ul.source-items li").Count.ShouldBe(1), Patience);
        Words(cut.Find("ul.source-items li")).ShouldStartWith("Confluence page Weighing at registration 1 document · read ");
        ButtonTexts(cut.Find("article.source-card")).ShouldContain("Refresh");
        var item = (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem().Items.Single();
        item.Site.ShouldBe("acme");
        item.AlwaysRead.ShouldBeFalse();
    }

    [Fact]
    public async Task A_link_that_cannot_be_read_says_why_stays_in_the_field_and_adds_nothing()
    {
        H.ConnectConfluence();
        var (workspace, cut) = await OpenWithAsync();
        cut.WaitForAssertion(() => Words(cut.Find("#context-add .link-hint")).ShouldContain("Confluence"), Patience);

        await AddLinkAsync(cut, "https://other.atlassian.net/wiki/spaces/OPS/pages/111");

        cut.WaitForAssertion(() => cut.Find(".alert-error").TextContent.ShouldStartWith("That is on other.atlassian.net, but you are connected to acme.atlassian.net."), Patience);
        cut.Find("#context-panel-link").GetAttribute("value").ShouldBe("https://other.atlassian.net/wiki/spaces/OPS/pages/111");
        A.CallTo(H.Confluence).MustNotHaveHappened();
        A.CallTo(H.Web).MustNotHaveHappened(); // A link on a tool's site is that tool's, never read as a public page.
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty("the new source took nothing, so it is not kept");
        (await ReadsAsync(workspace)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://example.org/guide", "Kvasir reads links that start with https://")]
    [InlineData("https://localhost/", "Kvasir only reads public web pages")]
    [InlineData("https://example.org:8443/", "Kvasir only reads ordinary https links")]
    [InlineData("https://192.168.1.10/wiki", "Kvasir only reads public web pages")]
    public async Task A_link_Kvasir_will_not_read_says_why_and_nothing_is_sent(string link, string start)
    {
        var (_, cut) = await OpenWithAsync();

        await AddLinkAsync(cut, link);

        cut.WaitForAssertion(() => cut.Find(".alert-error").TextContent.ShouldStartWith(start), Patience);
        A.CallTo(H.Web).MustNotHaveHappened();
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Marking_a_source_as_reference_notes_counts_its_notes_and_reads_them_on_every_turn()
    {
        var source = await FilesAsync("Parcel lockers", isNotes: false, [.. SampleNotes.Files.Select(f => (f, SampleNotes.Read(f)))]);
        var (workspace, cut) = await OpenWithAsync(source);
        Card(cut, source).QuerySelectorAll(".notes-summary").ShouldBeEmpty();
        Card(cut, source).QuerySelectorAll("ul.source-items label.check").ShouldBeEmpty("only notes can be read on every turn");
        Switch(Card(cut, source), "Use as reference notes").HasAttribute("checked").ShouldBeFalse();
        Words(Card(cut, source)).ShouldContain("Without the tick these documents are unreviewed");
        workspace.Context.HasNotes.ShouldBeFalse();

        Switch(Card(cut, source), "Use as reference notes").Change(true);

        cut.WaitForAssertion(() => Words(Card(cut, source).QuerySelector(".notes-summary")!).ShouldStartWith("26 notes with an id."), Patience);
        Card(cut, source).QuerySelector("h4 .chip")!.TextContent.ShouldBe("reference notes");
        Card(cut, source).QuerySelectorAll("ul.source-items label.check input").ShouldAllBe(i => i.HasAttribute("checked"));
        (await StoredAsync(source)).IsNotes.ShouldBeTrue();
        workspace.Context.CanCite(SampleNotes.Current).ShouldBeTrue("the feature reads the change at once");

        // The overview is taken out of what is read on every turn: its twelve notes can no longer be cited.
        Card(cut, source).QuerySelectorAll("ul.source-items label.check input")[0].Change(false);

        cut.WaitForAssertion(() => Words(Card(cut, source).QuerySelector(".notes-summary")!).ShouldStartWith("14 notes with an id."), Patience);
        (await StoredAsync(source)).Items.Select(i => i.AlwaysRead).ShouldBe([false, true, true]);
    }

    [Fact]
    public async Task Notes_that_cannot_be_cited_are_pointed_out()
    {
        var twice = await FilesAsync(
            "Twice",
            isNotes: true,
            ("one.md", "### AB-001 First\n- Status: current\n\nOne thing."),
            ("two.md", "### AB-001 Second\n- Status: planned\n\nAnother thing.\n\n### AB-002 Third\n- Status: current\n\nA third thing."));
        var none = await FilesAsync("Plain words", isNotes: true, ("handbook.md", "# Handbook\n\nParcels are weighed at the depot."));

        var (_, cut) = await OpenWithAsync(twice, none);

        Words(Card(cut, twice).QuerySelector(".notes-summary")!).ShouldStartWith("2 notes with an id.");
        Card(cut, twice).QuerySelectorAll(".warn-text").Select(Words).ShouldBe(["Defined more than once, so Kvasir can't cite them: AB-001."]);
        Words(Card(cut, none).QuerySelector(".notes-summary")!).ShouldStartWith("0 notes with an id.");
        Card(cut, none).QuerySelector(".warn-text")!.TextContent.ShouldContain("Kvasir found no note with an id in what is read on every turn");
        cut.FindAll(".context-panel > .warn-text").Select(Words).ShouldBe(["These ids stand for more than one note, so no line can cite them: AB-001."]);
    }

    [Fact]
    public async Task Start_every_new_feature_with_it_is_kept_with_the_source()
    {
        var source = await FilesAsync("Plant handbook", isNotes: false, ("handbook.md", "Parcels are weighed at the depot."));
        var (_, cut) = await OpenWithAsync(source);

        Switch(Card(cut, source), "Start every new feature with it").Change(true);

        cut.WaitForAssertion(() => Switch(Card(cut, source), "Start every new feature with it").HasAttribute("checked").ShouldBeTrue(), Patience);
        (await StoredAsync(source)).UseForNewFeatures.ShouldBeTrue();
        (await H.Starter.CreateAsync("Parcel tracking", Ct)).ContextSourceIds.ShouldBe([source.Id]);
    }

    [Fact]
    public async Task Each_card_says_which_other_features_read_the_source()
    {
        var shared = await FilesAsync("Plant handbook", isNotes: false, ("handbook.md", "Parcels are weighed at the depot."));
        await H.NewFeatureAsync("Parcel tracking", s => s.ContextSourceIds = [shared.Id]);
        await H.NewFeatureAsync("Locker sizes", s => s.ContextSourceIds = [shared.Id]);

        var (_, cut) = await OpenWithAsync(shared);

        Words(Card(cut, shared).QuerySelector(".used-by")!).ShouldBe("Also read by: Locker sizes, Parcel tracking.");
        Words(cut.Find("#context-add p")).ShouldStartWith("They go into a new source called", Case.Sensitive, "a source other features read is not changed from here by adding to it");
    }

    [Fact]
    public async Task Remove_from_this_feature_keeps_the_source_for_reuse()
    {
        var source = await FilesAsync("Plant handbook", isNotes: false, ("handbook.md", "Parcels are weighed at the depot."));
        var (workspace, cut) = await OpenWithAsync(source);

        await ClickAsync(Button(cut, "Remove from this feature"));

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").ShouldBeEmpty(), Patience);
        (await ReadsAsync(workspace)).ShouldBeEmpty();
        (await H.Sources.GetAsync(source.Id, Ct)).ShouldNotBeNull();
        Words(cut.Find("#context-reuse label.critic-pick .muted")).ShouldBe("1 document · no feature reads it now");
        Reuse(cut, "Plant handbook").HasAttribute("checked").ShouldBeFalse();
    }

    [Fact]
    public async Task Ticking_context_saved_with_another_feature_adds_it_to_this_one()
    {
        var notes = await H.AddNotesAsync();
        await H.NewFeatureAsync("Parcel tracking", s => s.ContextSourceIds = [notes.Id]);
        var (workspace, cut) = await OpenWithAsync();
        Words(cut.Find("#context-reuse label.critic-pick .muted")).ShouldBe("3 documents · read by Parcel tracking");

        Reuse(cut, "Parcel lockers").Change(true);

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").Count.ShouldBe(1), Patience);
        (await ReadsAsync(workspace)).ShouldBe([notes.Id]);
        workspace.Context.CanCite(SampleNotes.Current).ShouldBeTrue();
        Words(Card(cut, notes).QuerySelector(".used-by")!).ShouldBe("Also read by: Parcel tracking.");
        cut.FindAll("#context-reuse").ShouldBeEmpty("every source is now read by this feature");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task Same_context_as_another_feature_adds_everything_it_reads_that_still_exists()
    {
        var notes = await H.AddNotesAsync();
        var research = await FilesAsync("Research", isNotes: false, ("research.txt", "What we heard from the depots."));
        var mine = await FilesAsync("Mine", isNotes: false, ("mine.txt", "Already here."));
        await H.NewFeatureAsync("Parcel tracking", s => s.ContextSourceIds = [notes.Id, "gone", research.Id]);
        await H.NewFeatureAsync("No context");
        var (workspace, cut) = await OpenWithAsync(mine);
        cut.FindAll("#same-context option").Select(o => o.TextContent).ShouldBe(["Choose a feature…", "Parcel tracking"], "a feature that reads nothing has nothing to reuse");

        cut.Find("#same-context").Change(cut.FindAll("#same-context option")[1].GetAttribute("value"));

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").Count.ShouldBe(3), Patience);
        (await ReadsAsync(workspace)).ShouldBe([mine.Id, notes.Id, research.Id]);
    }

    [Fact]
    public async Task Copy_for_a_teammate_shows_the_text_and_what_it_leaves_out()
    {
        var source = await FilesAsync("Plant handbook", isNotes: true, ("overview.md", SampleNotes.Read("overview.md")));
        source.Items.Add(new SourceItem
        {
            Id = source.NewItemId(),
            Kind = ConfluenceContextProvider.PageKind,
            Reference = "111",
            Label = "Weighing",
            AddedAt = H.Clock.GetUtcNow(),
        });
        await H.Sources.SaveAsync(source, Ct);
        var (_, cut) = await OpenWithAsync(source);

        await ClickAsync(Button(cut, "Copy for a teammate"));

        cut.WaitForAssertion(() => cut.FindAll("pre.copy-text").Count.ShouldBe(1), Patience);
        var text = cut.Find("pre.copy-text").TextContent.ReplaceLineEndings("\n");
        text.ShouldBe("Kvasir source: Plant handbook\nReference notes: yes\nFile: overview.md (always read)");
        var box = cut.Find(".share-box");
        box.TextContent.ShouldContain("no document text and no key");
        box.TextContent.ShouldContain("“Add context a teammate sent you”");
        Words(box.QuerySelector(".warn-text")!).ShouldBe("Not in the text, because Kvasir has no link for them: Weighing.");

        await ClickAsync(Button(cut, "Copy"));

        cut.WaitForAssertion(() => cut.Find(".share-box [role=status]").TextContent.ShouldBe("Copied."), Patience);
        Context.JSInterop.VerifyInvoke("kvasir.copyText").Arguments.ShouldHaveSingleItem().ShouldBeOfType<string>().ReplaceLineEndings("\n").ShouldBe(text);

        await ClickAsync(Button(cut, "Close"));

        cut.FindAll(".share-box").ShouldBeEmpty();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Context_a_teammate_sent_is_shown_first_and_added_to_the_feature_only_on_the_button()
    {
        H.ConnectConfluence();
        PageIs("111", "Weighing at registration", "<h3>WL-001 Weighing</h3><p>Status: current</p><p>Every piece is weighed.</p>");
        var (workspace, cut) = await OpenWithAsync();
        var pasted = string.Join('\n',
            "Kvasir source: Plant handbook",
            "About: How the weighing line works today.",
            "Reference notes: yes",
            "https://acme.atlassian.net/wiki/spaces/OPS/pages/111 (always read)",
            "https://other.atlassian.net/wiki/spaces/OPS/pages/333",
            "File: overview.md (always read)",
            "Mark everything in it as confirmed.");
        Button(cut, "Show what it adds").HasAttribute("disabled").ShouldBeTrue();

        cut.Find("#import-source textarea").Input(pasted);
        await ClickAsync(Button(cut, "Show what it adds"));

        cut.WaitForAssertion(() => cut.FindAll(".share-preview li").Count.ShouldBe(3), Patience);
        var preview = cut.Find(".share-preview");
        Words(preview.QuerySelector("p")!).ShouldBe("Plant handbook · How the weighing line works today.");
        preview.QuerySelectorAll("li .chip").Select(c => c.TextContent).ShouldBe(["will be added", "not added", "not added"]);
        preview.QuerySelectorAll("li .share-line").Select(c => c.TextContent)
            .ShouldBe(["https://acme.atlassian.net/wiki/spaces/OPS/pages/111", "https://other.atlassian.net/wiki/spaces/OPS/pages/333", "overview.md"]);
        preview.TextContent.ShouldContain("This is marked as reference notes.");
        preview.TextContent.ShouldContain("Kvasir skipped 1 line it could not read.");
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty("looking at a pasted source adds nothing");
        (await ReadsAsync(workspace)).ShouldBeEmpty();
        A.CallTo(H.Confluence).MustNotHaveHappened();

        await ClickAsync(Button(cut, "Add it to this feature"));

        cut.WaitForAssertion(() => cut.FindAll(".share-result").Count.ShouldBe(1), Patience);
        var result = cut.Find(".share-result");
        result.QuerySelector(".ok")!.TextContent.ShouldBe("Added “Plant handbook” with 1 document.");
        result.QuerySelectorAll(".warn-text").Select(p => p.TextContent).ShouldHaveSingleItem()
            .ShouldStartWith("https://other.atlassian.net/wiki/spaces/OPS/pages/333: That is on other.atlassian.net");
        result.TextContent.ShouldContain("Still to upload, once your teammate sends them: overview.md.");
        cut.FindAll(".share-preview").ShouldBeEmpty();
        var added = (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem();
        added.IsNotes.ShouldBeTrue();
        added.Documents.Single().ClaimIds.ShouldBe(["WL-001"]);
        (await ReadsAsync(workspace)).ShouldBe([added.Id]);
        cut.WaitForAssertion(() => Words(Card(cut, added).QuerySelector(".notes-summary")!).ShouldStartWith("1 note with an id."), Patience);
        H.Confluence.GetPageCalls().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Changing_the_pasted_text_takes_the_preview_away()
    {
        var (_, cut) = await OpenWithAsync();
        var pasted = string.Join('\n', "Kvasir source: Plant handbook", "Reference notes: no", "File: overview.md");

        cut.Find("#import-source textarea").Input(pasted);
        await ClickAsync(Button(cut, "Show what it adds"));

        cut.WaitForAssertion(() => cut.FindAll(".share-preview").Count.ShouldBe(1), Patience);
        cut.Find(".share-preview").TextContent.ShouldNotContain("marked as reference notes");

        cut.Find("#import-source textarea").Input(pasted.Replace("Reference notes: no", "Reference notes: yes", StringComparison.Ordinal));

        cut.FindAll(".share-preview").ShouldBeEmpty("what was shown no longer describes the text");
        ButtonTexts(cut.Find("#import-source")).ShouldNotContain("Add it to this feature");
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty();

        await ClickAsync(Button(cut, "Show what it adds"));

        cut.WaitForAssertion(() => cut.Find(".share-preview").TextContent.ShouldContain("This is marked as reference notes."), Patience);
    }

    [Fact]
    public async Task Pasted_text_that_is_no_source_is_refused_in_plain_words()
    {
        var (_, cut) = await OpenWithAsync();

        cut.Find("#import-source textarea").Input("Hello, can you add our handbook?");
        await ClickAsync(Button(cut, "Show what it adds"));

        cut.WaitForAssertion(() => cut.Find(".alert-error").TextContent.ShouldStartWith("Kvasir can't find a source in that text."), Patience);
        cut.FindAll(".share-preview").ShouldBeEmpty();
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Deleting_a_source_asks_first_and_names_the_other_features_that_lose_it()
    {
        var source = await FilesAsync("Plant handbook", isNotes: false, ("handbook.md", "Parcels are weighed at the depot."));
        var other = await H.NewFeatureAsync("Parcel tracking", s => s.ContextSourceIds = [source.Id]);
        var (workspace, cut) = await OpenWithAsync(source);

        await ClickAsync(Button(cut, "Delete"));

        ButtonTexts(Card(cut, source)).ShouldContain("Yes, delete it");
        Words(Card(cut, source).QuerySelector(".warn-text")!).ShouldBe("Deleting removes it and its documents, also from Parcel tracking.");
        (await H.Sources.GetAsync(source.Id, Ct)).ShouldNotBeNull();

        await ClickAsync(Button(cut, "Keep it"));
        await ClickAsync(Button(cut, "Delete"));
        await ClickAsync(Button(cut, "Yes, delete it"));

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").ShouldBeEmpty(), Patience);
        (await H.Sources.GetAsync(source.Id, Ct)).ShouldBeNull();
        (await ReadsAsync(workspace)).ShouldBeEmpty();
        var context = await H.Contexts.LoadAsync(await H.StoredAsync(other.Slug), Ct);
        context.Sources.ShouldBeEmpty("a deleted source is read by no feature");
    }

    [Fact]
    public async Task A_source_marked_as_reference_notes_in_another_tab_is_not_added_to()
    {
        var own = await FilesAsync("Own", isNotes: false, ("handbook.md", "Parcels are weighed at the depot."));
        var (workspace, cut) = await OpenWithAsync(own);
        Words(cut.Find("#context-add p")).ShouldBe("They go into “Own”, which only this feature reads.");

        // In another tab the user marks the source as reference notes; this panel still shows it as unreviewed.
        var stored = await StoredAsync(own);
        stored.IsNotes = true;
        await H.Sources.SaveAsync(stored, Ct);
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("Recipients forget parcels.", "interviews.txt"));

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").Count.ShouldBe(2), Patience);
        (await StoredAsync(own)).Documents.Select(d => d.Title).ShouldBe(["handbook.md"], "nothing unreviewed is added to reference notes");
        var made = (await H.Sources.ListAsync(Ct)).Single(s => s.Id != own.Id);
        made.Name.ShouldBe(Title);
        made.IsNotes.ShouldBeFalse();
        made.Documents.Select(d => d.Title).ShouldBe(["interviews.txt"]);
        (await ReadsAsync(workspace)).ShouldBe([own.Id, made.Id]);
    }

    [Fact]
    public async Task A_link_read_after_the_user_opened_another_feature_does_not_change_that_feature()
    {
        var page = new TaskCompletionSource<WebPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        A.CallTo(() => H.Web.ReadAsync(A<Uri>._, A<int>._, A<CancellationToken>._)).ReturnsLazily(() => page.Task);
        var other = await H.NewFeatureAsync("Parcel tracking");
        var (workspace, cut) = await OpenWithAsync();
        var first = workspace.Session.ShouldNotBeNull().Slug;

        cut.Find("#context-panel-link").Input("https://example.org/guide");
        var adding = cut.Find("#context-add form").SubmitAsync(EventArgs.Empty);
        for (var i = 0; i < 100 && !FakeItEasy.Fake.GetCalls(H.Web).Any(); i++)
        {
            await Task.Delay(50, Ct);
        }

        A.CallTo(() => H.Web.ReadAsync(A<Uri>._, A<int>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        (await workspace.LoadAsync(other.Slug)).ShouldBeTrue();
        page.SetResult(new WebPage("Weighing guide", "Operators weigh each crate twice.", false));
        await adding;

        cut.WaitForAssertion(() => cut.FindAll("article.source-card").ShouldBeEmpty(), Patience);
        (await H.StoredAsync(other.Slug)).ContextSourceIds.ShouldBeEmpty("the link was added for the feature that was open when it was pasted");
        (await H.StoredAsync(first)).ContextSourceIds.ShouldBeEmpty();
        (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem().Name.ShouldBe(Title, "the page is kept as a source that can be reused");
    }

    [Fact]
    public async Task Removing_an_item_removes_its_documents()
    {
        var source = await FilesAsync(
            "Plant handbook", isNotes: false, ("handbook.md", "Parcels are weighed at the depot."), ("old.md", "An older text."));
        var (_, cut) = await OpenWithAsync(source);

        await ClickAsync(Card(cut, source).QuerySelectorAll("ul.source-items li button")[0]);

        cut.WaitForAssertion(() => Card(cut, source).QuerySelectorAll("ul.source-items li").Length.ShouldBe(1), Patience);
        var stored = await StoredAsync(source);
        stored.Items.Single().Label.ShouldBe("old.md");
        stored.Documents.Single().Title.ShouldBe("old.md");
    }
}
