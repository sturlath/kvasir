using System.Runtime.CompilerServices;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Egm;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// The developer's part: what a developer who received a brief adds about how to build it. It is
/// kept apart from the brief, only accepted lines reach an output, only the outputs made for the
/// plan print it, and each of them says whose it is.
/// </summary>
public sealed class DeveloperPlanTests : IDisposable
{
    private const string Approach = "Read late parcels from the tracking feed once a minute.";
    private const string Slice = "First slice: the depot list shows late parcels, without sorting.";
    private const string Question = "Does a parcel that changes vans keep its planned time?";
    private const string Unaccepted = "A plan line nobody accepted.";

    private readonly ManualClock _clock = new(TestData.Start.AddDays(1));
    private readonly BriefEditor _editor;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kvasir-plan-" + Guid.NewGuid().ToString("N"));

    public DeveloperPlanTests() => _editor = new BriefEditor(_clock);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private FeatureSession Open(SentBrief sent, ReceivedMode mode)
    {
        var read = KvasirFile.TryRead(KvasirFileTests.Write(sent));
        read.Ok.ShouldBeTrue(read.Error);
        var session = new FeatureSession { Id = "f2", Slug = "received", Title = read.Brief!.Title, CreatedAt = _clock.GetUtcNow(), UpdatedAt = _clock.GetUtcNow() };
        _editor.AddReceived(session, read.Brief, read.Checksum!, mode);
        return session;
    }

    private FeatureSession Received(ReceivedMode mode = ReceivedMode.Accepted) =>
        Open(KvasirFileTests.Sent(new RenderedFilesTests().FullSession()), mode);

    /// <summary>A brief accepted as it is, with a developer's part: three accepted lines and one suggestion.</summary>
    private FeatureSession Planned()
    {
        var session = Received();
        session.Plan = new PlanState();
        _editor.Confirmed(session, BriefSection.PlanApproach, Approach);
        _editor.Confirmed(session, BriefSection.PlanSlices, Slice);
        var question = _editor.Confirmed(session, BriefSection.PlanQuestions, Question);
        question.WhoMightKnow = "The requester";
        _editor.Suggested(session, BriefSection.PlanRisks, Unaccepted);
        return session;
    }

    [Fact]
    public void A_suggested_plan_line_is_absent_from_the_plan_and_from_everything_made_of_it()
    {
        var session = Planned();

        var brief = ConfirmedBrief.From(session);

        brief.HasPlan.ShouldBeTrue();
        brief.Plan.Keys.ShouldBe(Sections.PlanSections, ignoreOrder: true);
        brief.Lines(BriefSection.PlanApproach).ShouldHaveSingleItem().Text.ShouldBe(Approach);
        brief.Lines(BriefSection.PlanRisks).ShouldBeEmpty();
        DeveloperPlan.Build(brief).ToMarkdown().ShouldNotContain(Unaccepted);
        ConfluencePageRenderer.Render(brief, "a1").ShouldNotContain(Unaccepted);
        KvasirFileTests.Write(KvasirFileTests.Sent(session)).ShouldNotContain(Unaccepted);
        KvasirFileTests.Sent(session).Lines(BriefSection.PlanRisks).ShouldBeEmpty();
    }

    [Fact]
    public void Only_the_outputs_made_for_the_plan_hold_it_and_each_says_whose_it_is()
    {
        var brief = ConfirmedBrief.From(Planned());

        // The brief's own files and fields are the requester's agreement with the team: no plan in them.
        foreach (var output in new[]
                 {
                     BriefMarkdownRenderer.Render(brief),
                     PlanningPage.Build(brief).ToMarkdown(),
                     AhaTextRenderer.Render(brief).DescriptionText,
                     AhaTextRenderer.BuildDocument(brief).ToMarkdown(),
                     EgmConceptBrief.Build(brief).ToMarkdown(),
                 })
        {
            output.ShouldNotContain(Approach);
            output.ShouldNotContain(Slice);
            output.ShouldNotContain(Question);
        }

        foreach (var output in new[]
                 {
                     DeveloperPlan.Build(brief).ToMarkdown(),
                     ConfluencePageRenderer.Render(brief, "a1"),
                     SentBriefDocument.Build(SentBrief.From(brief, new SendStamp("Robin Developer", KvasirFileTests.SentAt, "f2", 3))).ToMarkdown(),
                 })
        {
            output.ShouldContain(Approach);
            output.ShouldContain(Slice);
            output.ShouldContain(Question);
            output.ShouldContain(DeveloperPlan.Note);
            output.IndexOf(DeveloperPlan.Heading, StringComparison.OrdinalIgnoreCase).ShouldBeGreaterThan(0);
        }
    }

