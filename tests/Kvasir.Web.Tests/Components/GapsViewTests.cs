using Bunit;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Services;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

public sealed class GapsViewTests : ComponentTestBase
{
    private static GapFinding Finding(string id, FindingSeverity severity, FindingStatus status = FindingStatus.Open) => new()
    {
        Id = id,
        Lens = Lenses.Scope,
        Severity = severity,
        Problem = $"Problem {id}.",
        Question = $"Question {id}?",
        Status = status,
        Run = 1,
    };

    private IRenderedComponent<GapsView> Render(FeatureWorkspace workspace) =>
        Context.Render<GapsView>(p => p.Add(x => x.Workspace, workspace));

    [Fact]
    public async Task Before_any_run_it_shows_who_will_read_and_the_button_to_start()
    {
        var workspace = await OpenAsync();

        var cut = Render(workspace);

        cut.FindAll(".reader-list li strong").Select(e => e.TextContent)
            .ShouldBe(["Newcomer developer", "Tester", "Scope", "Measurement", "Plain words"], "without reference notes the Platform expert has nothing to read against");
        Button(cut, "Let the readers read the brief").ShouldNotBeNull();
        cut.FindAll("article.finding").ShouldBeEmpty();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_code_reader_reads_only_the_ticked_files_and_only_on_the_press()
    {
        var now = DateTimeOffset.UnixEpoch;
        var source = new ContextSource { Id = Guid.NewGuid().ToString("N"), Name = "Pickup service", CreatedAt = now };
        source.Items.Add(new SourceItem { Id = "I1", Kind = SourceItemKinds.File, Reference = "upload", Label = "Pickup service", AddedAt = now });
        foreach (var (key, title, body) in new[] { ("D1", "Pickup.cs", "class Pickup { int Days = 7; }"), ("D2", "Billing.cs", "class Billing { decimal Fee = 7m; }") })
        {
            source.Documents.Add(new SourceDocumentInfo { Key = key, ItemId = "I1", Title = title, Origin = title, FetchedAt = now, Chars = body.Length });
            await H.Sources.WriteDocumentAsync(source.Id, key, body, Xunit.TestContext.Current.CancellationToken);
        }

        await H.Sources.SaveAsync(source, Xunit.TestContext.Current.CancellationToken);
        var workspace = await OpenAsync(session =>
        {
            session.ContextSourceIds = [source.Id];
            session.Gaps.Runs = 1;
        });
        var requests = new List<ModelRequest>();
        A.CallTo(() => H.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest request, CancellationToken _) =>
            {
                lock (requests)
                {
                    requests.Add(request);
                }

                return Task.FromResult(new ModelReply("LENS: Developer with the code\nVERDICT: findings\n\nFINDING 1\nSeverity: important\nSection: Scope: Goals\nQuote: (missing)\nProblem: The code keeps seven days for every locker.\nQuestion for the requester: Is seven days the limit at every locker?"));
            });
        var cut = Render(workspace);

        cut.Find(".code-reader summary").TextContent.ShouldContain("Ask a developer to read code (optional)");
        A.CallTo(H.Model).MustNotHaveHappened();
        cut.FindAll(".code-documents input")[0].Change(true);
        await cut.InvokeAsync(() => cut.FindAll(".code-reader button").Single(b => b.TextContent.Trim() == "Read the code and the brief").Click());

        cut.WaitForAssertion(() => { workspace.Busy.ShouldBeFalse(); workspace.Session!.Gaps.Findings.ShouldHaveSingleItem(); }, TimeSpan.FromSeconds(5));
        workspace.Error.ShouldBeNull();
        cut.Render();
        cut.FindAll("article.finding").ShouldHaveSingleItem().TextContent.ShouldContain("Is seven days the limit at every locker?");
        var text = requests.ShouldHaveSingleItem().Turns[^1].Text;
        text.ShouldContain("class Pickup");
        text.ShouldNotContain("class Billing");
    }

