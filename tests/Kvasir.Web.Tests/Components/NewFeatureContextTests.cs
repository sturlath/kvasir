using Bunit;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Context;
using Kvasir.Integrations.Web;
using Kvasir.TestSupport;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Hosting;
using Kvasir.Web.Tests.Support;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// When a feature is created, the user chooses the context it reads: sources they have, the same as
/// an earlier feature, or files they add there and then, which become a new source.
/// </summary>
public sealed class NewFeatureContextTests : ComponentTestBase
{
    private const string Title = "Parcel reminders";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private IRenderedComponent<Board> Render()
    {
        H.UseModules(Context.Services);
        Context.Services.AddSingleton(new KvasirRuntime(KvasirMode.Local));
        var cut = Context.Render<Board>();
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Loading…"), Patience);
        return cut;
    }

    private async Task<IRenderedComponent<Board>> StartAsync(string title = Title) => await OpenStepAsync(Render(), title);

    private static async Task<IRenderedComponent<Board>> OpenStepAsync(IRenderedComponent<Board> cut, string title)
    {
        await ClickAsync(Button(cut, "+ New feature"));
        cut.Find("#new-title").Input(title);
        cut.WaitForAssertion(() => cut.Find(".new-context").TextContent.ShouldNotContain("Loading your saved context"), Patience);
        return cut;
    }

    private async Task<ContextSource> SourceAsync(string name, bool useForNewFeatures = false, DateTimeOffset? lastUsed = null)
    {
        var source = await SampleNotes.AddAsync(H.Sources, name, [($"{name}.txt", $"What we heard about {name}.")], H.Clock.GetUtcNow(), Ct, isNotes: false);
        source.UseForNewFeatures = useForNewFeatures;
        source.LastUsedAt = lastUsed;
        await H.Sources.SaveAsync(source, Ct);
        return source;
    }

    private static List<string> Listed(IRenderedComponent<Board> cut) =>
        [.. cut.FindAll(".context-sources .context-name").Select(n => n.TextContent)];

    private static void Tick(IRenderedComponent<Board> cut, string sourceId, bool on) =>
        cut.Find($".context-sources input[value='{sourceId}']").Change(on);

    private static void Chosen(IRenderedComponent<Board> cut, params string[] ids) =>
        cut.FindAll(".context-sources input").Where(i => i.HasAttribute("checked")).Select(i => i.GetAttribute("value")).ShouldBe(ids, ignoreOrder: true);

    private async Task<Core.Model.FeatureSession> CreatedAsync() =>
        await H.StoredAsync((await H.Store.ListAsync(Ct)).Single(f => f.Title == Title).Slug);

    [Fact]
    public async Task The_new_feature_step_takes_a_title_and_nothing_is_created_until_the_user_chooses()
    {
        var notes = await H.AddNotesAsync(useForNewFeatures: true);
        var research = await SourceAsync("Research");

        var cut = await StartAsync();

        (await H.Store.ListAsync(Ct)).ShouldBeEmpty();
        cut.Find(".new-context-panel h2").TextContent.ShouldBe("New feature");
        cut.Find("#new-title").GetAttribute("value").ShouldBe(Title);
        Chosen(cut, notes.Id);
        cut.Find(".new-context").TextContent.ShouldContain("reference notes");
        A.CallTo(H.Model).MustNotHaveHappened();

        Tick(cut, research.Id, on: true);
        await CreateFeatureAsync(cut);

        var stored = await CreatedAsync();
        stored.ContextSourceIds.ShouldBe([notes.Id, research.Id], ignoreOrder: true);
        stored.NotesDate.ShouldNotBeNull("the notes it reads are dated");
        (await H.Sources.GetAsync(research.Id, Ct))!.LastUsedAt.ShouldBe(H.Clock.GetUtcNow());
    }

