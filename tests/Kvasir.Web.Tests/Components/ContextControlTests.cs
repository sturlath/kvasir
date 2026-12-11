using AngleSharp.Dom;
using Bunit;
using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.TestSupport;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>The "Context" line under a feature's title: what the feature reads, and the button that opens its context panel.</summary>
public sealed class ContextControlTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private IRenderedComponent<ContextControl> Render(FeatureWorkspace workspace)
    {
        H.UseModules(Context.Services);
        return Context.Render<ContextControl>(p => p.Add(x => x.Workspace, workspace));
    }

    private static string Summary(IRenderedComponent<ContextControl> cut) =>
        string.Join(" ", cut.Find(".context-control > .muted").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private Task<ContextSource> PlainSourceAsync(string name) =>
        SampleNotes.AddAsync(H.Sources, name, [("research.txt", "What we heard from the depots.")], H.Clock.GetUtcNow(), Ct, isNotes: false);

    [Fact]
    public async Task A_feature_without_context_says_none_and_Manage_opens_its_panel()
    {
        var workspace = await OpenAsync();
        var cut = Render(workspace);

        Summary(cut).ShouldBe("Context: none");
        cut.FindAll("#context-panel").ShouldBeEmpty();
        cut.FindAll("a[href^='/settings']").ShouldBeEmpty("context is managed in the feature, not in Settings");

        await ClickAsync(Button(cut, "Manage"));

        cut.WaitForAssertion(() => cut.FindAll("#import-source").ShouldNotBeEmpty(), Patience);
        Button(cut, "Close").GetAttribute("aria-expanded").ShouldBe("true");
        ShouldNameNoTool(cut.Find(".context-control").TextContent, "The context line");

        await ClickAsync(Button(cut, "Close"));

        cut.FindAll("#context-panel").ShouldBeEmpty();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(true, true, "Context: reference notes + 1 other source")]
    [InlineData(true, false, "Context: reference notes")]
    [InlineData(false, true, "Context: 1 source")]
    public async Task The_line_says_what_the_feature_reads(bool withNotes, bool withResearch, string expected)
    {
        var notes = await H.AddNotesAsync();
        var research = await PlainSourceAsync("Research");
        await PlainSourceAsync("Something else");
        var workspace = await OpenAsync(session => session.ContextSourceIds =
            [.. new[] { withNotes ? notes.Id : null, withResearch ? research.Id : null }.OfType<string>()]);

        var cut = Render(workspace);

        Summary(cut).ShouldBe(expected);
        cut.FindAll(".context-control .warn-text").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_source_deleted_from_another_feature_is_no_longer_counted()
    {
        var notes = await H.AddNotesAsync();
        var research = await PlainSourceAsync("Research");
        var workspace = await OpenAsync(session => session.ContextSourceIds = [notes.Id, research.Id]);
        var cut = Render(workspace);
        Summary(cut).ShouldBe("Context: reference notes + 1 other source");

        // The user deletes the notes from another feature, in another tab, and comes back to this one.
        await H.Sources.DeleteAsync(notes.Id, Ct);
        await ClickAsync(Button(cut, "Manage"));

        cut.WaitForAssertion(() => Summary(cut).ShouldBe("Context: 1 source"), Patience);
        cut.WaitForAssertion(() => cut.FindAll("article.source-card").Select(c => c.QuerySelector("h4")!.TextContent.Trim()).ShouldBe(["Research"]), Patience);
    }

    [Fact]
    public async Task Notes_that_cannot_be_cited_are_named_with_the_reason()
    {
        var twice = await SampleNotes.AddAsync(
            H.Sources,
            "Handbook",
            [("one.md", "### AB-001 First\n- Status: current\n\nOne thing."), ("two.md", "### AB-001 Second\n- Status: planned\n\nAnother thing.")],
            H.Clock.GetUtcNow(),
            Ct);
        var big = await SampleNotes.AddAsync(
            H.Sources,
            "Long read",
            [("long.md", "### LR-001 Long\n- Status: current\n\n" + new string('x', ContextLimits.MaxAlwaysReadChars))],
            H.Clock.GetUtcNow(),
            Ct);
        var workspace = await OpenAsync(session => session.ContextSourceIds = [twice.Id, big.Id]);
        var cut = Render(workspace);

        cut.Find(".context-control > .warn-text").TextContent.ShouldBe("Some notes are not read on every turn.");

        await ClickAsync(Button(cut, "Manage"));

        cut.WaitForAssertion(() => cut.FindAll("#import-source").ShouldNotBeEmpty(), Patience);
        var warnings = cut.FindAll(".context-panel > .warn-text").Select(p => string.Join(" ", p.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).ToList();
        warnings.ShouldBe(
        [
            "These notes did not fit in what Kvasir reads on every turn, so no line can cite them: Long read: long.md. Kvasir can still look them up as unreviewed documents.",
            "These ids stand for more than one note, so no line can cite them: AB-001.",
        ]);
    }
}

/// <summary>Where a line came from, as the small tags next to it.</summary>
public sealed class SourceTagsTests : ComponentTestBase
{
    private IRenderedComponent<SourceTags> Render(FeatureSession session, BriefItem item) =>
        Context.Render<SourceTags>(p => p.Add(x => x.Session, session).Add(x => x.Item, item));

    private static List<(string Id, string Class, string? Title)> Tags(IRenderedComponent<SourceTags> cut) =>
        [.. cut.FindAll(".source-tags .tag").Select(t => (t.TextContent, t.ClassName!.Replace("tag ", "", StringComparison.Ordinal), t.GetAttribute("title")))];

    [Fact]
    public async Task An_answer_some_material_and_a_note_each_get_their_own_tag()
    {
        var notes = await H.AddNotesAsync();
        var session = await H.NewFeatureAsync(setup: s => s.ContextSourceIds = [notes.Id]);
        var answerId = H.Suggest(session, BriefSection.Goals, "A first line.").SourceIds.Single();
        session.Materials.Add(new Material
        {
            Id = "M1",
            Kind = MaterialKinds.SourceDocument,
            Title = "research.txt",
            Origin = "research.txt",
            Text = "What we heard from the depots.",
            AddedAt = H.Clock.GetUtcNow(),
        });
        var context = await H.Contexts.LoadAsync(session, Ct);
        context.Remember(session, [SampleNotes.Planned], H.Clock.GetUtcNow());
        var item = H.Editor.AddSuggestion(session, BriefSection.Goals, null, "A line with three sources.", [answerId, "M1", SampleNotes.Planned]);

        var cut = Render(session, item);

        var tags = Tags(cut);
        tags.Select(t => (t.Id, t.Class)).ShouldBe([(answerId, "tag-answer"), ("M1", "tag-material"), (SampleNotes.Planned, "tag-claim")]);
        tags[0].Title.ShouldBe("Your answer: The requester's own words.");
        tags[1].Title.ShouldBe("Imported, unreviewed: research.txt (research.txt)");
        var cited = session.FindCitedNote(SampleNotes.Planned).ShouldNotBeNull();
        tags[2].Title.ShouldBe($"Reference note {SampleNotes.Planned}: {cited.Title} (planned, from Parcel lockers: overview.md)");
    }

    [Fact]
    public async Task A_note_cited_before_notes_were_kept_with_the_feature_is_still_shown_as_a_note()
    {
        var session = await H.NewFeatureAsync();
        var item = H.Editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "An older technical note.", ["PLAT-021"]);

        var cut = Render(session, item);

        Tags(cut).ShouldBe([("PLAT-021", "tag-claim", "Reference note PLAT-021")]);
    }

    [Fact]
    public async Task What_a_tag_shows_is_text_and_never_markup()
    {
        var session = await H.NewFeatureAsync();
        session.CitedNotes =
        [
            new CitedNote { Id = "AB-001", Title = "<img src=x onerror=alert(1)>", Status = "current", Text = "Text.", Source = "\"><script>x</script>", At = H.Clock.GetUtcNow() },
        ];
        var item = H.Editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "A note.", ["AB-001"]);

        var cut = Render(session, item);

        cut.FindAll("img, script").ShouldBeEmpty();
        Tags(cut).Single().Title.ShouldBe("Reference note AB-001: <img src=x onerror=alert(1)> (current, from \"><script>x</script>)");
    }
}

/// <summary>Context used to be a page of its own, then part of Settings. An old link to it lands on the board.</summary>
public sealed class ContextPageTests : ComponentTestBase
{
    [Fact]
    public void The_old_context_address_goes_to_the_board()
    {
        var navigation = Context.Services.GetRequiredService<NavigationManager>();

        Context.Render<ContextPage>();

        navigation.Uri.ShouldBe(navigation.BaseUri);
    }
}
