using AngleSharp.Dom;
using Bunit;
using FakeItEasy;
using Kvasir.AI.Interview;
using Kvasir.AI.Models;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Sharing;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Hosting;
using Kvasir.Web.Modules;
using Kvasir.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// The developer's part on screen: the Plan step of a feature that came from someone else, its
/// block under the brief, the way there from Export and back, and the files that carry it.
/// </summary>
public sealed class PlanStepTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private const string Goal = "Depot staff see the parcels that will arrive late today.";
    private const string Approach = "Read late parcels from the tracking feed once a minute.";

    private bool _wired;

    private void Wire()
    {
        if (!_wired)
        {
            H.UseModules(Context.Services);
            Context.Services.AddSingleton(new KvasirRuntime(KvasirMode.Local));
            _wired = true;
        }
    }

    private async Task<SentBrief> SentAsync(Action<FeatureSession>? plan = null)
    {
        var sender = await H.NewFeatureAsync("Late parcel alerts", session =>
        {
            H.Confirm(session, BriefSection.Summary, "Depots learn that a parcel is late only when the customer calls.");
            H.Confirm(session, BriefSection.Goals, Goal);
        });
        if (plan is null)
        {
            return SentBrief.From(ConfirmedBrief.From(sender), new SendStamp("Dana Sender", H.Clock.GetUtcNow(), sender.Id, sender.Revision));
        }

        // A developer who accepted that brief, planned, and sends it on.
        var middle = await OpenAsync(SentBrief.From(ConfirmedBrief.From(sender), new SendStamp("Dana Sender", H.Clock.GetUtcNow(), sender.Id, sender.Revision)), ReceivedMode.Accepted);
        plan(middle);
        await H.Store.SaveAsync(middle, Ct);
        return SentBrief.From(ConfirmedBrief.From(middle), new SendStamp("Robin Developer", H.Clock.GetUtcNow(), middle.Id, middle.Revision));
    }

    private async Task<FeatureSession> OpenAsync(SentBrief sent, ReceivedMode mode)
    {
        KvasirFile.TryWrite(sent, out var text, out var error).ShouldBeTrue(error);
        var read = KvasirFile.TryRead(text);
        read.Ok.ShouldBeTrue(read.Error);
        var importer = new ReceivedImporter(H.Store, H.Starter, H.Editor, H.Clock);
        return await importer.OpenAsync(new ReceiveChoice(read.Brief!, read.Checksum!, mode, mode == ReceivedMode.Reviewed ? PickedUpRole.Reviewer : null, null), Ct);
    }

    private async Task<FeatureWorkspace> AcceptedAsync(Action<FeatureSession>? senderPlan = null)
    {
        var session = await OpenAsync(await SentAsync(senderPlan), ReceivedMode.Accepted);
        var workspace = H.NewWorkspace();
        (await workspace.LoadAsync(session.Slug)).ShouldBeTrue(workspace.Error);
        return workspace;
    }

    private static string PlanReply(string section, string text, string answerId) =>
        $$"""
          {"say":"Noted.","question":"What is the smallest part you could show working first?",
           "suggestions":[{"section":"{{section}}","text":"{{text}}","sources":["{{answerId}}"]}]}
          """;

    private string PlanOnDisk(string slug) => Path.Combine(H.FeaturesFolder, slug, DeveloperPlan.FileName);

    // ---- The step ----

    [Fact]
    public void A_received_feature_has_a_Plan_step_between_Challenge_and_Export()
    {
        H.UseModules(Context.Services);
        var chosen = 0;

        var cut = Context.Render<StageRail>(p => p
            .Add(x => x.Current, Stage.Ready)
            .Add(x => x.Viewing, Stage.Ready)
            .Add(x => x.ShowPlan, true)
            .Add(x => x.OnSelectPlan, EventCallback.Factory.Create(this, () => chosen++)));

        cut.FindAll(".stage-label").Select(l => l.TextContent).ShouldBe(["Idea", "Interview", "Gaps", "Challenge", "Plan", "Export"]);
        cut.FindAll(".stage-num").Select(l => l.TextContent).ShouldBe(["1", "2", "3", "4", "5", "6"]);
        cut.FindAll("[aria-current=step]").ShouldHaveSingleItem().TextContent.ShouldContain("Export");
        ShouldNameNoTool(cut.Find("#plan-step").GetAttribute("title")!, "The Plan step");

        cut.Find("#plan-step").Click();
        chosen.ShouldBe(1);

        cut.Render(p => p.Add(x => x.ViewingPlan, true));
        cut.FindAll("[aria-current=step]").ShouldHaveSingleItem().TextContent.ShouldContain("Plan");
    }

    [Fact]
    public async Task Opening_the_step_asks_its_question_without_the_AI_and_an_answer_becomes_a_suggestion_under_the_brief()
    {
        var workspace = await AcceptedAsync();
        var slug = workspace.Session!.Slug;
        var briefBefore = H.BriefOnDisk(slug);

        var cut = Context.Render<PlanView>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll(".turn-kvasir .turn-text").ShouldHaveSingleItem().TextContent.ShouldBe(InterviewEngine.PlanOpeningText);
        cut.Find(".stage-intro").TextContent.ShouldContain("This step is for the developer.");
        // Looking at the step starts no plan, so someone who only passes the brief on has nothing of a plan in Export.
        workspace.Session!.Plan.ShouldBeNull();
        File.ReadAllText(Path.Combine(H.FeaturesFolder, slug, "session.json")).ShouldNotContain("\"plan\"");
        cut.Find(".plan-skip").TextContent.ShouldContain("Not planning it yourself?");
        ButtonTexts(cut.Find("section")).ShouldBe(["Go to Export →", "Send", "I don't know", "Skip for now"]);
        A.CallTo(H.Model).MustNotHaveHappened();
        ShouldNameNoTool(cut.Find("section").TextContent, "the Plan step");

        H.ModelReplies(PlanReply("plan-approach", Approach, "A1"));
        cut.Find("#plan-answer").Input("We would read late parcels from the tracking feed, once a minute.");
        await ClickAsync(Button(cut, "Send"));

        var session = workspace.Session.ShouldNotBeNull();
        workspace.Error.ShouldBeNull();
        session.Plan!.Conversation.Count.ShouldBe(3);
        session.Conversation.Count.ShouldBe(1, "the interview is left as it was");
        session.Stage.ShouldBe(Stage.Ready);
        var line = session.Items.Single(i => i.Section == BriefSection.PlanApproach);
        line.Status.ShouldBe(ItemStatus.Suggested);
        File.Exists(PlanOnDisk(slug)).ShouldBeFalse("a suggested line is in no file");

        // The line waits in the plan block, and accepting it there is what makes it count.
        var panel = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));
        var block = panel.Find("#plan-block");
        block.QuerySelector("h2")!.TextContent.ShouldBe("Developer's plan");
        var suggestion = block.QuerySelectorAll("li.brief-item.suggestion").ShouldHaveSingleItem();
        suggestion.TextContent.ShouldContain(Approach);
        await ClickAsync(suggestion.QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Accept"));

        ConfirmedBrief.From(workspace.Session!).Lines(BriefSection.PlanApproach).ShouldHaveSingleItem().Text.ShouldBe(Approach);
        File.ReadAllText(PlanOnDisk(slug)).ShouldContain(Approach);
        File.ReadAllText(PlanOnDisk(slug)).ShouldContain(DeveloperPlan.Note);
        H.BriefOnDisk(slug).ShouldBe(briefBefore, "brief.md is the brief, and the plan is not in it");
        cut.Render();
        ButtonTexts(cut.Find("section")).ShouldContain("Go to Export →");
    }

    [Fact]
    public async Task The_plan_can_be_written_while_the_brief_is_locked_and_a_received_plan_line_cannot_be_changed()
    {
        var workspace = await AcceptedAsync(senderPlan: s => H.Editor.AddByRequester(s, BriefSection.PlanApproach, null, Approach));

        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        // The brief is closed, as before.
        var goal = cut.FindAll("li.brief-item.confirmed").First(l => l.TextContent.Contains(Goal, StringComparison.Ordinal));
        ButtonTexts(goal).ShouldBeEmpty();

        // The plan that came with it is closed too, and the receiver can add to it.
        var block = cut.Find("#plan-block");
        var received = block.QuerySelectorAll("li.brief-item.confirmed").ShouldHaveSingleItem();
        received.TextContent.ShouldContain(Approach);
        ButtonTexts(received).ShouldBeEmpty();
        received.QuerySelector(".locked-label")!.TextContent.ShouldBe("Accepted as received");
        block.QuerySelectorAll("button.add-line").Length.ShouldBe(Sections.PlanSections.Count);
        cut.FindAll("button.add-line").Count.ShouldBe(Sections.PlanSections.Count, "no line can be written into the brief itself");

        await workspace.AddAsync(BriefSection.PlanRisks, null, "The feed may lag behind.");
        workspace.Error.ShouldBeNull();
        var own = workspace.Session!.Confirmed(BriefSection.PlanRisks).ShouldHaveSingleItem();
        workspace.Session!.IsLocked(own).ShouldBeFalse();
        await workspace.AddAsync(BriefSection.Goals, null, "One more goal.");
        workspace.Error.ShouldBe(BriefEditor.AcceptedAsReceived);
    }

    [Fact]
    public async Task A_feature_that_was_not_received_shows_no_plan_block_and_takes_no_plan_line()
    {
        var workspace = await OpenAsync(s => H.Confirm(s, BriefSection.Goals, Goal));

        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll("#plan-block").ShouldBeEmpty();
        await workspace.AddAsync(BriefSection.PlanApproach, null, Approach);
        workspace.Error.ShouldBe(BriefEditor.NoPlanHere);
        await workspace.PlanAnswerAsync("We would read the feed.", AnswerKind.Answer);
        workspace.Error.ShouldBe(BriefEditor.NoPlanHere);
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    // ---- From Export to Plan and back ----

    [Fact]
    public async Task Export_sends_an_empty_part_of_the_plan_to_the_Plan_step_and_the_step_leads_back()
    {
        Wire();
        var workspace = await AcceptedAsync();
        await workspace.AddAsync(BriefSection.PlanApproach, null, Approach);
        var asked = new List<BriefSection>();
        var export = Context.Render<ExportView>(p => p
            .Add(x => x.Workspace, workspace)
            .Add(x => x.OnAskAbout, EventCallback.Factory.Create<BriefSection>(this, asked.Add)));
        ShowFiles(export);

        // The brief's own empty parts have no way to the interviewer, which would refuse. The plan's have.
        var needs = export.Find(".export-needs");
        needs.QuerySelector(".needs-locked").ShouldNotBeNull();
        var planNeeds = needs.QuerySelectorAll(".plan-needs li").Select(li => li.QuerySelector(".need-name")!.TextContent).ToList();
        planNeeds.ShouldBe(["Slices", "Technical risks", "Rough estimate"]);
        ButtonTexts(needs).ShouldBe(["Ask me about it", "Ask me about it", "Ask me about it"]);
        await ClickAsync(needs.QuerySelector("[aria-label='Ask me about Technical risks']")!);
        asked.ShouldBe([BriefSection.PlanRisks]);

        // What the feature page does with it: one question about that part, in the Plan step.
        var requests = new List<ModelRequest>();
        var replies = new Queue<string>([
            """{"say":"About the risks.","question":"What could make this harder than it looks?","suggestions":[]}""",
            PlanReply("plan-risks", "The feed may lag behind.", "A2"),
        ]);
        A.CallTo(() => H.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest r, CancellationToken _) =>
            {
                requests.Add(r);
                return Task.FromResult(new ModelReply(replies.Dequeue()));
            });
        await workspace.PlanAskAboutAsync(BriefSection.PlanRisks);
        workspace.Error.ShouldBeNull();
        requests.ShouldHaveSingleItem().Turns[^1].Text.ShouldContain("Focus: plan-risks · ask");
        workspace.Session!.Answers.Count(a => a.InPlan).ShouldBe(1, "asking records no answer; the one there is the line written by hand");

        var back = 0;
        var plan = Context.Render<PlanView>(p => p
            .Add(x => x.Workspace, workspace)
            .Add(x => x.FromExport, true)
            .Add(x => x.OnGoToExport, EventCallback.Factory.Create(this, () => back++)));
        plan.FindAll(".turn-kvasir .turn-text")[^1].TextContent.ShouldContain("What could make this harder than it looks?");
        plan.Markup.ShouldContain("You asked about a part of the plan that was still empty.");

        plan.Find("#plan-answer").Input("The feed may lag behind.");
        await ClickAsync(Button(plan, "Send"));
        requests[^1].Turns[^1].Text.ShouldContain("Focus: plan-risks · answered");
        workspace.Session!.Items.ShouldContain(i => i.Section == BriefSection.PlanRisks && i.Status == ItemStatus.Suggested);

        await ClickAsync(Button(plan, "Back to Export →"));
        back.ShouldBe(1);
        workspace.Session!.Stage.ShouldBe(Stage.Ready, "going to Plan and back does not move the feature");
    }

    // ---- What carries the plan ----

    [Fact]
    public async Task The_plan_file_is_offered_only_when_there_is_a_plan()
    {
        Wire();
        var workspace = await AcceptedAsync();
        IRenderedComponent<DownloadTab> Tab() => Context.Render<DownloadTab>(p => p.Add(x => x.Feature, workspace));

        var without = Tab();
        without.WaitForAssertion(() => without.FindAll("li.brief-file").ShouldNotBeEmpty(), Patience);
        without.FindAll("li.brief-file code").Select(c => c.TextContent).ShouldNotContain(DeveloperPlan.FileName);

        await workspace.AddAsync(BriefSection.PlanApproach, null, Approach);
        var with = Tab();
        with.WaitForAssertion(() => with.FindAll("li.brief-file").ShouldNotBeEmpty(), Patience);
        await ClickAsync(FileButton(with, DeveloperPlan.FileName, "Download"));

        var download = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.download");
        var file = download.Arguments[1].ShouldBeOfType<string>();
        file.ShouldContain(Approach);
        file.ShouldContain(DeveloperPlan.Note);
        file.ShouldContain("Received from Dana Sender");
    }

    [Fact]
    public async Task The_file_for_the_next_person_names_the_plan_and_carries_it()
    {
        Wire();
        H.Settings.Current.YourName = "Robin Developer";
        var workspace = await AcceptedAsync();
        await workspace.AddAsync(BriefSection.PlanApproach, null, Approach);
        await workspace.AddAsync(BriefSection.PlanQuestions, null, "Does a parcel that changes vans keep its planned time?");
        var cut = Context.Render<ExportView>(p => p.Add(x => x.Workspace, workspace));
        ShowFiles(cut);

        var card = cut.Find(".send-brief");
        card.QuerySelector(".facts")!.TextContent.ShouldContain("2 lines in 2 of 5 parts, 1 of them questions for the requester.");
        await ClickAsync(card.QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Download"));

        var file = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.download").Arguments[1].ShouldBeOfType<string>();
        var read = KvasirFile.TryRead(file);
        read.Ok.ShouldBeTrue(read.Error);
        read.Brief!.Sender.ShouldBe("Robin Developer");
        read.Brief.Lines(BriefSection.PlanApproach).ShouldHaveSingleItem().Text.ShouldBe(Approach);
        read.Brief.Lines(BriefSection.Goals).ShouldHaveSingleItem().Text.ShouldBe(Goal);
        read.Brief.Hops.ShouldHaveSingleItem().From.ShouldBe("Dana Sender");
    }

    [Fact]
    public async Task The_first_question_of_the_plan_is_in_the_briefs_language_whatever_the_screens_are_in()
    {
        var workspace = await AcceptedAsync();
        workspace.Session!.Language = "is";

        var cut = Context.Render<PlanView>(p => p.Add(x => x.Workspace, workspace));

        var opening = Kvasir.Core.Text.Texts.For("is")[InterviewEngine.PlanOpeningText];
        opening.ShouldNotBe(InterviewEngine.PlanOpeningText);
        cut.FindAll(".turn-kvasir .turn-text").ShouldHaveSingleItem().TextContent.ShouldBe(opening, "the Plan step writes it down in this language too");
    }
}