    [Fact]
    public void The_plan_file_is_unchanged() =>
        RenderedFilesTests.Golden("developer-plan.md", DeveloperPlan.Build(ConfirmedBrief.From(Planned())).ToMarkdown());

    [Fact]
    public void The_page_a_tool_creates_with_a_plan_is_unchanged() =>
        RenderedFilesTests.Golden("confluence-page-with-plan.xml", ConfluencePageRenderer.Render(ConfirmedBrief.From(Planned()), "a1"));

    [Fact]
    public void The_Kvasir_file_with_a_plan_is_unchanged() =>
        RenderedFilesTests.Golden("kvasir-file-with-plan.md", KvasirFileTests.Write(KvasirFileTests.Sent(Planned(), "Robin Developer")));

    [Fact]
    public void A_brief_without_a_plan_gives_the_page_it_gave_before()
    {
        var session = Received();
        session.Plan = new PlanState();
        _editor.Suggested(session, BriefSection.PlanSlices, Unaccepted);

        var page = ConfluencePageRenderer.Render(ConfirmedBrief.From(session), "a1");

        page.ShouldNotContain(DeveloperPlan.Heading);
        page.ShouldNotContain(Unaccepted);
        new DeveloperPlanFile().AppliesTo(ConfirmedBrief.From(session)).ShouldBeFalse();
        KvasirFileTests.Sent(session).Plan.ShouldBeNull();
    }

    [Fact]
    public void The_plan_does_not_change_how_ready_the_brief_is()
    {
        var before = ConfirmedBrief.From(Received()).Readiness;

        var after = ConfirmedBrief.From(Planned()).Readiness;

        after.DorLevel.ShouldBe(before.DorLevel);
        after.MissingForNextLevel.ShouldBe(before.MissingForNextLevel);
        after.KickoffCoverage.ShouldBe(before.KickoffCoverage);
    }

