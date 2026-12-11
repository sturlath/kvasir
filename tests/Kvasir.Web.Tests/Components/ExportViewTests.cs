using AngleSharp.Dom;
using Bunit;
using FakeItEasy;
using Kvasir.Core.Model;
using Kvasir.Integrations;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

public sealed class ExportViewTests : ComponentTestBase
{
    private const string ConfirmedText = "Operators see the weight from the scale on screen.";
    private const string SuggestedText = "SUGGESTED-ONLY the weight is also printed on the label.";
    private const string OwnLink = "https://tracker.example.com/items/42";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly List<BriefSection> _askedAbout = [];
    private readonly List<string?> _chosen = [];
    private bool _wired;

    private Task<FeatureWorkspace> FeatureAsync(int suggestions = 1, Action<FeatureSession>? more = null) => OpenAsync(session =>
    {
        H.Confirm(session, BriefSection.Goals, ConfirmedText);
        for (var i = 0; i < suggestions; i++)
        {
            H.Suggest(session, BriefSection.Goals, $"{SuggestedText} ({i})");
        }

        session.Gaps.Runs = 1;
        session.Gaps.Findings.Add(new GapFinding { Id = "G1", Lens = Lenses.Scope, Problem = "Too big.", Question = "What is left out?", Run = 1 });
        more?.Invoke(session);
    });

    /// <summary>Shows the step and waits until it has looked up which places this user can use.</summary>
    private IRenderedComponent<ExportView> Render(FeatureWorkspace workspace, string? place = null)
    {
        if (!_wired)
        {
            H.UseModules(Context.Services);
            _wired = true;
        }

        var cut = Context.Render<ExportView>(p => p
            .Add(x => x.Workspace, workspace)
            .Add(x => x.Place, place)
            .Add(x => x.PlaceChanged, EventCallback.Factory.Create<string?>(this, _chosen.Add))
            .Add(x => x.OnAskAbout, EventCallback.Factory.Create<BriefSection>(this, _askedAbout.Add)));
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Looking at what you have connected"), Patience);
        return cut;
    }

    private async Task<IRenderedComponent<ExportView>> OpenConfluenceAsync(FeatureWorkspace workspace)
    {
        var cut = Render(workspace);
        await ShareAsAsync(cut, ConfluenceConnection.ModuleId);
        cut.WaitForAssertion(() => Button(cut, "Create page").ShouldNotBeNull(), Patience);
        return cut;
    }

    /// <summary>The tabs under "Also send to".</summary>
    private static List<string> Tabs(IRenderedComponent<ExportView> cut) => [.. cut.FindAll("[role=tab]").Select(t => t.TextContent.Trim())];

    /// <summary>The ways to share the brief that the step offers, by their labels.</summary>
    private static List<string> Choices(IRenderedComponent<ExportView> cut) => [.. cut.FindAll("fieldset.share-choice label strong").Select(s => s.TextContent.Trim())];

    private static IElement Ask(IRenderedComponent<ExportView> cut, string about) =>
        cut.FindAll("button").Single(b => b.GetAttribute("aria-label") == $"Ask me about {about}");

    // ---- The step itself

    [Fact]
    public async Task The_gate_says_how_ready_the_brief_is_and_what_is_still_open()
    {
        var cut = Render(await FeatureAsync());

        var gate = cut.FindAll(".gate-list li").Select(li => li.TextContent.Trim()).ToList();
        gate[0].ShouldStartWith("Readiness: DOR 0. Still missing:");
        gate[0].ShouldContain("a hypothesis");
        gate[0].ShouldContain("the problem and its context");
        gate[1].ShouldStartWith("Planning parts: 1 of 4. Not covered: non-goals, risks and unknowns, deliverables.");
        gate[2].ShouldBe("1 reader finding is still open.");
        gate[3].ShouldBe("No critics were asked.");
        gate[4].ShouldBe("1 suggested line is not accepted yet. Only accepted lines are exported.");
    }

    [Fact]
    public async Task The_gate_tells_skipped_critic_questions_from_the_ones_never_asked()
    {
        static ChallengeQuestion Question(int n, ChallengeStatus status, ChallengeOutcome? outcome = null) => new()
        {
            Id = $"CH{n}", Critic = Critics.Finance, Ask = $"Question {n}?", Status = status, Outcome = outcome, Round = 1,
        };

        var stopped = Render(await FeatureAsync(more: session =>
        {
            session.Challenge.Rounds = 1;
            session.Challenge.Questions.AddRange(
            [
                Question(1, ChallengeStatus.Answered, ChallengeOutcome.AcceptedConsequence),
                Question(2, ChallengeStatus.Skipped),
                Question(3, ChallengeStatus.NotAsked),
                Question(4, ChallengeStatus.NotAsked),
            ]);
        }));

        stopped.FindAll(".gate-list li")[3].TextContent.Trim().ShouldBe("Critic questions answered: 1; skipped: 1; not asked: 2.");
    }

    [Fact]
    public async Task The_gate_says_nothing_about_unasked_questions_when_every_one_came_up()
    {
        var cut = Render(await FeatureAsync(more: session =>
        {
            session.Challenge.Rounds = 1;
            session.Challenge.Questions.Add(new ChallengeQuestion
            {
                Id = "CH1", Critic = Critics.Finance, Ask = "Question 1?", Status = ChallengeStatus.Skipped, Round = 1,
            });
        }));

        cut.FindAll(".gate-list li")[3].TextContent.Trim().ShouldBe("Critic questions answered: 0; skipped: 1.");
    }

    [Fact]
    public async Task The_gate_counts_every_suggestion_that_is_not_accepted()
    {
        var cut = Render(await FeatureAsync(suggestions: 3));

        cut.FindAll(".gate-list li")[^1].TextContent.Trim()
            .ShouldBe("3 suggested lines are not accepted yet. Only accepted lines are exported.");
    }