    [Fact]
    public async Task The_context_is_folded_away_and_says_what_will_be_read_and_unticking_leaves_none()
    {
        var always = await SourceAsync("Always", useForNewFeatures: true);
        var cut = await StartAsync();
        Chosen(cut, always.Id);

        var details = cut.Find("details.context-details");
        details.HasAttribute("open").ShouldBeFalse("only the title and the language are asked up front");
        details.QuerySelector("summary")!.TextContent.ShouldContain("Add context (optional)");
        cut.Find(".context-reads").TextContent.ShouldBe("Reads: Always");
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Trim() == "No context for now", "one button creates the feature");

        Tick(cut, always.Id, on: false);
        cut.WaitForAssertion(() => cut.Find(".context-reads").TextContent.ShouldBe("No context: Kvasir works from your answers."), Patience);
        await CreateFeatureAsync(cut);

        var stored = await CreatedAsync();
        stored.ContextSourceIds.ShouldBeEmpty();
        stored.NotesDate.ShouldBeNull();
    }

    [Fact]
    public async Task Same_context_as_an_earlier_feature_ticks_exactly_its_sources_that_still_exist()
    {
        var first = await SourceAsync("First");
        var second = await SourceAsync("Second");
        var other = await SourceAsync("Other", useForNewFeatures: true);
        var gone = await SourceAsync("Gone");
        await H.NewFeatureAsync("Locker sizes", s => s.ContextSourceIds = [first.Id, gone.Id, second.Id]);
        await H.Sources.DeleteAsync(gone.Id, Ct);

        var cut = await StartAsync();
        Chosen(cut, other.Id);
        var earlier = (await H.Store.ListAsync(Ct)).Single();
        await cut.Find("#same-context").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = earlier.Slug });

        cut.WaitForAssertion(() => Chosen(cut, first.Id, second.Id), Patience);
        await CreateFeatureAsync(cut);

        (await CreatedAsync()).ContextSourceIds.ShouldBe([first.Id, second.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task Sources_used_most_recently_are_listed_first()
    {
        await SourceAsync("Alpha");
        await SourceAsync("Beta", lastUsed: H.Clock.GetUtcNow().AddDays(-3));
        await SourceAsync("Gamma", lastUsed: H.Clock.GetUtcNow().AddDays(-1));

        var cut = await StartAsync();

        Listed(cut).ShouldBe(["Gamma", "Beta", "Alpha"]);
    }

    [Fact]
    public async Task Added_files_become_one_new_source_named_after_the_feature_that_the_feature_reads()
    {
        var cut = await StartAsync();

        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("Recipients forget parcels.", "interviews.txt"),
            InputFileContent.CreateFromText("Lockers fill up on Mondays.", "counts.md"));

        cut.WaitForAssertion(() => cut.FindAll(".context-added li").Count.ShouldBe(2), Patience);
        var source = (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem();
        source.Name.ShouldBe(Title);
        source.IsNotes.ShouldBeFalse("a new source is unreviewed");
        source.Documents.Select(d => d.Title).ShouldBe(["interviews.txt", "counts.md"]);
        cut.FindAll(".context-sources input").ShouldBeEmpty("the feature's own source is listed with what was added, not with what other features saved");

        await CreateFeatureAsync(cut);

        (await CreatedAsync()).ContextSourceIds.ShouldBe([source.Id]);
    }

    [Fact]
    public async Task A_link_to_a_public_page_goes_into_the_same_new_source_as_files()
    {
        A.CallTo(() => H.Web.ReadAsync(new Uri("https://example.org/lockers"), A<int>._, A<CancellationToken>._))
            .Returns(new WebPage("Locker sizes", "Most parcels fit the small locker.", false));
        var cut = await StartAsync();
        cut.WaitForAssertion(() => cut.FindAll("#context-link").ShouldHaveSingleItem(), Patience);
        cut.Find(".new-context .link-hint").TextContent.ShouldStartWith("Kvasir reads public web pages (https links).");

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("Recipients forget parcels.", "interviews.txt"));
        cut.WaitForAssertion(() => cut.FindAll(".context-added li").Count.ShouldBe(1), Patience);
        cut.Find("#context-link").Input("https://example.org/lockers");
        await cut.Find("form.link-add").SubmitAsync();
        cut.WaitForAssertion(() => cut.FindAll(".context-added li").Count.ShouldBe(2), Patience);
        cut.Find("#context-link").GetAttribute("value").ShouldBeNullOrEmpty("the field is emptied once the link was added");

        cut.Find("#context-link").Input("https://10.0.0.5/wiki");
        await cut.Find("form.link-add").SubmitAsync();
        cut.WaitForAssertion(() => cut.FindAll(".context-added li").Count.ShouldBe(3), Patience);
        cut.FindAll(".context-added li")[2].TextContent.ShouldContain("Kvasir only reads public web pages");
        cut.Find("#context-link").GetAttribute("value").ShouldBe("https://10.0.0.5/wiki");

        var source = (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem();
        source.Name.ShouldBe(Title);
        source.Items.Select(i => i.Kind).ShouldBe([SourceItemKinds.File, "web-page"]);
        source.Documents.Select(d => d.Title).ShouldBe(["interviews.txt", "Locker sizes"]);
        A.CallTo(() => H.Web.ReadAsync(A<Uri>._, A<int>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();

        await CreateFeatureAsync(cut);
        (await CreatedAsync()).ContextSourceIds.ShouldBe([source.Id]);
    }

    [Fact]
    public async Task Cancel_removes_a_source_the_step_made_only_while_nothing_could_be_added_to_it()
    {
        var cut = await StartAsync();
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("binary", "tool.exe"));
        cut.WaitForAssertion(() => cut.Find(".context-added li").TextContent.ShouldContain("tool.exe"), Patience);
        (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem().Items.ShouldBeEmpty();

        await ClickAsync(Button(cut, "Cancel"));

        cut.WaitForAssertion(() => cut.FindAll(".new-context").ShouldBeEmpty(), Patience);
        (await H.Sources.ListAsync(Ct)).ShouldBeEmpty();

        cut = await OpenStepAsync(cut, "Second try");
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("Recipients forget parcels.", "interviews.txt"));
        cut.WaitForAssertion(() => cut.Find(".context-added li").TextContent.ShouldContain("added"), Patience);
        await ClickAsync(Button(cut, "Cancel"));

        (await H.Sources.ListAsync(Ct)).ShouldHaveSingleItem().Name.ShouldBe("Second try", "a source with files is kept for later features");
        (await H.Store.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_picked_up_feature_reads_the_chosen_notes_in_its_very_first_turn()
    {
        var notes = await H.AddNotesAsync();
        ModelRequest? first = null;
        A.CallTo(() => H.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest request, CancellationToken _) =>
            {
                first ??= request;
                return Task.FromResult(new ModelReply(KvasirHarness.QuestionOnlyReply));
            });
        var cut = Render();
        await ClickAsync(Button(cut, "or pick up an existing feature"));
        cut.Find("#pick-up-input").Input("Parcel reminders\nRecipients forget to collect parcels.");
        await cut.Find("form.pick-up-text").SubmitAsync();
        cut.WaitForAssertion(() => cut.FindAll(".pick-up-role input").Count.ShouldBe(2), Patience);
        cut.FindAll(".pick-up-role input")[0].Change(true);
        cut.WaitForAssertion(() => cut.Find(".new-context").TextContent.ShouldContain(SampleNotes.SourceName), Patience);
        Chosen(cut);

        Tick(cut, notes.Id, on: true);
        await CreateFeatureAsync(cut);

        var stored = await CreatedAsync();
        stored.ContextSourceIds.ShouldBe([notes.Id], "the sources are on the feature before it opens");
        var workspace = H.NewWorkspace();
        (await workspace.LoadAsync(stored.Slug)).ShouldBeTrue();
        await workspace.FirstTurnIfNeededAsync();
        first.ShouldNotBeNull().SystemPrompt.ShouldContain(SampleNotes.Current);
    }
}