    [Fact]
    public void A_feature_that_was_not_received_has_no_developers_part()
    {
        var session = _editor.Dor2Session();
        var answer = session.AddAnswer("We would read the feed.");

        Should.Throw<BriefRuleException>(() => _editor.AddByRequester(session, BriefSection.PlanApproach, null, Approach)).Message.ShouldBe(BriefEditor.NoPlanHere);
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.PlanSlices, null, Slice, [answer.Id])).Message.ShouldBe(BriefEditor.NoPlanHere);

        session.CanPlan.ShouldBeFalse();
        session.Items.ShouldNotContain(i => Sections.IsPlan(i.Section));
        ConfirmedBrief.From(session).HasPlan.ShouldBeFalse();
        ConfirmedBrief.From(session).PlanStarted.ShouldBeFalse();
    }

    [Fact]
    public void The_plan_stays_open_while_the_brief_is_locked()
    {
        var session = Received();
        var answer = session.AddAnswer("We would read the feed once a minute.", inPlan: true);

        var written = _editor.AddByRequester(session, BriefSection.PlanApproach, null, Approach);
        var suggested = _editor.AddSuggestion(session, BriefSection.PlanSlices, null, Slice, [answer.Id]);
        _editor.Confirm(session, suggested.Id, suggested.Revision);
        _editor.Edit(session, written.Id, "Read late parcels from the tracking feed every minute.");
        _editor.Reject(session, suggested.Id);

        session.IsLocked(written).ShouldBeFalse();
        ConfirmedBrief.From(session).Lines(BriefSection.PlanApproach).ShouldHaveSingleItem().Text.ShouldBe("Read late parcels from the tracking feed every minute.");
        ConfirmedBrief.From(session).Lines(BriefSection.PlanSlices).ShouldBeEmpty();

        // The brief itself is still closed.
        Should.Throw<BriefRuleException>(() => _editor.AddByRequester(session, BriefSection.Goals, null, "One more goal.")).Message.ShouldBe(BriefEditor.AcceptedAsReceived);
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.Goals, null, "One more goal.", [answer.Id])).Message.ShouldBe(BriefEditor.AcceptedAsReceived);
    }

    [Fact]
    public void A_line_of_one_part_cannot_replace_a_line_of_the_other()
    {
        var session = Received(ReceivedMode.Reviewed);
        var said = session.AddAnswer("Depot staff need this before the morning shift.");
        var answer = session.AddAnswer("We would read the feed.", inPlan: true);
        var goal = _editor.Confirmed(session, BriefSection.Goals, "Depot staff see late parcels.");
        var approach = _editor.Confirmed(session, BriefSection.PlanApproach, Approach);

        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.PlanSlices, null, Slice, [answer.Id], replaces: goal.Id))
            .Message.ShouldBe(BriefEditor.OtherPart);
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.Goals, null, "Another goal.", [said.Id], replaces: approach.Id))
            .Message.ShouldBe(BriefEditor.OtherPart);

        var replacement = _editor.AddSuggestion(session, BriefSection.PlanApproach, null, "Read the feed every five minutes.", [answer.Id], replaces: approach.Id);
        _editor.Confirm(session, replacement.Id, replacement.Revision);
        ConfirmedBrief.From(session).Lines(BriefSection.PlanApproach).ShouldHaveSingleItem().Text.ShouldBe("Read the feed every five minutes.");
        ConfirmedBrief.From(session).Lines(BriefSection.Goals).ShouldContain(l => l.Text == "Depot staff see late parcels.");
    }

    [Fact]
    public void What_the_developer_said_supports_the_plan_only_and_the_plan_rests_on_nothing_else()
    {
        var session = Received(ReceivedMode.Reviewed);
        var said = session.AddAnswer("Depot staff need this before the morning shift.");
        var planned = session.AddAnswer("We would read the feed.", inPlan: true);
        var material = session.Materials[0].Id;

        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.Goals, null, "The feed is read once a minute.", [planned.Id]))
            .Message.ShouldBe(BriefEditor.OtherPartSource);
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.Goals, null, "The feed is read once a minute.", [said.Id, planned.Id]))
            .Message.ShouldBe(BriefEditor.OtherPartSource);
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.PlanApproach, null, Approach, [said.Id]))
            .Message.ShouldBe(BriefEditor.OtherPartSource);
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.PlanApproach, null, Approach, [material]))
            .Message.ShouldBe(BriefEditor.OtherPartSource, "the brief alone is not a plan");

        _editor.AddSuggestion(session, BriefSection.PlanApproach, null, Approach, [planned.Id, material]).Status.ShouldBe(ItemStatus.Suggested);
        _editor.AddSuggestion(session, BriefSection.Goals, null, "Depot staff see late parcels before the morning shift.", [said.Id]).Status.ShouldBe(ItemStatus.Suggested);

        // What the developer writes or changes by hand in the plan is theirs, and marked so.
        var written = _editor.AddByRequester(session, BriefSection.PlanRisks, null, "The feed may lag behind.");
        _editor.Edit(session, written.Id, "The feed may lag a minute behind.");
        written.SourceIds.Select(session.FindAnswer).ShouldAllBe(a => a!.InPlan);
        var goal = _editor.AddByRequester(session, BriefSection.Goals, null, "Fewer late parcels.");
        goal.SourceIds.Select(session.FindAnswer).ShouldAllBe(a => !a!.InPlan);

        var stored = SessionJson.Deserialize(SessionJson.Serialize(session));
        stored.Answers.Where(a => a.InPlan).Select(a => a.Id).ShouldBe(session.Answers.Where(a => a.InPlan).Select(a => a.Id));
        SessionJson.Serialize(new RenderedFilesTests().FullSession()).ShouldNotContain("inPlan");
    }

    [Fact]
    public void The_plan_parts_are_listed_as_empty_only_once_a_plan_was_started_and_questions_never()
    {
        var session = Received();
        ExportNeeds.WholeBrief(ConfirmedBrief.From(session)).ShouldNotContain(n => Sections.IsPlan(n.Section));

        session.Plan = new PlanState();
        ExportNeeds.Plan(ConfirmedBrief.From(session)).Select(n => (n.Section, n.Met)).ShouldBe(
        [
            (BriefSection.PlanApproach, false), (BriefSection.PlanSlices, false), (BriefSection.PlanRisks, false), (BriefSection.PlanEstimate, false),
        ]);

        _editor.Confirmed(session, BriefSection.PlanSlices, Slice);
        _editor.Suggested(session, BriefSection.PlanRisks, Unaccepted);
        var needs = ExportNeeds.WholeBrief(ConfirmedBrief.From(session)).Where(n => Sections.IsPlan(n.Section)).ToList();
        needs.Single(n => n.Section == BriefSection.PlanSlices).Met.ShouldBeTrue();
        needs.Single(n => n.Section == BriefSection.PlanRisks).Met.ShouldBeFalse("a suggestion fills nothing");
        needs.ShouldNotContain(n => n.Section == BriefSection.PlanQuestions);
        ConfluenceExportNeeds.For(ConfirmedBrief.From(session)).ShouldBe(ExportNeeds.WholeBrief(ConfirmedBrief.From(session)));
    }

    [Fact]
    public async Task The_plan_file_is_written_only_while_there_is_a_plan()
    {
        var ct = TestContext.Current.CancellationToken;
        using var store = new FolderFeatureStore(_root, _clock, [new BriefFile(), new PlanningPageFile(), new DeveloperPlanFile()]);
        var created = await store.CreateAsync("Late parcel alerts", null, ct);
        _editor.AddReceived(created, KvasirFileTests.Sent(new RenderedFilesTests().FullSession()), "ab12", ReceivedMode.Accepted);
        await store.SaveAsync(created, ct);
        var file = Path.Combine(_root, created.Slug, DeveloperPlan.FileName);
        File.Exists(file).ShouldBeFalse("a brief with no plan has no plan file");
        File.Exists(Path.Combine(_root, created.Slug, PlanningPage.FileName)).ShouldBeTrue();

        var line = _editor.AddByRequester(created, BriefSection.PlanApproach, null, Approach);
        await store.SaveAsync(created, ct);
        (await File.ReadAllTextAsync(file, ct)).ShouldContain(Approach);

        _editor.Reject(created, line.Id);
        await store.SaveAsync(created, ct);
        File.Exists(file).ShouldBeFalse("a file for a part the brief no longer has would only go stale");
    }

    // ---- The plan in a Kvasir file ----

    [Fact]
    public void The_plan_travels_and_arrives_locked_when_the_brief_is_accepted_as_it_is()
    {
        var sent = KvasirFileTests.Sent(Planned(), "Robin Developer");

        var session = Open(sent, ReceivedMode.Accepted);

        var approach = session.Confirmed(BriefSection.PlanApproach).ShouldHaveSingleItem();
        approach.Text.ShouldBe(Approach);
        approach.Origin.ShouldBe(ItemOrigin.Import);
        session.IsLocked(approach).ShouldBeTrue();
        session.Confirmed(BriefSection.PlanQuestions).ShouldHaveSingleItem().WhoMightKnow.ShouldBe("The requester");
        Should.Throw<BriefRuleException>(() => _editor.Edit(session, approach.Id, "Something else.")).Message.ShouldBe(BriefEditor.AcceptedAsReceived);

        // The receiver may add to the plan, and what they add is theirs to change.
        var own = _editor.AddByRequester(session, BriefSection.PlanRisks, null, "The feed may lag behind.");
        session.IsLocked(own).ShouldBeFalse();

        var brief = ConfirmedBrief.From(session);
        brief.Lines(BriefSection.PlanSlices).ShouldHaveSingleItem().Text.ShouldBe(Slice);
        BriefSummary.Of(sent).Facts.Single(f => f.Name == DeveloperPlan.Heading).Value
            .ShouldBe("3 lines in 3 of 5 parts, 1 of them questions for the requester. Written by a developer, not confirmed by the requester");

        // The plan that came is kept as material of its own, apart from the brief's.
        session.Materials.Count.ShouldBe(2);
        session.Materials[0].IsPlan.ShouldBeFalse();
        session.Materials[0].Text.ShouldNotContain(Approach);
        session.Materials[0].Text.ShouldNotContain(DeveloperPlan.Heading);
        session.Materials[1].IsPlan.ShouldBeTrue();
        session.Materials[1].Text.ShouldContain(Approach);
        session.Materials[1].Text.ShouldContain(DeveloperPlan.Note);
        approach.SourceIds.ShouldBe([session.Materials[1].Id]);
        session.Confirmed(BriefSection.Goals).ShouldAllBe(i => i.SourceIds.SequenceEqual(new[] { session.Materials[0].Id }));
    }

    [Fact]
    public void A_plan_that_came_with_a_brief_supports_no_line_of_the_brief()
    {
        var session = Open(KvasirFileTests.Sent(Planned(), "Robin Developer"), ReceivedMode.Reviewed);
        var said = session.AddAnswer("Yes, the feed is read once a minute.");
        var planned = session.AddAnswer("We would keep the one-minute job.", inPlan: true);
        var received = session.Materials.Single(m => m.IsPlan).Id;

        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.SolutionDirection, null, Approach, [received]))
            .Message.ShouldBe(BriefEditor.OtherPartSource);
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.SolutionDirection, null, Approach, [said.Id, received]))
            .Message.ShouldBe(BriefEditor.OtherPartSource);

        _editor.AddSuggestion(session, BriefSection.PlanApproach, null, "Keep the one-minute job.", [planned.Id, received]).Status.ShouldBe(ItemStatus.Suggested);
        SessionJson.Deserialize(SessionJson.Serialize(session)).Materials.Single(m => m.IsPlan).Id.ShouldBe(received);
    }

    [Fact]
    public void Gone_through_again_a_received_plan_is_suggestions_and_none_of_it_is_in_an_output()
    {
        var session = Open(KvasirFileTests.Sent(Planned(), "Robin Developer"), ReceivedMode.Reviewed);

        var plan = session.Items.Where(i => Sections.IsPlan(i.Section)).ToList();
        plan.Count.ShouldBe(3);
        plan.ShouldAllBe(i => i.Status == ItemStatus.Suggested && i.Origin == ItemOrigin.Import);
        ConfirmedBrief.From(session).HasPlan.ShouldBeFalse();
        ConfluencePageRenderer.Render(ConfirmedBrief.From(session), "a1").ShouldNotContain(Approach);
    }

    [Fact]
    public void Reopening_an_accepted_brief_turns_its_received_plan_into_suggestions_and_keeps_the_receivers_own_lines()
    {
        var session = Open(KvasirFileTests.Sent(Planned(), "Robin Developer"), ReceivedMode.Accepted);
        var own = _editor.AddByRequester(session, BriefSection.PlanRisks, null, "The feed may lag behind.");

        _editor.ReopenReceived(session, PickedUpRole.Reviewer);

        session.Items.Where(i => Sections.IsPlan(i.Section) && i.Origin == ItemOrigin.Import).ShouldAllBe(i => i.Status == ItemStatus.Suggested);
        own.Status.ShouldBe(ItemStatus.Confirmed);
        ConfirmedBrief.From(session).Lines(BriefSection.PlanRisks).ShouldHaveSingleItem().Text.ShouldBe("The feed may lag behind.");
        ConfirmedBrief.From(session).Lines(BriefSection.PlanApproach).ShouldBeEmpty();
    }

    [Fact]
    public void A_file_written_before_there_was_a_plan_still_reads()
    {
        var read = KvasirFile.TryRead(File.ReadAllText(Fixture("kvasir-file-v1.md")));

        read.Ok.ShouldBeTrue(read.Error);
        read.Brief!.Format.ShouldBe(1);
        read.Brief.Plan.ShouldBeNull();
        read.Brief.Sender.ShouldBe("Dana Sender");
        read.Brief.Lines(BriefSection.Goals).ShouldHaveSingleItem().Text.ShouldBe("Fewer parcels go back to the carrier.");

        var session = new FeatureSession { Id = "f3", Slug = "old-file", Title = read.Brief.Title, CreatedAt = _clock.GetUtcNow(), UpdatedAt = _clock.GetUtcNow() };
        _editor.AddReceived(session, read.Brief, read.Checksum!, ReceivedMode.Accepted);
        session.Confirmed(BriefSection.Goals).ShouldHaveSingleItem();
        session.CanPlan.ShouldBeTrue("a brief from an older file can be planned from like any other");
    }

    [Theory]
    [InlineData("a plan in a file of the first format", "\"format\":4", "\"format\":1", 1)]
    [InlineData("a section of the brief among the plan's", "\"section\":\"plan-slices\"", "\"section\":\"goals\"", 4)]
    [InlineData("a plan section among the brief's", "\"section\":\"non-goals\"", "\"section\":\"plan-estimate\"", 4)]
    [InlineData("a plan section twice", "\"section\":\"plan-slices\"", "\"section\":\"plan-risks\"", 4)]
    [InlineData("a plan section in other letters", "\"section\":\"plan-slices\"", "\"section\":\"Plan-Slices\"", 4)]
    [InlineData("a plan that is not a list", "\"plan\":[", "\"plan\":{\"x\":[", 4)]
    public void A_plan_this_version_has_no_place_for_is_refused_whole(string what, string from, string to, int mark)
    {
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(Planned(), "Robin Developer")));
        json.ShouldContain(from, Case.Sensitive, $"the test for {what} must change something");

        var read = KvasirFile.TryRead(KvasirFileTests.Block(json.Replace(from, to, StringComparison.Ordinal), mark));

        read.Ok.ShouldBeFalse(what);
        read.Brief.ShouldBeNull();
        KvasirFile.TryRead(KvasirFileTests.Block(json)).Ok.ShouldBeTrue("the same data unchanged reads");
    }

    [Fact]
    public void A_plan_is_stored_with_the_feature_and_a_feature_without_one_has_none()
    {
        var session = Planned();
        session.Items.RemoveAll(i => i.Section == BriefSection.Figures); // figures have a schema of their own
        session.Plan!.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "How would you build this?", At = _clock.GetUtcNow() });

        var json = SessionJson.Serialize(session);
        var again = SessionJson.Deserialize(json);

        json.ShouldContain("\"schemaVersion\": 3");
        again.Plan.ShouldNotBeNull().Conversation.ShouldHaveSingleItem().Text.ShouldBe("How would you build this?");
        again.Confirmed(BriefSection.PlanSlices).ShouldHaveSingleItem().Text.ShouldBe(Slice);
        SessionJson.Serialize(again).ShouldBe(json);

        var plain = SessionJson.Serialize(new RenderedFilesTests().FullSession());
        plain.ShouldNotContain("\"plan\"");
        SessionJson.Deserialize(plain).Plan.ShouldBeNull();
    }

    private static string Fixture(string name, [CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "Golden", name);
}
