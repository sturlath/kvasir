using FakeItEasy;
using Kvasir.AI.Interview;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Web.Modules;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// What every import goes through, whichever module it comes from: the imported text is material
/// to cite, and nothing of it is a brief line.
/// </summary>
public sealed class IdeaImporterTests : IDisposable
{
    private const string Title = "Parcel weight on the label";

    private readonly KvasirHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ImportedIdea Idea(
        string title = Title,
        string? link = "https://tracker.example.com/items/42",
        IReadOnlyDictionary<string, string>? data = null,
        params ImportedText[] texts) =>
        new(title, "item 42 from a tracker", texts.Length > 0 ? texts : [new("Summary", "Tracker 42", "IMPORTED-TEXT couriers weigh twice.")], link, data);

    [Fact]
    public async Task Every_imported_text_becomes_material_and_none_becomes_a_line()
    {
        var session = await _h.Importer.CreateAsync(
            Idea(texts: [new("Summary", "Tracker 42", "  IMPORTED-ONE  "), new("Notes", "Tracker 42 notes", "IMPORTED-TWO")]), Ct);

        var stored = await _h.StoredAsync(session.Slug);
        stored.Title.ShouldBe(Title);
        stored.ImportedFrom.ShouldBe("item 42 from a tracker");
        stored.Materials.Select(m => (m.Id, m.Kind, m.Title, m.Origin, m.Text)).ShouldBe(
        [
            ("M1", MaterialKinds.Imported, "Summary", "Tracker 42", "IMPORTED-ONE"),
            ("M2", MaterialKinds.Imported, "Notes", "Tracker 42 notes", "IMPORTED-TWO"),
        ]);
        stored.Materials.ShouldAllBe(m => m.AddedAt == KvasirHarness.Start);
        stored.Items.ShouldAllBe(i => i.Field == HeaderField.FeatureLink);
        stored.Answers.ShouldNotContain(a => a.Text.Contains("IMPORTED", StringComparison.Ordinal));

        var brief = BriefMarkdownRenderer.Render(ConfirmedBrief.From(stored));
        brief.ShouldNotContain("IMPORTED");
        _h.BriefOnDisk(session.Slug).ShouldNotContain("IMPORTED");
    }

