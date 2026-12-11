using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class MarkdownDocumentTests
{
    private static string[] Lines(MarkdownDocument document) => document.ToMarkdown().ReplaceLineEndings("\n").Split('\n');

    [Fact]
    public void Blocks_are_written_with_one_blank_line_between_them()
    {
        var document = new MarkdownDocument()
            .Heading(1, "Title")
            .Paragraph("A paragraph.")
            .Paragraph("Nothing yet.", italic: true)
            .Bullets(["one", "two"])
            .Quote("First.", "Second.")
            .Heading(3, "Small");

        document.ToMarkdown().ReplaceLineEndings("\n").ShouldBe(
            "# Title\n\nA paragraph.\n\n_Nothing yet._\n\n- one\n- two\n\n> First.\n> Second.\n\n### Small\n");
    }

    [Fact]
    public void A_table_cell_can_neither_split_nor_end_the_cell_and_a_blank_stays_blank()
    {
        var document = new MarkdownDocument().Table(
            ["Question", "Who", "Answer"],
            [["A | B\nor C?", @"Back\slash", null], ["Plain", "", null]]);

        Lines(document).ShouldBe(
        [
            "| Question | Who | Answer |",
            "|---|---|---|",
            @"| A \| B or C? | Back\\slash | |",
            "| Plain |  | |",
            "",
        ]);
    }

    [Fact]
    public void A_table_of_names_and_values_has_an_empty_header_and_bold_names()
    {
        var document = new MarkdownDocument().Table(["", ""], [["Status", "Draft"], ["Owner", null]], boldFirstColumn: true);

        Lines(document).ShouldBe(["| | |", "|---|---|", "| **Status** | Draft |", "| **Owner** | |", ""]);
    }

    [Fact]
    public void A_heading_level_is_kept_between_one_and_three() =>
        new MarkdownDocument().Heading(7, "Deep").Blocks.ShouldHaveSingleItem().ShouldBe(new MarkdownHeading(3, "Deep"));
}

public sealed class PlanningPageTests
{
    [Fact]
    public void The_planning_page_holds_confirmed_lines_only_and_no_source_tags()
    {
        var session = new RenderedFilesTests().FullSession();

        var page = PlanningPage.Build(ConfirmedBrief.From(session)).ToMarkdown();

        page.ShouldContain("Fewer parcels go back to the carrier.");
        page.ShouldContain("It works well. (Tester note: Not observable.)");
        page.ShouldNotContain("A suggestion nobody accepted.");
        page.ShouldNotContain("A rejected goal.");
        page.ShouldNotContain("[A1]");
        page.ShouldContain("Touches the message provider. [IN-003]", Case.Sensitive, "a technical note keeps the note it cites");
    }

    [Fact]
    public void The_file_and_the_page_a_tool_creates_have_the_same_details_and_sections_in_the_same_order()
    {
        var brief = ConfirmedBrief.From(new RenderedFilesTests().FullSession());
        var page = ConfluencePageRenderer.Render(brief, "a1");
        var file = PlanningPage.Build(brief);

        var fileHeadings = file.Blocks.OfType<MarkdownHeading>().Where(h => h.Level == 2).Select(h => h.Text).ToList();
        var pageHeadings = System.Text.RegularExpressions.Regex.Matches(page, "<h2>(.*?)</h2>").Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();
        fileHeadings.ShouldBe(pageHeadings);

        var fileRows = file.Blocks.OfType<MarkdownTable>().First().Rows.Select(r => r[0] ?? "").ToList();
        var pageRows = System.Text.RegularExpressions.Regex.Matches(page, "<tr><th>(.*?)</th><td>").Select(m => m.Groups[1].Value).ToList();
        fileRows.ShouldBe(pageRows);
    }

    [Fact]
    public void The_planning_page_file_is_unchanged() =>
        RenderedFilesTests.Golden("planning-page.md", PlanningPage.Build(ConfirmedBrief.From(new RenderedFilesTests().FullSession())).ToMarkdown());

    [Fact]
    public void An_empty_brief_gives_a_page_that_says_what_is_not_covered_yet()
    {
        var page = PlanningPage.Build(ConfirmedBrief.From(TestData.NewSession())).ToMarkdown().ReplaceLineEndings("\n");

        page.ShouldStartWith("# Piece data in registration\n");
        page.ShouldNotContain("## ");
        page.ShouldContain("| **DOR level** | 0, missing: ");
        page.ShouldEndWith("_Not covered yet: Summary, Hypothesis, Problem & Context, Goals, Non-Goals, Acceptance Criteria / Deliverables, Solution Direction (requester), Alternatives Considered, Risks & Unknowns._\n");
    }