    [Fact]
    public async Task With_no_tool_connected_the_step_asks_how_to_share_and_names_no_tool_but_the_page_it_offers()
    {
        // The EGM hand-over has nothing to connect, so it is on until it is switched off.
        Kvasir.Web.Modules.Egm.EgmSettings.SetFile(H.Settings.Current, on: false);
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        cut.Find("h2").TextContent.ShouldBe("Export");
        cut.Find("#export-where").TextContent.ShouldBe("How do you want to share the brief?");
        Choices(cut).ShouldBe(["As files", "As a Confluence page"], "a page is offered also before it is connected");
        SharedAs(cut).ShouldBe(FilesPlace, "the files are shown first, since every brief has them");
        (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).ShareAs.ShouldBeNull("showing the files is not a choice, so nothing is stored");
        Tabs(cut).ShouldBeEmpty();
        cut.Markup.ShouldContain("Your brief as Markdown files.");

        await ShareAsAsync(cut, FilesPlace);

        var step = cut.Find("section.stage-view");
        step.TextContent.ShouldContain("Your brief as Markdown files.");
        step.QuerySelector(".connect-hint").ShouldNotBeNull().TextContent.ShouldContain("To send the brief somewhere else, connect a tool in Settings.");
        step.QuerySelectorAll("a[href='/settings']").ShouldHaveSingleItem().TextContent.ShouldBe("Open Settings");
        ShouldNameNoTool(step.TextContent.Replace(cut.Find("fieldset.share-choice").TextContent, "", StringComparison.Ordinal), "The Export step");
        (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).ShareAs.ShouldBe(FilesPlace, "the choice is kept with the feature");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task With_both_tools_connected_the_step_offers_two_ways_and_Aha_and_opens_none_of_them_by_itself()
    {
        H.ConnectAha().ConnectConfluence();

        var cut = Render(await FeatureAsync());

        Choices(cut).ShouldBe(["As files", "As a Confluence page"]);
        SharedAs(cut).ShouldBe(FilesPlace, "the files are shown, which send nothing");
        Tabs(cut).ShouldBe(["To Aha"]);
        cut.FindAll("[role=tab].tab-on").ShouldBeEmpty();
        cut.Markup.ShouldNotContain("Kvasir never writes to Aha itself.", customMessage: "the Aha tab stays closed");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task An_account_name_is_enough_for_the_Aha_tab_because_Kvasir_only_fills_text_to_copy()
    {
        H.ConnectAha(withKey: false);

        var cut = Render(await FeatureAsync());

        Tabs(cut).ShouldBe(["To Aha"]);
        A.CallTo(H.Secrets).MustNotHaveHappened();
    }

    // ---- Download

    [Fact]
    public async Task The_download_holds_accepted_lines_only()
    {
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        await ShareAsAsync(cut, FilesPlace);

        SharedAs(cut).ShouldBe(FilesPlace);
        cut.Markup.ShouldContain("Your brief as Markdown files.");

        await ClickAsync(FileButton(cut, "brief.md", "Download"));

        var download = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.download");
        download.Arguments[0].ShouldBe($"{workspace.Session.ShouldNotBeNull().Slug}-brief.md");
        var file = download.Arguments[1].ShouldBeOfType<string>();
        file.ShouldContain(ConfirmedText);
        file.ShouldNotContain("SUGGESTED-ONLY");
        _chosen.ShouldBeEmpty("how the brief is shared is kept with the feature, not by the page");
    }

    [Fact]
    public async Task Files_names_no_folder_when_the_features_are_kept_for_an_account_and_not_in_a_folder()
    {
        var workspace = await FeatureAsync();
        await workspace.SetShareAsAsync(FilesPlace);
        // What a server's store puts there: it names whose feature it is, not a place on a disk.
        workspace.Session.ShouldNotBeNull().StoreLocation = "account:someone";
        var cut = Render(workspace);

        cut.FindAll("li.brief-file code").Select(c => c.TextContent).ShouldContain("brief.md");
        var tab = cut.Find(".stage-view").TextContent;
        tab.ShouldNotContain("feature's folder");
        tab.ShouldNotContain("account:");
    }

    [Fact]
    public async Task Files_offers_the_brief_and_the_planning_page_to_read_copy_and_download_and_names_no_tool()
    {
        var workspace = await FeatureAsync();
        var cut = Render(workspace);
        await ShareAsAsync(cut, FilesPlace);

        cut.FindAll("li.brief-file code").Select(c => c.TextContent).ShouldBe(["brief.md", "planning-page.md"]);
        cut.Find(".stage-view").TextContent.ShouldContain(Path.Combine(H.FeaturesFolder, workspace.Session.ShouldNotBeNull().Slug));
        ShouldNameNoTool(cut.Find(".brief-files").TextContent, "The Files tab");
        cut.FindAll(".md-view").ShouldBeEmpty("a file is only shown when asked for");

        await ClickAsync(FileButton(cut, "planning-page.md", "Show"));

        var view = FileRow(cut, "planning-page.md").QuerySelector(".md-view").ShouldNotBeNull();
        view.QuerySelector("h3")!.TextContent.ShouldBe(workspace.Session.Title);
        view.QuerySelectorAll("h4").Select(h => h.TextContent).ShouldContain("Goals");
        view.TextContent.ShouldContain(ConfirmedText);
        view.TextContent.ShouldNotContain("SUGGESTED-ONLY");

        await ClickAsync(FileButton(cut, "planning-page.md", "Copy"));
        await ClickAsync(FileButton(cut, "planning-page.md", "Download"));

        var copied = Context.JSInterop.Invocations.First(i => i.Identifier == "kvasir.copyText").Arguments.ShouldHaveSingleItem().ShouldBeOfType<string>();
        copied.ShouldContain($"- {ConfirmedText}");
        var download = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.download");
        download.Arguments[0].ShouldBe($"{workspace.Session.Slug}-planning-page.md");
        download.Arguments[1].ShouldBe(copied);
        File.ReadAllText(Path.Combine(H.FeaturesFolder, workspace.Session.Slug, "planning-page.md")).ShouldContain($"- {ConfirmedText}");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Copy_with_formatting_gives_the_page_as_formatted_text_with_the_markdown_beside_it()
    {
        const string hostile = "<script>alert(1)</script> & more";
        var workspace = await FeatureAsync(more: s => H.Confirm(s, BriefSection.NonGoals, hostile));
        var cut = Render(workspace);
        await ShareAsAsync(cut, FilesPlace);

        await ClickAsync(FileButton(cut, "planning-page.md", "Copy with formatting"));

        var copied = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.copyHtml").Arguments;
        var html = copied[0].ShouldBeOfType<string>();
        html.ShouldContain($"<li>{ConfirmedText}</li>");
        html.ShouldContain("<li>&lt;script&gt;alert(1)&lt;/script&gt; &amp; more</li>");
        html.ShouldNotContain("<script>");
        html.ShouldNotContain("SUGGESTED-ONLY");
        copied[1].ShouldBeOfType<string>().ShouldContain($"- {ConfirmedText}", customMessage: "places that take no formatting get the Markdown");
        FileButton(cut, "planning-page.md", "Copy").GetAttribute("title").ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Text_that_looks_like_markup_is_shown_as_text()
    {
        const string hostile = "<script>alert(1)</script> and **bold** and <b>tag</b>";
        var cut = Render(await FeatureAsync(more: s => H.Confirm(s, BriefSection.NonGoals, hostile)));
        await ShareAsAsync(cut, FilesPlace);

        await ClickAsync(FileButton(cut, "brief.md", "Show"));

        var view = cut.Find(".md-view");
        view.QuerySelectorAll("script, b, strong").ShouldBeEmpty();
        view.QuerySelectorAll("li").Select(li => li.TextContent).ShouldContain(t => t.StartsWith(hostile, StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_the_aha_file_switched_on_and_aha_not_connected_files_holds_it_and_nothing_is_sent()
    {
        Kvasir.Web.Modules.Aha.AhaSettings.SetFile(H.Settings.Current, on: true);
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        Tabs(cut).ShouldBeEmpty();
        await ShareAsAsync(cut, FilesPlace);

        cut.FindAll("li.brief-file code").Select(c => c.TextContent).ShouldBe(["brief.md", "planning-page.md", "aha-feature.md"]);
        await ClickAsync(FileButton(cut, "aha-feature.md", "Show"));
        FileRow(cut, "aha-feature.md").QuerySelector(".md-view")!.TextContent.ShouldContain(ConfirmedText);
        File.Exists(Path.Combine(H.FeaturesFolder, workspace.Session.ShouldNotBeNull().Slug, "aha-feature.md")).ShouldBeTrue();
        A.CallTo(H.Aha).MustNotHaveHappened();
    }

    // ---- The handover to developers

    private async Task<(FeatureWorkspace Workspace, IRenderedComponent<ExportView> Cut)> HandoverAsync()
    {
        Kvasir.Web.Modules.Egm.EgmSettings.SetFile(H.Settings.Current, on: true);
        var workspace = await FeatureAsync();
        var cut = Render(workspace);
        cut.WaitForAssertion(() => cut.Find(".handover-card"), Patience);
        return (workspace, cut);
    }

    private static IElement CardButton(IRenderedComponent<ExportView> cut, string text) =>
        cut.Find(".handover-card").QuerySelectorAll("button").Single(b => b.TextContent.Trim() == text);

    private static string Status(IRenderedComponent<ExportView> cut) => cut.Find(".handover-status").TextContent.Trim();

    private static string Day(DateTimeOffset at) => at.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task The_developers_design_is_kept_with_the_feature_shown_as_it_came_and_never_in_a_file_of_the_brief()
    {
        var (workspace, cut) = await HandoverAsync();
        const string design = "# Pickup design\n\nRecipients pay <b>€7</b> by card.";

        cut.Find(".design-paste textarea").Input(design);
        await ClickAsync(cut.Find(".design-paste").QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Add"));

        cut.WaitForAssertion(() => cut.Find(".design-name").TextContent.ShouldBe("Pasted design"), Patience);
        var session = workspace.Session.ShouldNotBeNull();
        session.Design.ShouldNotBeNull().Text.ShouldBe(design);
        await ClickAsync(cut.Find(".design-panel").QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Show"));
        cut.Find(".design-text").TextContent.ShouldBe(design, "shown as text, never as markup");
        cut.Find(".design-panel").InnerHtml.ShouldNotContain("<b>€7</b>");
        cut.FindAll(".confluence-design").ShouldBeEmpty("a tool is offered for the design only once it is connected");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(H.FeaturesFolder, session.Slug), "*.md"))
        {
            File.ReadAllText(file).ShouldNotContain("€7", customMessage: Path.GetFileName(file));
        }

        await ClickAsync(cut.Find(".design-panel").QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Remove"));
        cut.WaitForAssertion(() => workspace.Session!.Design.ShouldBeNull(), Patience);
        cut.Find(".design-panel .design-paste");
    }

    [Fact]
    public async Task With_Confluence_connected_the_design_can_go_on_a_page_of_its_own_only_on_the_users_press()
    {
        H.ConnectConfluence();
        var (workspace, cut) = await HandoverAsync();

        cut.Find(".design-paste textarea").Input("# Pickup design");
        await ClickAsync(cut.Find(".design-paste").QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Add"));

        // The feature has no page of its own yet, so there is nowhere to put the design, and nothing was sent.
        cut.WaitForAssertion(() => cut.Find(".confluence-design .design-page-problem").TextContent
            .ShouldBe(Kvasir.Web.Modules.Confluence.ConfluenceDesignPublisher.NoBriefPage), Patience);
        cut.FindAll("#design-page").ShouldBeEmpty();
        H.Confluence.CreatePageCalls().MustNotHaveHappened();
        A.CallTo(() => H.Confluence.UpdatePageAsync(A<Kvasir.Integrations.ConfluenceCredential>._, A<string>._, A<string>._, A<string>._, A<int>._, A<string?>._, A<CancellationToken>._))
            .MustNotHaveHappened();
        workspace.Session.ShouldNotBeNull().Design.ShouldNotBeNull();

        // Once the brief's own page is created, the design panel reads again and offers the button.
        var pages = new Dictionary<string, ConfluencePage>();
        H.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            var id = (801 + pages.Count).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Task.FromResult(pages[id] = ConfluenceCalls.Page(id, call.GetArgument<string>(3)!, call.GetArgument<string>(4)!));
        });
        H.Confluence.GetPageCalls().ReturnsLazily(call => Task.FromResult(pages.GetValueOrDefault(call.GetArgument<string>(1)!)));
        await cut.InvokeAsync(() => workspace.PublishAsync(H.Publisher));
        workspace.LastPublish().ShouldNotBeNull().Url.ShouldNotBeNull();
        cut.Render(); // The feature page renders again on every change of the workspace.
        cut.WaitForAssertion(() => cut.Find("#design-page").TextContent.Trim().ShouldBe("Put the design on a Confluence page"), Patience);
        A.CallTo(() => H.Confluence.CreatePageAsync(A<ConfluenceCredential>._, A<string>._, "801", A<string>._, A<string>._, A<CancellationToken>._))
            .MustNotHaveHappened();

        await ClickFreshAsync(() => cut.Find("#design-page"));

        A.CallTo(() => H.Confluence.CreatePageAsync(A<ConfluenceCredential>._, A<string>._, "801", A<string>._, A<string>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
        cut.WaitForAssertion(() => cut.Find(".design-page-same"), Patience);
    }

    [Fact]
    public async Task With_the_egm_file_switched_on_a_card_hands_over_the_concept_brief_and_files_no_longer_lists_it()
    {
        var (workspace, cut) = await HandoverAsync();

        var card = cut.Find("#handover .handover-card");
        card.QuerySelector("h3")!.TextContent.ShouldBe("Hand over to developers");
        card.TextContent.ShouldContain("concepts_brief.md");
        card.QuerySelector(".handover-command > code")!.TextContent.ShouldBe("/egm:egm-draft concepts_brief.md");
        Status(cut).ShouldBe("Not handed over yet");
        Tabs(cut).ShouldBeEmpty("the file is no place to send to");

        await ClickAsync(CardButton(cut, "Show"));
        var shown = cut.Find(".handover-file .md-view");
        shown.QuerySelectorAll("h4").Select(h => h.TextContent).ShouldContain("Goals vs. Non-Goals");
        shown.TextContent.ShouldContain(ConfirmedText);
        shown.TextContent.ShouldNotContain("SUGGESTED-ONLY");
        File.ReadAllText(Path.Combine(H.FeaturesFolder, workspace.Session.ShouldNotBeNull().Slug, "concepts_brief.md")).ShouldContain($"- {ConfirmedText}");

        await ShareAsAsync(cut, FilesPlace);
        cut.WaitForAssertion(() => cut.FindAll("li.brief-file code").Select(c => c.TextContent).ShouldBe(["brief.md", "planning-page.md"]), Patience);
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Downloading_the_file_marks_the_feature_handed_over_and_a_later_change_is_pointed_out()
    {
        var (workspace, cut) = await HandoverAsync();
        var slug = workspace.Session.ShouldNotBeNull().Slug;

        await ClickAsync(CardButton(cut, "Download"));

        var stored = (await H.StoredAsync(slug)).Handovers.ShouldNotBeNull().ShouldHaveSingleItem();
        stored.Id.ShouldBe("egm");
        stored.At.ShouldBe(H.Clock.GetUtcNow());
        cut.WaitForAssertion(() => Status(cut).ShouldBe($"Handed over {Day(H.Clock.GetUtcNow())}"), Patience);
        cut.FindAll(".handover-changed").ShouldBeEmpty();

        await workspace.AddAsync(BriefSection.Goals, null, "Operators can weigh a piece again.");
        cut.Render();

        cut.WaitForAssertion(() => cut.Find(".handover-changed").TextContent.ShouldContain("has changed since"), Patience);

        await ClickAsync(CardButton(cut, "Copy"));

        (await H.StoredAsync(slug)).Handovers.ShouldNotBeNull().ShouldHaveSingleItem("a new handover replaces the old one");
        cut.WaitForAssertion(() => cut.FindAll(".handover-changed").ShouldBeEmpty(), Patience);
    }

    [Fact]
    public async Task A_copy_the_browser_refused_and_copying_the_command_mark_nothing()
    {
        var (workspace, cut) = await HandoverAsync();
        Context.JSInterop.SetupVoid("kvasir.copyText", i => i.Arguments.Count == 1 && !((string?)i.Arguments[0] ?? "").StartsWith("/egm", StringComparison.Ordinal))
            .SetException(new JSException("The browser said no."));

        await ClickAsync(CardButton(cut, "Copy"));
        await ClickAsync(CardButton(cut, "Copy command"));

        (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).Handovers.ShouldBeNull();
        Status(cut).ShouldBe("Not handed over yet");
    }

    [Fact]
    public async Task A_handover_that_finishes_after_another_feature_was_opened_marks_neither()
    {
        var workspace = await FeatureAsync();
        var first = workspace.Session.ShouldNotBeNull();
        var second = await H.NewFeatureAsync("Locker sizes");
        (await workspace.LoadAsync(second.Slug)).ShouldBeTrue();

        await workspace.MarkHandedOverAsync(first.Id, new Handover { Id = "egm", At = H.Clock.GetUtcNow(), Fingerprint = "ab12" });

        (await H.StoredAsync(second.Slug)).Handovers.ShouldBeNull();
        (await H.StoredAsync(first.Slug)).Handovers.ShouldBeNull();
    }

    [Fact]
    public async Task The_steps_bar_ends_with_who_takes_the_brief_on_and_it_opens_the_export_step()
    {
        Kvasir.Web.Modules.Egm.EgmSettings.SetFile(H.Settings.Current, on: true);
        H.UseModules(Context.Services);
        Stage? selected = null;

        var rail = Context.Render<StageRail>(p => p
            .Add(x => x.Current, Stage.Interview)
            .Add(x => x.Viewing, Stage.Interview)
            .Add(x => x.OnSelect, EventCallback.Factory.Create<Stage>(this, s => selected = s)));

        rail.WaitForAssertion(() => rail.Find(".stage-end-btn").TextContent.Trim().ShouldBe("Developers"), Patience);
        await ClickAsync(rail.Find(".stage-end-btn"));
        selected.ShouldBe(Stage.Ready);
    }

    [Fact]
    public async Task With_the_egm_file_off_there_is_no_card_and_files_is_as_before()
    {
        Kvasir.Web.Modules.Egm.EgmSettings.SetFile(H.Settings.Current, on: false);
        var cut = Render(await FeatureAsync());

        cut.FindAll("#handover").ShouldBeEmpty();
        cut.FindAll(".design-panel").ShouldBeEmpty("with no handover and no design there is nothing to give back");
        await ShareAsAsync(cut, FilesPlace);
        cut.WaitForAssertion(() => cut.FindAll("li.brief-file code").Select(c => c.TextContent).ShouldBe(["brief.md", "planning-page.md"]), Patience);
    }

    // ---- To Aha

    [Fact]
    public async Task The_Aha_text_holds_accepted_lines_only()
    {
        H.ConnectAha();
        var cut = Render(await FeatureAsync());

        await ClickAsync(Button(cut, "To Aha"));

        var copy = string.Join("\n", cut.FindAll("pre.copy-text").Select(e => e.TextContent));
        copy.ShouldContain("Piece data in registration");
        copy.ShouldContain(ConfirmedText);
        cut.Markup.ShouldNotContain("SUGGESTED-ONLY");
        cut.Markup.ShouldContain("Kvasir never writes to Aha itself.");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_Aha_fields_the_brief_does_not_fill_yet_are_listed_with_a_way_to_be_asked()
    {
        H.ConnectAha();
        var cut = Render(await FeatureAsync(more: session =>
            H.Confirm(session, BriefSection.Hypothesis, "We believe that showing weights will cut re-keying. We will know when re-keying stops.")));

        await ClickAsync(Button(cut, "To Aha"));

        var aha = cut.FindAll(".export-needs")[^1];
        aha.QuerySelector("h4")!.TextContent.ShouldBe("Still empty for Aha");
        aha.QuerySelectorAll(".needs-list .need-name").Select(n => n.TextContent.Trim())
            .ShouldBe(["Description (summary)", "Description (problem)", "Requirements"]);

        await ClickAsync(Ask(cut, "Requirements"));

        _askedAbout.ShouldBe([BriefSection.AcceptanceCriteria]);
    }

    [Fact]
    public async Task When_the_brief_fills_every_Aha_field_nothing_is_listed_as_empty()
    {
        H.ConnectAha();
        var cut = Render(await FeatureAsync(more: session =>
        {
            H.Confirm(session, BriefSection.Summary, "Weights from the scale are shown at registration.");
            H.Confirm(session, BriefSection.ProblemAndContext, "Operators re-key weights from paper.");
            H.Confirm(session, BriefSection.Hypothesis, "We believe that showing weights will cut re-keying. We will know when re-keying stops.");
            H.Confirm(session, BriefSection.AcceptanceCriteria, "It is done when the weight shows within two seconds.");
        }));

        await ClickAsync(Button(cut, "To Aha"));

        var aha = cut.FindAll(".export-needs")[^1];
        aha.TextContent.Trim().ShouldBe("Nothing is missing for Aha.");
        aha.QuerySelectorAll(".needs-list").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_Aha_description_ends_with_the_link_to_the_page_Kvasir_created()
    {
        H.ConnectAha().ConnectConfluence();
        var pageUrl = ConfluenceCalls.PageUrl("701").ToString();
        var cut = Render(await FeatureAsync(more: session => session.PublishAttempts.Add(new PublishAttempt
        {
            Id = "0123abcd", Destination = ConfluenceConnection.ModuleId, Site = "acme", Title = session.Title,
            ParentId = KvasirHarness.ParentId, SpaceId = KvasirHarness.SpaceId, Body = "<p>Body</p>",
            State = PublishState.Succeeded, PageId = "701", PageUrl = pageUrl,
        })));

        await ClickAsync(Button(cut, "To Aha"));

        cut.Markup.ShouldContain("The description ends with the link to your Confluence page.");
        string.Join("\n", cut.FindAll("pre.copy-text").Select(e => e.TextContent)).ShouldContain(pageUrl);
    }

    [Fact]
    public async Task With_no_page_created_the_Aha_text_mentions_no_other_place()
    {
        H.ConnectAha().ConnectConfluence();
        var cut = Render(await FeatureAsync());

        await ClickAsync(Button(cut, "To Aha"));

        cut.Markup.ShouldNotContain("The description ends with the link");
        string.Join("\n", cut.FindAll("pre.copy-text").Select(e => e.TextContent)).ShouldNotContain("https://");
    }

    // ---- To Confluence

    [Fact]
    public async Task Showing_the_export_step_and_its_Confluence_choice_sends_nothing()
    {
        H.ConnectConfluence();
        var workspace = await FeatureAsync();

        var cut = await OpenConfluenceAsync(workspace);

        Choices(cut).ShouldBe(["As files", "As a Confluence page"]);
        SharedAs(cut).ShouldBe(ConfluenceConnection.ModuleId);
        Tabs(cut).ShouldBeEmpty();
        cut.Markup.ShouldContain("Plans 2027 (folder)");
        cut.Markup.ShouldNotContain("SUGGESTED-ONLY");
        H.Confluence.CreatePageCalls().MustNotHaveHappened();
        H.Confluence.AddLabelCalls().MustNotHaveHappened();
        (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).PublishAttempts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Pressing_create_page_creates_exactly_one_page_from_accepted_lines()
    {
        H.ConnectConfluence();
        var workspace = await FeatureAsync();
        string? body = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            body = call.GetArgument<string>(4);
            return Task.FromResult(ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, body));
        });
        var cut = await OpenConfluenceAsync(workspace);

        await ClickAsync(Button(cut, "Create page"));

        H.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        body.ShouldNotBeNull().ShouldContain(ConfirmedText);
        body.ShouldNotContain("SUGGESTED-ONLY");
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Published:"), Patience);
        cut.Find(".alert-info a[target=_blank]").GetAttribute("href").ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        Button(cut, "Create another page").ShouldNotBeNull();
        var attempt = (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).PublishAttempts.ShouldHaveSingleItem();
        attempt.Destination.ShouldBe(ConfluenceConnection.ModuleId);
        attempt.Site.ShouldBe("acme");
    }

    [Fact]
    public async Task With_a_connection_but_no_place_for_pages_the_place_can_be_set_right_here()
    {
        H.ConnectConfluence();
        H.Settings.Current.Set(ConfluenceSettings.ParentKey, null);
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        await ShareAsAsync(cut, ConfluenceConnection.ModuleId);

        cut.WaitForAssertion(() => cut.Find(".alert-error").TextContent.ShouldContain("doesn't know where pages go"), Patience);
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Contains("Create", StringComparison.Ordinal));
        await ClickAsync(Button(cut, "Change where the page goes"));
        cut.Find(".page-parent input").Input($"https://acme.atlassian.net/wiki/spaces/PLAN/folder/{KvasirHarness.ParentId}");
        await ClickAsync(Button(cut, "Save and check"));

        cut.WaitForAssertion(() => Button(cut, "Create page").ShouldNotBeNull(), Patience);
        cut.Markup.ShouldContain("Plans 2027 (folder)");
        cut.FindAll(".alert-error").ShouldBeEmpty();
        H.Confluence.CreatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task What_the_page_still_lacks_is_listed_and_the_details_are_asked_for_in_one_go()
    {
        H.ConnectConfluence();
        var cut = await OpenConfluenceAsync(await FeatureAsync(more: session =>
            H.Editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Quality manager")));

        cut.Find(".export-needs h4").TextContent.ShouldBe("Still empty for Confluence");
        var names = cut.FindAll(".needs-list .need-name").Select(n => n.TextContent.Trim()).ToList();
        names.ShouldContain("Hypothesis");
        names.ShouldNotContain("Scope: Goals", "a section with a confirmed line is not missing");
        names.ShouldNotContain("Open Questions", "an empty Open Questions table is a fine result");
        names[^1].ShouldBe("Details not set: Product Manager, Expected delivery", "industry, application and target release are optional");

        await ClickAsync(Button(cut, "Ask me for the missing details"));
        await ClickAsync(Ask(cut, "Hypothesis"));

        _askedAbout.ShouldBe([BriefSection.Header, BriefSection.Hypothesis]);
    }

    [Fact]
    public async Task Where_the_page_goes_can_be_changed_here_and_is_saved_once_as_the_users_setting()
    {
        const string NewParent = "https://acme.atlassian.net/wiki/spaces/PLAN/folder/5151";
        H.ConnectConfluence();
        A.CallTo(() => H.Confluence.GetContainerAsync(A<ConfluenceCredential>._, "5151", A<CancellationToken>._))
            .Returns(new ConfluenceContainer("5151", "Plans 2028", KvasirHarness.SpaceId, IsFolder: true));
        var workspace = await FeatureAsync();
        var cut = await OpenConfluenceAsync(workspace);
        var savesBefore = H.Settings.Saves;

        await ClickAsync(Button(cut, "Change where the page goes"));
        cut.Find(".page-parent input").Input(NewParent);
        await ClickAsync(Button(cut, "Save and check"));

        cut.WaitForAssertion(() => cut.Markup.ShouldContain("Plans 2028 (folder)"), Patience);
        ConfluenceSettings.Parent(H.Settings.Current).ShouldBe(NewParent);
        ConfluenceSettings.Site(H.Settings.Current).ShouldBe("acme", "the other settings are kept");
        (H.Settings.Saves - savesBefore).ShouldBe(1);
        cut.FindAll(".page-parent").ShouldBeEmpty();
        H.Confluence.CreatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task A_link_that_is_no_Confluence_page_is_refused_and_the_setting_is_kept()
    {
        H.ConnectConfluence();
        var workspace = await FeatureAsync();
        var cut = await OpenConfluenceAsync(workspace);
        var before = ConfluenceSettings.Parent(H.Settings.Current);
        var savesBefore = H.Settings.Saves;

        await ClickAsync(Button(cut, "Change where the page goes"));
        cut.Find(".page-parent input").Input("the 2028 folder");
        await ClickAsync(Button(cut, "Save and check"));

        cut.WaitForAssertion(() => cut.Find(".alert-error").TextContent.ShouldContain("can't find a page or folder in that link"), Patience);
        ConfluenceSettings.Parent(H.Settings.Current).ShouldBe(before);
        H.Settings.Saves.ShouldBe(savesBefore);
        cut.Find(".page-parent input").ShouldNotBeNull("the form stays open so the link can be corrected");
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Contains("Create", StringComparison.Ordinal));
    }

    [Fact]
    public async Task While_an_earlier_page_is_still_being_looked_for_where_pages_go_cannot_be_changed()
    {
        H.ConnectConfluence();
        var workspace = await FeatureAsync();
        H.Confluence.SearchCalls().Returns([]);
        H.Confluence.CreatePageCalls().ThrowsAsync(
            new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        var cut = await OpenConfluenceAsync(workspace);

        await ClickAsync(Button(cut, "Create page"));

        cut.WaitForAssertion(() => Button(cut, "Check again and continue").ShouldNotBeNull(), Patience);
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Contains("Change where the page goes", StringComparison.Ordinal));
        var (plan, problem) = await H.Publisher.SetParentAndPlanAsync(
            workspace.Session.ShouldNotBeNull(), "https://acme.atlassian.net/wiki/spaces/PLAN/folder/5151", Ct);
        plan.ShouldBeNull();
        problem.ShouldNotBeNull().ShouldContain("still looking for a page it sent earlier");
        ConfluenceSettings.Parent(H.Settings.Current).ShouldNotBeNull().ShouldEndWith($"/folder/{KvasirHarness.ParentId}");
    }

    [Fact]
    public async Task A_failed_note_from_one_feature_is_not_shown_on_the_next_feature_in_the_same_tab()
    {
        H.ConnectConfluence();
        var workspace = await FeatureAsync();
        H.Confluence.CreatePageCalls().ThrowsAsync(new IntegrationException(IntegrationFailure.Unauthorized, "Confluence didn't accept the API token."));
        var cut = await OpenConfluenceAsync(workspace);
        await ClickAsync(Button(cut, "Create page"));
        cut.WaitForAssertion(() => cut.Find(".alert-error").TextContent.ShouldContain("didn't accept the API token"), Patience);

        var next = await H.NewFeatureAsync("Another feature");
        (await workspace.LoadAsync(next.Slug)).ShouldBeTrue();
        cut.Render();

        cut.FindAll(".alert-error").ShouldBeEmpty();
        cut.Markup.ShouldNotContain("didn't accept the API token");
    }

    // ---- The requester's own link to this feature in another tool

    [Fact]
    public async Task The_link_to_this_feature_in_another_tool_is_typed_here_and_reaches_the_brief_and_a_page()
    {
        H.ConnectConfluence();
        var workspace = await FeatureAsync();
        string? body = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            body = call.GetArgument<string>(4);
            return Task.FromResult(ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, body));
        });
        var cut = await OpenConfluenceAsync(workspace);
        var slug = workspace.Session.ShouldNotBeNull().Slug;
        cut.Find(".feature-link").TextContent.ShouldContain("Not set");

        await ClickAsync(Button(cut, "Set link"));
        cut.Find(".feature-link input").Input(OwnLink);
        await ClickAsync(Button(cut, "Save link"));

        workspace.Session.ShouldNotBeNull().Header(HeaderField.FeatureLink).ShouldBe(OwnLink);
        H.BriefOnDisk(slug).ShouldContain($"| **Feature link** | {OwnLink} |");
        cut.WaitForAssertion(() => cut.Find(".feature-link").TextContent.ShouldContain(OwnLink), Patience);

        await ClickAsync(Button(cut, "Create page"));

        body.ShouldNotBeNull().ShouldContain(OwnLink);
    }

    [Fact]
    public async Task The_link_can_be_set_with_no_tool_connected_and_its_panel_names_no_tool()
    {
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        await ClickAsync(Button(cut, "Set link"));
        cut.Find(".feature-link input").Input(OwnLink);
        await ClickAsync(Button(cut, "Save link"));

        workspace.Session.ShouldNotBeNull().Header(HeaderField.FeatureLink).ShouldBe(OwnLink);
        cut.Find(".feature-link h4").TextContent.ShouldBe("Link to this feature in another tool (optional)");
        ShouldNameNoTool(cut.Find(".feature-link").TextContent.Replace(OwnLink, "", StringComparison.Ordinal), "The link panel");
    }

    [Fact]
    public async Task Text_that_is_not_an_https_link_is_not_saved_as_the_link()
    {
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        await ClickAsync(Button(cut, "Set link"));
        cut.Find(".feature-link input").Input("APP-123, ask the product manager");
        await ClickAsync(Button(cut, "Save link"));

        cut.Find(".feature-link [role=alert]").TextContent.ShouldContain("https://");
        workspace.Session.ShouldNotBeNull().Header(HeaderField.FeatureLink).ShouldBeNull();
    }

    [Fact]
    public async Task A_link_that_came_with_an_older_feature_can_be_removed_and_stays_removed()
    {
        var workspace = await FeatureAsync(more: session =>
            H.Editor.AddByRequester(session, BriefSection.Header, HeaderField.FeatureLink, OwnLink));
        var slug = workspace.Session.ShouldNotBeNull().Slug;
        var cut = Render(workspace);
        cut.Find(".feature-link").TextContent.ShouldContain(OwnLink);

        await ClickAsync(Button(cut, "Remove link"));

        workspace.Session.ShouldNotBeNull().Header(HeaderField.FeatureLink).ShouldBeNull();
        var stored = await H.StoredAsync(slug);
        stored.Header(HeaderField.FeatureLink).ShouldBeNull();
        H.BriefOnDisk(slug).ShouldNotContain("Feature link");
        cut.WaitForAssertion(() => cut.Find(".feature-link").TextContent.ShouldContain("Not set"), Patience);
    }

    // ---- Coming back from the interview

    [Fact]
    public async Task Choosing_a_tab_tells_the_page_and_choosing_how_to_share_is_kept_with_the_feature()
    {
        H.ConnectAha();
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        await ClickAsync(Button(cut, "To Aha"));
        await ShareAsAsync(cut, FilesPlace);

        _chosen.ShouldBe(["aha"]);
        cut.Find("[role=tab].tab-on").TextContent.Trim().ShouldBe("To Aha");
        SharedAs(cut).ShouldBe(FilesPlace);
        workspace.Session.ShouldNotBeNull().ShareAs.ShouldBe(FilesPlace);

        // Coming back, the step opens on what was chosen.
        cut = Render(workspace);
        SharedAs(cut).ShouldBe(FilesPlace);
        cut.Markup.ShouldContain("Your brief as Markdown files.");
    }

    [Fact]
    public async Task A_page_is_offered_before_it_is_connected_and_is_connected_in_place()
    {
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        await ShareAsAsync(cut, ConfluenceConnection.ModuleId);

        var panel = cut.Find(".connect-in-place");
        panel.TextContent.ShouldContain("Connect Confluence once to use it here.");
        panel.TextContent.ShouldContain("Confluence site", Case.Sensitive, "the tool's own connect panel, the same as in Settings");
        panel.QuerySelector("input[type=password]").ShouldNotBeNull();
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Trim() == "Create page");
        cut.FindAll(".send-card").ShouldBeEmpty("the file for someone who uses Kvasir goes with the files");
        A.CallTo(H.Confluence).MustNotHaveHappened();

        // The user connects in place; the step then offers the page.
        H.ConnectConfluence();
        await cut.InvokeAsync(() => cut.FindComponent<ConnectInPlace>().Instance.Connected.InvokeAsync());
        cut.WaitForAssertion(() => Button(cut, "Create page").ShouldNotBeNull(), Patience);
        H.Confluence.CreatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task Connecting_in_place_moves_on_only_when_the_check_reached_the_tool()
    {
        TestSecrets.Set(H.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(KvasirHarness.ConfluenceToken));
        var workspace = await FeatureAsync();
        var cut = Render(workspace);
        await ShareAsAsync(cut, ConfluenceConnection.ModuleId);
        var panel = cut.Find(".connect-in-place");
        panel.QuerySelectorAll("input")[0].Change("acme");
        cut.Find(".connect-in-place input[type=email]").Change("requester@example.com");
        panel = cut.Find(".connect-in-place");
        panel.QuerySelectorAll("input")[3].Change($"https://acme.atlassian.net/wiki/spaces/PLAN/folder/{KvasirHarness.ParentId}");
        A.CallTo(() => H.Confluence.GetContainerAsync(A<ConfluenceCredential>._, KvasirHarness.ParentId, A<CancellationToken>._))
            .Returns(new ConfluenceContainer(KvasirHarness.ParentId, "Plans", KvasirHarness.SpaceId, IsFolder: true));

        A.CallTo(() => H.Confluence.GetCurrentUserAsync(A<ConfluenceCredential>._, A<CancellationToken>._))
            .ThrowsAsync(new IntegrationException(IntegrationFailure.Unauthorized, "Confluence didn't accept the API token."));
        await ClickAsync(Button(cut, "Save and check"));

        cut.WaitForAssertion(() => cut.Find(".connect-in-place").TextContent.ShouldContain("Confluence didn't accept the API token."), Patience);
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Trim() == "Create page", "a failed check keeps the panel so the token can be corrected");

        A.CallTo(() => H.Confluence.GetCurrentUserAsync(A<ConfluenceCredential>._, A<CancellationToken>._))
            .Returns(new ConfluenceUser("acc-1", "Dana Requester"));
        await ClickAsync(Button(cut, "Save and check"));

        cut.WaitForAssertion(() => Button(cut, "Create page").ShouldNotBeNull(), Patience);
        cut.FindAll(".connect-in-place").ShouldBeEmpty();
        H.Confluence.CreatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task A_site_saved_without_a_token_in_this_browser_is_connected_in_place()
    {
        H.ConnectConfluence();
        TestSecrets.Set(H.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null));
        var workspace = await FeatureAsync();
        var cut = Render(workspace);

        await ShareAsAsync(cut, ConfluenceConnection.ModuleId);

        cut.Find(".connect-in-place").ShouldNotBeNull("another browser holds the token, so this one asks for it here");
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Trim() == "Create page");
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_feature_that_has_a_page_opens_on_the_page_and_files_can_be_chosen_instead()
    {
        H.ConnectConfluence();
        ConfluenceKeepsThePage();
        var workspace = await FeatureAsync();
        var cut = await OpenConfluenceAsync(workspace);
        await ClickAsync(Button(cut, "Create page"));
        cut.WaitForAssertion(() => cut.Find("#page-same"), Patience);

        // A feature from before there was a choice, with a page of its own.
        workspace.Session.ShouldNotBeNull().ShareAs = null;
        cut = Render(workspace);
        SharedAs(cut).ShouldBe(ConfluenceConnection.ModuleId);

        await ShareAsAsync(cut, FilesPlace);
        cut.Markup.ShouldContain("Your brief as Markdown files.");
        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Trim() == "Create another page");
        (await H.StoredAsync(workspace.Session.Slug)).PublishAttempts.ShouldHaveSingleItem("switching sends nothing and removes nothing");
    }

    [Fact]
    public async Task The_place_that_was_open_is_open_again_when_the_requester_comes_back()
    {
        H.ConnectAha().ConnectConfluence();

        var cut = Render(await FeatureAsync(), place: "aha");

        cut.Find("[role=tab].tab-on").TextContent.Trim().ShouldBe("To Aha");
        cut.FindAll(".export-needs h4")[^1].TextContent.ShouldBe("Still empty for Aha");
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_place_that_is_no_longer_connected_is_not_opened_again()
    {
        Kvasir.Web.Modules.Egm.EgmSettings.SetFile(H.Settings.Current, on: false);
        var cut = Render(await FeatureAsync(), place: "aha");

        Tabs(cut).ShouldBeEmpty();
        cut.FindAll("pre.copy-text").ShouldBeEmpty();
    }

    [Fact]
    public async Task Coming_back_to_the_Confluence_choice_checks_the_connection_again_and_creates_nothing()
    {
        H.ConnectConfluence();
        var workspace = await FeatureAsync();
        await workspace.SetShareAsAsync(ConfluenceConnection.ModuleId);

        var cut = Render(workspace);

        cut.WaitForAssertion(() => Button(cut, "Create page").ShouldNotBeNull(), Patience);
        SharedAs(cut).ShouldBe(ConfluenceConnection.ModuleId);
        cut.Markup.ShouldContain("Plans 2027 (folder)");
        H.Confluence.CreatePageCalls().MustNotHaveHappened();
        H.Confluence.AddLabelCalls().MustNotHaveHappened();
        (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).PublishAttempts.ShouldBeEmpty();
    }

    // ---- Files as the only place

    [Fact]
    public async Task With_files_only_the_empty_parts_of_the_brief_are_listed_and_Kvasir_can_ask_about_them()
    {
        var cut = Render(await FeatureAsync());
        await ShareAsAsync(cut, FilesPlace);

        var needs = cut.Find(".export-needs");
        needs.QuerySelector("h4")!.TextContent.ShouldBe("Still empty in the brief");
        var names = needs.QuerySelectorAll(".need-name").Select(n => n.TextContent).ToList();
        names.ShouldContain("Summary");
        names.ShouldContain("Hypothesis");
        names.ShouldNotContain("Scope: Goals", "a goal is confirmed");
        needs.TextContent.ShouldContain("You can also export as it is.");

        await ClickAsync(Ask(cut, "Summary"));

        _askedAbout.ShouldBe([BriefSection.Summary]);
    }

    [Fact]
    public async Task The_gate_offers_the_Tester_when_a_criterion_has_no_review()
    {
        var without = Render(await FeatureAsync());
        without.FindAll("#ask-tester").ShouldBeEmpty("there is no acceptance criterion to review");

        var cut = Render(await FeatureAsync(more: session => H.Confirm(session, BriefSection.AcceptanceCriteria, "It is done when the parcel shows as late after 17:00.")));

        cut.Find("#ask-tester").TextContent.ShouldBe("Ask the Tester now");
        cut.Find(".gate-action").TextContent.ShouldContain("the acceptance criterion that had no review yet");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    // ---- Updating the page

    /// <summary>Confluence keeps the one page: what was created, then what each update wrote.</summary>
    private void ConfluenceKeepsThePage()
    {
        ConfluencePage? page = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call => Task.FromResult(page = ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, call.GetArgument<string>(4)!)));
        H.Confluence.GetPageCalls().ReturnsLazily(() => Task.FromResult(page));
        H.Confluence.UpdatePageCalls().ReturnsLazily(call =>
            Task.FromResult(page = ConfluenceCalls.Page(call.GetArgument<string>(1)!, call.GetArgument<string>(2)!, call.GetArgument<string>(3)!, call.GetArgument<int>(4))));
    }

    [Fact]
    public async Task A_feature_with_a_page_offers_to_update_it_and_says_what_the_update_writes()
    {
        H.ConnectConfluence();
        ConfluenceKeepsThePage();
        var workspace = await FeatureAsync();
        var cut = await OpenConfluenceAsync(workspace);
        cut.FindAll("#page-update").ShouldBeEmpty("a feature with no page has nothing to update");
        await ClickAsync(Button(cut, "Create page"));
        cut.WaitForAssertion(() => cut.Find("#page-same").TextContent.ShouldContain("There is nothing to update"), Patience);
        cut.FindAll("#update-page").ShouldBeEmpty();

        // The brief changes. Coming back to the tab reads the page and lists the change; it writes nothing.
        await workspace.AddAsync(BriefSection.Goals, null, "Depots get fewer calls.");
        cut = Render(workspace);
        cut.WaitForAssertion(() => cut.Find(".page-changes").TextContent.ShouldContain("Added under “Scope: Goals”: Depots get fewer calls."), Patience);
        H.Confluence.UpdatePageCalls().MustNotHaveHappened();

        await ClickAsync(cut.Find("#update-page"));

        H.Confluence.UpdatePageCalls().MustHaveHappenedOnceExactly();
        H.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        cut.WaitForAssertion(() => cut.Find("#page-same").ShouldNotBeNull(), Patience);
        var stored = await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug);
        stored.PublishAttempts.Select(a => (a.IsUpdate, a.State)).ShouldBe([(false, PublishState.Succeeded), (true, PublishState.Succeeded)]);
    }

    [Fact]
    public async Task A_brief_changed_while_the_tab_is_open_reads_the_page_again_and_writes_nothing()
    {
        H.ConnectConfluence();
        ConfluenceKeepsThePage();
        var workspace = await FeatureAsync();
        var cut = await OpenConfluenceAsync(workspace);
        await ClickAsync(Button(cut, "Create page"));
        cut.WaitForAssertion(() => cut.Find("#page-same").TextContent.ShouldContain("There is nothing to update"), Patience);
        var reads = Fake.GetCalls(H.Confluence).Count(c => c.Method.Name == nameof(IConfluenceClient.GetPageAsync));

        // A line is added beside the open tab; the same view renders again, as it does in the app.
        await workspace.AddAsync(BriefSection.Goals, null, "Depots get fewer calls.");
        cut.Render();

        cut.WaitForAssertion(() => cut.Find(".page-changes").TextContent.ShouldContain("Added under “Scope: Goals”: Depots get fewer calls."), Patience);
        cut.Find("#update-page").TextContent.Trim().ShouldBe("Update the page");
        Fake.GetCalls(H.Confluence).Count(c => c.Method.Name == nameof(IConfluenceClient.GetPageAsync)).ShouldBeGreaterThan(reads);
        H.Confluence.UpdatePageCalls().MustNotHaveHappened();

        // Rendering again with nothing changed reads nothing more.
        var after = Fake.GetCalls(H.Confluence).Count(c => c.Method.Name == nameof(IConfluenceClient.GetPageAsync));
        cut.Render();
        Fake.GetCalls(H.Confluence).Count(c => c.Method.Name == nameof(IConfluenceClient.GetPageAsync)).ShouldBe(after);
    }

    [Fact]
    public async Task A_page_that_changed_elsewhere_is_only_replaced_on_its_own_button()
    {
        H.ConnectConfluence();
        ConfluencePage? page = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call => Task.FromResult(page = ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, call.GetArgument<string>(4)!)));
        H.Confluence.GetPageCalls().ReturnsLazily(() => Task.FromResult(page is null ? null : page with { Version = 2 }));
        var workspace = await FeatureAsync();
        var cut = await OpenConfluenceAsync(workspace);
        await ClickAsync(Button(cut, "Create page"));

        cut.WaitForAssertion(() => cut.Find("#update-page").TextContent.Trim().ShouldBe("Replace the page"), Patience);
        cut.Find("#page-update").TextContent.ShouldContain("changed in Confluence after Kvasir wrote it");
        H.Confluence.UpdatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task An_update_with_no_clear_answer_can_be_settled_from_the_tab_even_when_the_page_is_gone()
    {
        H.ConnectConfluence();
        ConfluencePage? page = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call => Task.FromResult(page = ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, call.GetArgument<string>(4)!)));
        H.Confluence.GetPageCalls().ReturnsLazily(() => Task.FromResult(page));
        H.Confluence.UpdatePageCalls().Throws(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        var workspace = await FeatureAsync();
        var cut = await OpenConfluenceAsync(workspace);
        await ClickAsync(Button(cut, "Create page"));
        await workspace.AddAsync(BriefSection.Goals, null, "Depots get fewer calls.");
        cut = Render(workspace, place: "confluence");
        cut.WaitForAssertion(() => cut.Find("#update-page").TextContent.Trim().ShouldBe("Update the page"), Patience);
        await ClickAsync(cut.Find("#update-page"));

        // The page is deleted before the user comes back.
        page = null;
        cut = Render(workspace, place: "confluence");

        cut.WaitForAssertion(() => cut.Find("#update-page").TextContent.Trim().ShouldBe("Check again and continue"), Patience);
        cut.Find("#create-page").HasAttribute("disabled").ShouldBeTrue("a new page waits until the update is settled");
        await ClickAsync(cut.Find("#update-page"));

        cut.WaitForAssertion(() => cut.Find("#create-page").HasAttribute("disabled").ShouldBeFalse(), Patience);
        H.Confluence.UpdatePageCalls().MustHaveHappenedOnceExactly();
        (await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug)).PublishAttempts[^1].State.ShouldBe(PublishState.Failed);
    }

    [Fact]
    public async Task A_drawing_that_did_not_reach_the_page_is_offered_again_from_the_tab()
    {
        H.ConnectConfluence();
        ConfluencePage? page = null;
        H.Confluence.CreatePageCalls().ReturnsLazily(call => Task.FromResult(page = ConfluenceCalls.Page("701", call.GetArgument<string>(3)!, call.GetArgument<string>(4)!)));
        H.Confluence.GetPageCalls().ReturnsLazily(() => Task.FromResult(page));
        var sent = 0;
        A.CallTo(() => H.Confluence.AttachAsync(A<ConfluenceCredential>._, A<string>._, A<ConfluenceAttachment>._, A<CancellationToken>._))
            .ReturnsLazily(() => ++sent == 1 ? Task.FromException(new IntegrationException(IntegrationFailure.Failed, "Confluence refused the file.")) : Task.CompletedTask);
        var workspace = await FeatureAsync(suggestions: 0, more: session =>
        {
            var line = session.Items.First(i => i.Section == BriefSection.Goals);
            var drawing = H.Editor.AddDrawingSuggestion(session, DrawingKind.Flow, "Late parcel", BriefSection.Goals, DrawingsTests.Flow(), [line.Id]);
            H.Editor.ConfirmDrawing(session, drawing.Id);
        });
        var cut = await OpenConfluenceAsync(workspace);

        await ClickAsync(Button(cut, "Create page"));

        cut.WaitForAssertion(() => cut.Find("#pictures-missing").TextContent.ShouldStartWith("1 drawing is not on the page yet: “Late parcel”."), Patience);
        cut.Find(".alert[role=status]").TextContent.ShouldContain("Confluence refused the file.");
        cut.FindAll("#update-page").ShouldBeEmpty("the page holds the brief; only the picture is missing");

        await ClickAsync(cut.Find("#attach-drawings"));

        cut.WaitForAssertion(() => cut.FindAll("#pictures-missing").ShouldBeEmpty(), Patience);
        cut.Find(".alert[role=status]").TextContent.ShouldContain("The drawings are on the page.");
        sent.ShouldBe(2);
        H.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        H.Confluence.UpdatePageCalls().MustNotHaveHappened();
    }
}