    [Fact]
    public async Task The_interview_opens_by_saying_what_was_imported_and_that_nothing_counts_yet()
    {
        var session = await _h.Importer.CreateAsync(Idea(), Ct);
        var workspace = _h.NewWorkspace();

        (await workspace.LoadAsync(session.Slug)).ShouldBeTrue();

        var opening = workspace.Session!.Conversation.Single().Text;
        opening.ShouldStartWith("You imported item 42 from a tracker.");
        opening.ShouldContain("Nothing from it counts until you accept it.");
        InterviewEngine.NeedsFirstTurn(workspace.Session).ShouldBeTrue();
        A.CallTo(_h.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_link_is_recorded_as_the_requesters_own_and_shown_in_the_brief()
    {
        var session = await _h.Importer.CreateAsync(Idea(), Ct);

        var stored = await _h.StoredAsync(session.Slug);
        var link = stored.Items.ShouldHaveSingleItem();
        link.Field.ShouldBe(HeaderField.FeatureLink);
        link.Status.ShouldBe(ItemStatus.Confirmed);
        link.Origin.ShouldBe(ItemOrigin.RequesterEdit);
        link.Text.ShouldBe("https://tracker.example.com/items/42");
        _h.BriefOnDisk(session.Slug).ShouldContain("| **Feature link** | https://tracker.example.com/items/42 |");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://tracker.example.com/items/42")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:secret@tracker.example.com/items/42")]
    [InlineData("items/42")]
    public async Task A_link_that_is_not_a_plain_https_address_is_left_out(string? link)
    {
        var session = await _h.Importer.CreateAsync(Idea(link: link), Ct);

        var stored = await _h.StoredAsync(session.Slug);
        stored.Items.ShouldBeEmpty();
        stored.Header(HeaderField.FeatureLink).ShouldBeNull();
        stored.Materials.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task What_a_module_wants_kept_is_kept_with_the_feature()
    {
        var session = await _h.Importer.CreateAsync(Idea(data: new Dictionary<string, string> { ["trackerKey"] = "42" }), Ct);

        var stored = await _h.StoredAsync(session.Slug);
        stored.Extra("trackerKey").ShouldBe("42");
        File.ReadAllText(Path.Combine(_h.FeaturesFolder, session.Slug, "session.json")).ShouldContain("\"trackerKey\": \"42\"");
    }

    [Theory]
    [InlineData("title")]
    [InlineData("Title")]
    [InlineData("items")]
    [InlineData("revision")]
    [InlineData("publishAttempts")]
    public async Task A_module_cannot_keep_a_value_under_one_of_the_features_own_names(string name)
    {
        var idea = Idea(data: new Dictionary<string, string> { [name] = "[]" });

        var error = await Should.ThrowAsync<ArgumentException>(() => _h.Importer.CreateAsync(idea, Ct));

        error.Message.ShouldContain(name);
        (await _h.Store.ListAsync(Ct)).ShouldBeEmpty("the name is checked before anything is created");
    }

    [Fact]
    public async Task Long_text_is_cut_and_only_the_first_texts_are_kept()
    {
        var texts = Enumerable.Range(1, IdeaImporter.MaxTexts + 5)
            .Select(i => new ImportedText($"Text {i}", "Tracker 42", i == 1 ? new string('d', IdeaImporter.MaxMaterialChars + 500) : $"Text {i}."))
            .ToArray();

        var session = await _h.Importer.CreateAsync(Idea(texts: texts), Ct);

        var materials = (await _h.StoredAsync(session.Slug)).Materials;
        var parts = IdeaImporter.MaxMaterialChars / InterviewEngine.MaxMaterialCharsInState;
        materials.Count.ShouldBe(IdeaImporter.MaxTexts);
        materials.Take(parts).Sum(m => m.Text!.Length).ShouldBe(IdeaImporter.MaxMaterialChars);
        materials[0].Title.ShouldBe($"Text 1 (part 1 of {parts})");
        materials[^1].Title.ShouldBe($"Text {IdeaImporter.MaxTexts - parts + 1}");
    }

    [Fact]
    public async Task A_long_text_is_kept_as_parts_the_interviewer_reads_whole()
    {
        var paragraphs = Enumerable.Range(1, 60).Select(i => $"Paragraph {i}: " + string.Join(' ', Enumerable.Repeat("word", 40)));
        var text = string.Join("\n\n", paragraphs);

        var session = await _h.Importer.CreateAsync(Idea(texts: [new ImportedText("Pasted text", "Pasted by you", text)]), Ct);

        var materials = (await _h.StoredAsync(session.Slug)).Materials;
        materials.Count.ShouldBeGreaterThan(1);
        materials.ShouldAllBe(m => m.Text!.Length <= InterviewEngine.MaxMaterialCharsInState);
        materials.ShouldAllBe(m => m.Text!.StartsWith("Paragraph ", StringComparison.Ordinal), "a part starts at a paragraph");
        materials[1].Title.ShouldBe($"Pasted text (part 2 of {materials.Count})");
        string.Join("\n\n", materials.Select(m => m.Text)).ShouldBe(text, "nothing is lost between the parts");
    }

    [Fact]
    public async Task Empty_texts_become_no_material_and_an_import_with_none_starts_like_any_other_feature()
    {
        var session = await _h.Importer.CreateAsync(Idea(texts: [new("Summary", "Tracker 42", "  "), new("Notes", "Tracker 42", null)]), Ct);

        var stored = await _h.StoredAsync(session.Slug);
        stored.Materials.ShouldBeEmpty();
        stored.HasImportedText.ShouldBeFalse();
        InterviewEngine.NeedsFirstTurn(stored).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_import_without_a_title_is_refused_and_creates_nothing(string title)
    {
        await Should.ThrowAsync<ArgumentException>(() => _h.Importer.CreateAsync(Idea(title: title), Ct));

        (await _h.Store.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Importing_calls_no_tool_and_no_AI()
    {
        await _h.Importer.CreateAsync(Idea(), Ct);

        A.CallTo(_h.Model).MustNotHaveHappened();
        A.CallTo(_h.Aha).MustNotHaveHappened();
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        A.CallTo(_h.Secrets).MustNotHaveHappened();
    }
}