    [Fact]
    public void The_aha_file_holds_what_the_copy_blocks_hold()
    {
        var brief = ConfirmedBrief.From(new RenderedFilesTests().FullSession());
        var copy = AhaTextRenderer.Render(brief);

        var file = AhaTextRenderer.BuildDocument(brief).ToMarkdown();

        file.ShouldContain("# Piece data in registration");
        file.ShouldContain("Operators re-key piece weights from paper.");
        file.ShouldContain(copy.Hypothesis);
        foreach (var requirement in copy.Requirements)
        {
            file.ShouldContain($"### {requirement.Name}");
            file.ShouldContain(requirement.Description);
        }

        file.ShouldNotContain("A suggestion nobody accepted.");
        RenderedFilesTests.Golden("aha-feature.md", file);
    }

    [Fact]
    public void A_brief_file_name_is_a_plain_markdown_file_name()
    {
        BriefFileNames.IsValid("planning-page.md").ShouldBeTrue();
        foreach (var bad in new[] { "", " ", "notes.txt", "../brief.md", @"sub\page.md", "sub/page.md", "C:page.md", " page.md", "session.json" })
        {
            BriefFileNames.IsValid(bad).ShouldBeFalse(bad);
        }
    }
}

public sealed class FolderFeatureStoreFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualClock _clock = new(TestData.Start);
    private readonly BriefEditor _editor;
    private readonly SwitchedFile _extra = new("extra.md");
    private readonly FolderFeatureStore _store;

    public FolderFeatureStoreFilesTests()
    {
        _editor = new BriefEditor(_clock);
        _store = new FolderFeatureStore(_root, _clock, [new BriefFile(), new PlanningPageFile(), _extra]);
    }

    public void Dispose()
    {
        _store.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string PathOf(FeatureSession session, string file) => Path.Combine(_root, session.Slug, file);

    [Fact]
    public async Task Every_file_that_is_on_is_written_next_to_brief_md_and_kept_up_to_date()
    {
        var session = await _store.CreateAsync("Parcel reminders", null, Ct);

        File.Exists(PathOf(session, "brief.md")).ShouldBeTrue();
        File.ReadAllText(PathOf(session, "planning-page.md")).ShouldStartWith("# Parcel reminders");
        File.Exists(PathOf(session, "extra.md")).ShouldBeFalse();

        _editor.AddByRequester(session, BriefSection.Goals, null, "Fewer parcels go back.");
        await _store.SaveAsync(session, Ct);

        File.ReadAllText(PathOf(session, "planning-page.md")).ShouldContain("- Fewer parcels go back.");
    }

    [Fact]
    public async Task A_file_switched_off_is_removed_at_the_next_save_and_nothing_else_is_touched()
    {
        _extra.On = true;
        var session = await _store.CreateAsync("Parcel reminders", null, Ct);
        File.Exists(PathOf(session, "extra.md")).ShouldBeTrue();
        File.WriteAllText(PathOf(session, "my-notes.md"), "Mine.");

        _extra.On = false;
        await _store.SaveAsync(session, Ct);

        File.Exists(PathOf(session, "extra.md")).ShouldBeFalse();
        File.ReadAllText(PathOf(session, "my-notes.md")).ShouldBe("Mine.");
        File.Exists(PathOf(session, "planning-page.md")).ShouldBeTrue();
        Directory.GetFiles(Path.Combine(_root, session.Slug), "*.tmp").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_files_a_store_writes_follow_the_settings_read_at_each_save()
    {
        var settings = new KvasirSettings();
        using var store = new FolderFeatureStore(_root, _clock, [new SettingFile()], () => settings);
        var session = await store.CreateAsync("Parcel reminders", null, Ct);
        File.Exists(PathOf(session, "setting.md")).ShouldBeFalse();

        settings.Set("settingFile", "on");
        await store.SaveAsync(session, Ct);

        File.Exists(PathOf(session, "setting.md")).ShouldBeTrue();
    }

    [Fact]
    public void A_file_with_a_name_that_is_not_a_plain_markdown_name_is_refused()
    {
        Should.Throw<ArgumentException>(() => new FolderFeatureStore(_root, _clock, [new SwitchedFile(@"..\escape.md")]))
            .Message.ShouldContain("is not a file name Kvasir can write a brief file to");
    }

    [Fact]
    public async Task Brief_md_in_the_list_is_written_once_as_always()
    {
        var session = await _store.CreateAsync("Parcel reminders", null, Ct);

        File.ReadAllText(PathOf(session, "brief.md")).ShouldBe(BriefMarkdownRenderer.Render(session));
    }

    private sealed class SwitchedFile(string name) : IBriefFile
    {
        public bool On { get; set; }

        public string FileName => name;

        public string Title => "Extra";

        public string Description => "A file for the test.";

        public bool IsOn(KvasirSettings settings) => On;

        public MarkdownDocument Build(ConfirmedBrief brief) => new MarkdownDocument().Heading(1, brief.Title);
    }

    private sealed class SettingFile : IBriefFile
    {
        public string FileName => "setting.md";

        public string Title => "Setting";

        public string Description => "On when the settings say so.";

        public bool IsOn(KvasirSettings settings) => settings.Get("settingFile") is not null;

        public MarkdownDocument Build(ConfirmedBrief brief) => new MarkdownDocument().Heading(1, brief.Title);
    }
}