    [Fact]
    public async Task A_tick_stays_with_its_file_when_the_features_sources_change()
    {
        async Task<ContextSource> SourceAsync(string name, string title)
        {
            var source = new ContextSource { Id = Guid.NewGuid().ToString("N"), Name = name, CreatedAt = DateTimeOffset.UnixEpoch };
            source.Items.Add(new SourceItem { Id = "I1", Kind = SourceItemKinds.File, Reference = "upload", Label = name, AddedAt = DateTimeOffset.UnixEpoch });
            source.Documents.Add(new SourceDocumentInfo { Key = "D1", ItemId = "I1", Title = title, Origin = title, FetchedAt = DateTimeOffset.UnixEpoch, Chars = 9 });
            await H.Sources.WriteDocumentAsync(source.Id, "D1", "class X { }", Xunit.TestContext.Current.CancellationToken);
            await H.Sources.SaveAsync(source, Xunit.TestContext.Current.CancellationToken);
            return source;
        }

        var first = await SourceAsync("Pickup service", "Pickup.cs");
        var second = await SourceAsync("Billing service", "Billing.cs");
        var workspace = await OpenAsync(session =>
        {
            session.ContextSourceIds = [first.Id, second.Id];
            session.Gaps.Runs = 1;
        });
        var cut = Render(workspace);
        cut.FindAll(".code-documents input")[0].Change(true);

        await cut.InvokeAsync(() => workspace.SetContextAsync([second.Id]));
        cut.Render();

        cut.FindAll(".code-documents li").ShouldHaveSingleItem().TextContent.ShouldContain("Billing.cs");
        cut.Find(".code-documents input").HasAttribute("checked").ShouldBeFalse("Billing.cs is now S1/D1, but it was never ticked");
        cut.FindAll(".code-reader button").Single(b => b.TextContent.Trim() == "Read the code and the brief").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task A_feature_with_reference_notes_also_gets_the_Platform_expert()
    {
        var notes = await H.AddNotesAsync();
        var workspace = await OpenAsync(session => session.ContextSourceIds = [notes.Id]);

        var cut = Render(workspace);

        cut.FindAll(".reader-list li strong").Select(e => e.TextContent).ShouldBe([.. Lenses.All.Select(Lenses.Name)]);
        cut.Markup.ShouldContain("Platform expert");
        cut.Markup.ShouldContain(Lenses.Blurb(Lenses.PlatformExpert));
    }

    [Fact]
    public async Task Open_findings_are_listed_blockers_first_with_the_four_ways_to_deal_with_them()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Gaps.Lenses.Add(new LensRun { Lens = Lenses.Scope, State = LensState.Flagged });
            session.Gaps.Findings.AddRange(
            [
                Finding("G1", FindingSeverity.Minor),
                Finding("G2", FindingSeverity.Blocker),
                Finding("G3", FindingSeverity.Important),
                Finding("G4", FindingSeverity.Blocker, FindingStatus.Kept),
            ]);
        });

        var cut = Render(workspace);

        var findings = cut.FindAll("article.finding");
        findings.Select(f => f.QuerySelector(".finding-question")!.TextContent).ShouldBe(["Question G2?", "Question G3?", "Question G1?"]);
        findings.Select(f => f.QuerySelector(".finding-head .chip")!.TextContent).ShouldBe(["blocker", "important", "minor"]);
        foreach (var finding in findings)
        {
            ButtonTexts(finding).ShouldBe(["Answer", "I don't know", "Keep as is", "Not relevant"]);
        }

        cut.Find("details.closed-findings summary").TextContent.ShouldBe("1 finding dealt with");
    }

    [Fact]
    public async Task A_finding_several_readers_asked_names_them_and_keeps_their_wording_to_read()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            var shared = Finding("G1", FindingSeverity.Blocker);
            shared.AlsoAskedBy =
            [
                new AlsoAsked { Lens = Lenses.Tester, Question = "Which parcels count as late?" },
                new AlsoAsked { Lens = Lenses.Measurement, Question = "How is late counted?" },
            ];
            var closed = Finding("G3", FindingSeverity.Minor, FindingStatus.Kept);
            closed.AlsoAskedBy = [new AlsoAsked { Lens = Lenses.Newcomer, Question = "What is a depot?" }];
            session.Gaps.Findings.AddRange([shared, Finding("G2", FindingSeverity.Important), closed]);
        });

        var cut = Render(workspace);

        var findings = cut.FindAll("article.finding");
        var also = findings[0].QuerySelector("details.also-asked").ShouldNotBeNull();
        also.HasAttribute("open").ShouldBeFalse("the finding stays short until the user asks for the other wordings");
        also.QuerySelector("summary")!.TextContent.ShouldBe("Also asked by: Tester, Measurement");
        also.QuerySelectorAll("li").Select(li => li.TextContent).ShouldBe(["Tester: Which parcels count as late?", "Measurement: How is late counted?"]);
        findings[1].QuerySelector(".also-asked").ShouldBeNull("only one reader asked it");
        cut.Find("details.closed-findings .finding-closed .muted").TextContent.ShouldBe("Scope, also asked by Newcomer developer · kept as is");
    }

    [Fact]
    public async Task Keep_as_is_closes_the_finding_without_asking_the_AI()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Gaps.Findings.Add(Finding("G1", FindingSeverity.Important));
        });
        var cut = Render(workspace);

        await ClickAsync(Button(cut, "Keep as is"));

        var stored = await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug);
        stored.Gaps.Findings.Single().Status.ShouldBe(FindingStatus.Kept);
        stored.Items.ShouldBeEmpty();
        A.CallTo(H.Model).MustNotHaveHappened();
        cut.WaitForAssertion(() => cut.FindAll("article.finding").ShouldBeEmpty(), TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Keeping_the_Testers_question_about_a_criterion_keeps_that_criterion_despite_the_flag()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Items.Add(new BriefItem
            {
                Id = "B1", Section = BriefSection.AcceptanceCriteria, Text = "It is done when the code works on day 2.",
                SourceIds = ["A1"], Status = ItemStatus.Confirmed, Tester = new LensResult(LensState.Flagged, 1, "Day 2 of what?"),
            });
            session.Items.Add(new BriefItem
            {
                Id = "B2", Section = BriefSection.AcceptanceCriteria, Text = "It is done when no login is asked.",
                SourceIds = ["A1"], Status = ItemStatus.Confirmed, Tester = new LensResult(LensState.Flagged, 1, "Asked where?"),
            });
            session.Gaps.Findings.Add(new GapFinding
            {
                Id = "G1", Lens = Lenses.Tester, Severity = FindingSeverity.Important, Section = "Acceptance Criteria / Deliverables",
                Quote = "the code works on day 2", Problem = "Day 2 of what?", Question = "Is that day 2 of the extension?", Run = 1,
            });
        });
        var cut = Render(workspace);

        await ClickAsync(Button(cut, "Keep as is"));

        var stored = await H.StoredAsync(workspace.Session.ShouldNotBeNull().Slug);
        stored.FindItem("B1")!.Tester.KeptDespiteFlag.ShouldBeTrue("the press kept the criterion the question was about");
        stored.FindItem("B2")!.Tester.KeptDespiteFlag.ShouldBeFalse("a criterion the question doesn't quote keeps waiting for its own decision");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_reader_that_failed_says_so_and_can_be_run_again()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Gaps.Lenses.Add(new LensRun { Lens = Lenses.Newcomer, State = LensState.Passed });
            session.Gaps.Lenses.Add(new LensRun { Lens = Lenses.Tester, State = LensState.Failed, Error = "The reply couldn't be read, twice in a row." });
        });

        var cut = Render(workspace);

        var chips = cut.FindAll(".reader-status .chip");
        var tester = chips.Single(c => c.TextContent.Contains("Tester:", StringComparison.Ordinal));
        tester.TextContent.ShouldContain("failed to run");
        tester.TextContent.ShouldNotContain("nothing to ask");
        ButtonTexts(tester).ShouldBe(["run again"]);
        var newcomer = chips.Single(c => c.TextContent.Contains("Newcomer", StringComparison.Ordinal));
        newcomer.TextContent.ShouldContain("nothing to ask");
        ButtonTexts(newcomer).ShouldBeEmpty();
        chips.Single(c => c.TextContent.Contains("Scope:", StringComparison.Ordinal)).TextContent.ShouldContain("not run");
    }

    [Fact]
    public async Task What_became_of_an_answer_is_shown_where_its_question_was()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Gaps.Lenses.Add(new LensRun { Lens = Lenses.Scope, State = LensState.Flagged });
            session.Gaps.Findings.AddRange([Finding("G1", FindingSeverity.Blocker), Finding("G2", FindingSeverity.Blocker), Finding("G3", FindingSeverity.Important)]);
        });
        var cut = Render(workspace);
        cut.FindAll(".last-answered").ShouldBeEmpty();

        var second = cut.FindAll("article.finding")[1];
        await ClickAsync(second.QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "I don't know"));

        cut.WaitForAssertion(() => cut.Find(".last-answered .kvasir-note").TextContent.ShouldContain("Kept as an open question."), TimeSpan.FromSeconds(10));
        A.CallTo(() => H.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._)).MustNotHaveHappened();
        cut.Find(".last-answered .finding-question").TextContent.ShouldBe("Question G2?");
        // It stands between the two questions that are still open, where the answered one was.
        cut.FindAll("article.finding, .last-answered").Select(e => e.QuerySelector(".finding-question")!.TextContent)
            .ShouldBe(["Question G1?", "Question G2?", "Question G3?"]);
        cut.FindAll("article.finding").Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("_Not yet discussed._", false)]
    [InlineData("Not yet discussed", false)]
    [InlineData("(missing)", false)]
    [InlineData("the parcel arrives on time", true)]
    public async Task A_finding_about_an_empty_section_shows_no_quote(string quote, bool shown)
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Gaps.Findings.Add(new GapFinding { Id = "G1", Lens = Lenses.Scope, Severity = FindingSeverity.Blocker, Quote = quote, Problem = "Problem.", Question = "Question?", Run = 1 });
        });

        var cut = Render(workspace);

        cut.FindAll("article.finding blockquote").Count.ShouldBe(shown ? 1 : 0);
    }
}
