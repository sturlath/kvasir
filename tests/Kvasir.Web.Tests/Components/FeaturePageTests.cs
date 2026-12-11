using Bunit;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Hosting;
using Kvasir.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// Which step a feature opens on, and what stays on screen when the Export step asks Kvasir for
/// something. The aim is the shortest way through: nobody is sent to another step and back for
/// something that needs no answer from them.
/// </summary>
public sealed class FeaturePageTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private const string Goal = "Depot staff see the parcels that will arrive late today.";
    private const string Criterion = "It is done when a late parcel shows on the depot screen within a minute.";
    private const string SummaryLine = "Depot staff see late parcels on their screen, so they can call the customer first.";

    private IRenderedComponent<FeaturePage> Page(string slug)
    {
        H.UseModules(Context.Services);
        Context.Services.AddSingleton(new KvasirRuntime(KvasirMode.Local));
        Context.Services.AddSingleton(H.NewWorkspace());
        var cut = Context.Render<FeaturePage>(p => p.Add(x => x.Slug, slug));
        cut.WaitForAssertion(() => cut.Find(".stage-col h2"), Patience);
        return cut;
    }

    private Task<FeatureSession> SenderAsync() => H.NewFeatureAsync("Late parcel alerts", session =>
    {
        H.Confirm(session, BriefSection.Summary, SummaryLine);
        H.Confirm(session, BriefSection.Goals, Goal);
    });

    private async Task<FeatureSession> AcceptedAsync(Action<FeatureSession>? then = null)
    {
        var sender = await SenderAsync();
        var sent = SentBrief.From(ConfirmedBrief.From(sender), new SendStamp("Dana Sender", H.Clock.GetUtcNow(), sender.Id, sender.Revision));
        KvasirFile.TryWrite(sent, out var text, out var error).ShouldBeTrue(error);
        var read = KvasirFile.TryRead(text);
        var session = await new ReceivedImporter(H.Store, H.Starter, H.Editor, H.Clock)
            .OpenAsync(new ReceiveChoice(read.Brief!, read.Checksum!, ReceivedMode.Accepted, null, null), Ct);
        if (then is not null)
        {
            then(session);
            await H.Store.SaveAsync(session, Ct);
        }

        return session;
    }

    private static string StepOnScreen(IRenderedComponent<FeaturePage> cut) => cut.Find(".stage-col h2").TextContent.Trim();

    // ---- Where a feature opens ----

    [Fact]
    public async Task A_brief_accepted_as_it_is_opens_on_the_Plan_step_and_that_starts_no_plan()
    {
        var session = await AcceptedAsync();

        var cut = Page(session.Slug);

        StepOnScreen(cut).ShouldBe("Plan");
        cut.Find("#plan-answer").ShouldNotBeNull();
        A.CallTo(H.Model).MustNotHaveHappened();
        var stored = await H.Store.LoadAsync(session.Slug, Ct);
        stored.ShouldNotBeNull().Plan.ShouldBeNull("opening the step is not planning");
        stored.Stage.ShouldBe(Stage.Ready);

        // Someone who only passes the brief on is one press away from doing so.
        await ClickAsync(cut.Find(".plan-skip button"));
        StepOnScreen(cut).ShouldBe("Export");
        ShowFiles(cut);
        cut.WaitForAssertion(() => cut.Find(".send-brief"), Patience);
        cut.Find(".export-needs").TextContent.ShouldNotContain("Still empty in your plan");
    }

    [Fact]
    public async Task Once_there_is_a_plan_an_accepted_brief_opens_where_the_feature_is()
    {
        var session = await AcceptedAsync(s => H.Editor.AddByRequester(s, BriefSection.PlanApproach, null, "Read late parcels from the tracking feed."));

        var cut = Page(session.Slug);

        StepOnScreen(cut).ShouldBe("Export");
    }

    [Fact]
    public async Task A_feature_that_was_not_received_opens_on_its_own_step()
    {
        var session = await H.NewFeatureAsync(setup: s =>
        {
            H.Confirm(s, BriefSection.Goals, Goal);
            s.Stage = Stage.Gaps;
        });

        var cut = Page(session.Slug);

        StepOnScreen(cut).ShouldBe("Gaps");
        cut.FindAll("#plan-step").ShouldBeEmpty();
    }

    // ---- Find gaps ----

    private Task<FeatureSession> ReadyForGapsAsync() => H.NewFeatureAsync(setup: s =>
    {
        H.Confirm(s, BriefSection.ProblemAndContext, "Depot staff learn of late parcels only when the customer calls.");
        H.Confirm(s, BriefSection.Goals, Goal);
        s.ReadyForGaps = true;
        s.Stage = Stage.Interview;
    });

    /// <summary>The summary call gets a suggestion; each reader finds nothing.</summary>
    private void SummaryThenReaders(string source)
    {
        A.CallTo(() => H.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest request, CancellationToken _) => Task.FromResult(new ModelReply(request.JsonReply
                ? $$"""{"say":"Here is a summary.","question":"Does it fit?","suggestions":[{"section":"summary","text":"{{SummaryLine}}","sources":["{{source}}"]}]}"""
                : "LENS: " + LensName(request) + "\nVERDICT: no findings")));

        static string LensName(ModelRequest request) =>
            System.Text.RegularExpressions.Regex.Match(request.SystemPrompt, "# Lens: (.+)").Groups[1].Value.Trim();
    }

    [Fact]
    public async Task Find_gaps_starts_the_readers_in_one_press_with_a_summary_waiting_beside_them()
    {
        var session = await ReadyForGapsAsync();
        SummaryThenReaders(session.Answers[0].Id);
        var cut = Page(session.Slug);
        StepOnScreen(cut).ShouldBe("Interview");

        await ClickFreshAsync(() => Button(cut, "Find gaps →"));

        cut.WaitForAssertion(() => H.Store.LoadAsync(session.Slug, Ct).GetAwaiter().GetResult()!.Gaps.Runs.ShouldBe(1), Patience);
        StepOnScreen(cut).ShouldBe("Gaps");
        var calls = Fake.GetCalls(H.Model).Select(c => c.GetArgument<ModelRequest>(0)!).ToList();
        calls[0].JsonReply.ShouldBeTrue("the summary is asked for before the readers start");
        calls.Skip(1).ShouldAllBe(r => !r.JsonReply);
        var stored = (await H.Store.LoadAsync(session.Slug, Ct))!;
        stored.Items.Where(i => i.Section == BriefSection.Summary).ShouldHaveSingleItem().Status.ShouldBe(ItemStatus.Suggested, "it waits for the requester's Accept");
    }

    [Fact]
    public async Task Opening_another_step_while_the_summary_is_written_starts_no_readers()
    {
        var session = await ReadyForGapsAsync();
        var cut = Page(session.Slug);
        var call = H.BlockModel(honoursCancellation: false);

        var pressing = ClickFreshAsync(() => Button(cut, "Find gaps →"));
        await call.Started.Task.WaitAsync(Patience, Ct);
        await ClickFreshAsync(() => cut.FindAll(".stage-rail .stage-btn").Single(b => b.QuerySelector(".stage-label")!.TextContent == "Interview"));
        call.Reply.SetResult(new ModelReply($$"""{"say":"Here is a summary.","question":"Does it fit?","suggestions":[{"section":"summary","text":"{{SummaryLine}}","sources":["{{session.Answers[0].Id}}"]}]}"""));
        await pressing.WaitAsync(Patience, Ct);

        StepOnScreen(cut).ShouldBe("Interview");
        Fake.GetCalls(H.Model).Count().ShouldBe(1, "only the summary was asked for");
        (await H.Store.LoadAsync(session.Slug, Ct))!.Gaps.Runs.ShouldBe(0);
    }

    [Fact]
    public async Task Opening_the_Gaps_step_from_the_rail_starts_nothing()
    {
        var session = await ReadyForGapsAsync();
        var cut = Page(session.Slug);

        await ClickFreshAsync(() => cut.FindAll(".stage-rail .stage-btn").Single(b => b.QuerySelector(".stage-label")!.TextContent == "Gaps"));

        StepOnScreen(cut).ShouldBe("Gaps");
        Button(cut, "Let the readers read the brief").ShouldNotBeNull();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task Open_findings_named_in_Export_are_one_press_from_the_Gaps_step()
    {
        var session = await H.NewFeatureAsync(setup: s =>
        {
            H.Confirm(s, BriefSection.Goals, Goal);
            s.Gaps.Runs = 1;
            s.Gaps.Findings.Add(new GapFinding { Id = "G1", Lens = Lenses.Scope, Problem = "P.", Question = "Which sites?", Run = 1 });
            s.Gaps.TeachBack = "I would build a list of late parcels.";
            s.Stage = Stage.Ready;
        });
        var cut = Page(session.Slug);
        StepOnScreen(cut).ShouldBe("Export");
        cut.Find(".gate-list").TextContent.ShouldContain("1 reader finding is still open.");
        cut.Find(".gate-teach-back").TextContent.ShouldContain("You haven't said whether the newcomer developer understood the brief");

        await ClickFreshAsync(() => cut.Find(".gate-open-gaps"));

        StepOnScreen(cut).ShouldBe("Gaps");
        cut.Find("article.finding").TextContent.ShouldContain("Which sites?");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    // ---- A summary asked for in the Export step ----

    private Task<FeatureSession> WithoutSummaryAsync() => H.NewFeatureAsync(setup: s =>
    {
        H.Confirm(s, BriefSection.Goals, Goal);
        H.Confirm(s, BriefSection.AcceptanceCriteria, Criterion);
        s.Stage = Stage.Ready;
    });

    [Fact]
    public async Task A_summary_asked_for_in_Export_is_written_there_and_waits_in_the_brief_beside_it()
    {
        var session = await WithoutSummaryAsync();
        var source = session.Answers[0].Id;
        var cut = Page(session.Slug);
        ShowFiles(cut);
        cut.WaitForAssertion(() => cut.Find("[aria-label='Ask me about Summary']"), Patience);
        cut.Find("[aria-label='Ask me about Summary']").TextContent.Trim().ShouldBe("Have Kvasir suggest one");

        H.ModelReplies($$"""
            {"say":"I've written a short Summary from the lines you've already confirmed.","question":"Is anything missing from it?",
             "suggestions":[{"section":"summary","text":"{{SummaryLine}}","sources":["{{source}}"]}]}
            """);
        await ClickFreshAsync(() => cut.Find("[aria-label='Ask me about Summary']"));

        // Nobody is sent to the interview and back for a line that needs no answer from them.
        cut.WaitForAssertion(() => cut.Find(".need-waiting"), Patience);
        StepOnScreen(cut).ShouldBe("Export");
        cut.FindAll("[aria-label='Ask me about Summary']").ShouldBeEmpty();
        cut.FindAll(".need-waiting").Count.ShouldBe(2, "the list of empty parts and the card for the next person both say where the line is");
        var waiting = cut.Find(".brief-panel li.brief-item.suggestion");
        waiting.TextContent.ShouldContain(SummaryLine);
        cut.Find(".waiting-lines").TextContent.ShouldContain("1 suggested line is waiting.");

        // It is a suggestion like any other: nothing of it is exported until it is accepted.
        ConfirmedBrief.From((await H.Store.LoadAsync(session.Slug, Ct))!).Lines(BriefSection.Summary).ShouldBeEmpty();
        await ClickAsync(waiting.QuerySelectorAll("button").Single(b => b.TextContent.Trim() == "Accept"));
        cut.WaitForAssertion(() => cut.FindAll(".need-waiting").ShouldBeEmpty(), Patience);
        StepOnScreen(cut).ShouldBe("Export");
        cut.Find(".send-summary").TextContent.ShouldBe(SummaryLine);
    }

    [Fact]
    public async Task When_Kvasir_has_to_ask_first_the_question_is_put_in_the_conversation_with_a_way_back()
    {
        var session = await WithoutSummaryAsync();
        var cut = Page(session.Slug);
        ShowFiles(cut);
        cut.WaitForAssertion(() => cut.Find("[aria-label='Ask me about Summary']"), Patience);

        H.ModelReplies("""{"say":"I need a little more first.","question":"Who is this for?","suggestions":[]}""");
        await ClickFreshAsync(() => cut.Find("[aria-label='Ask me about Summary']"));

        cut.WaitForAssertion(() => StepOnScreen(cut).ShouldBe("Interview"), Patience);
        cut.FindAll(".turn-kvasir .turn-text")[^1].TextContent.ShouldContain("Who is this for?");
        ButtonTexts(cut.Find(".stage-col")).ShouldContain("Back to Export →");
    }

    [Fact]
    public async Task Opening_another_step_while_the_summary_is_written_keeps_that_step_on_screen()
    {
        var session = await WithoutSummaryAsync();
        var cut = Page(session.Slug);
        ShowFiles(cut);
        cut.WaitForAssertion(() => cut.Find("[aria-label='Ask me about Summary']"), Patience);

        var call = H.BlockModel(honoursCancellation: true);
        var asking = ClickFreshAsync(() => cut.Find("[aria-label='Ask me about Summary']"));
        await call.Started.Task.WaitAsync(Patience, Ct);
        await ClickFreshAsync(() => cut.FindAll(".stage-rail .stage-btn").Single(b => b.QuerySelector(".stage-label")!.TextContent == "Gaps"));
        StepOnScreen(cut).ShouldBe("Gaps");

        // Kvasir asks a question instead of suggesting, which would have opened the conversation.
        call.Reply.SetResult(new ModelReply("""{"say":"I need a little more first.","question":"Who is this for?","suggestions":[]}"""));
        await asking.WaitAsync(Patience, Ct);

        StepOnScreen(cut).ShouldBe("Gaps");
    }

    [Fact]
    public async Task Another_empty_part_is_still_asked_about_in_the_conversation()
    {
        var session = await WithoutSummaryAsync();
        var cut = Page(session.Slug);
        ShowFiles(cut);
        cut.WaitForAssertion(() => cut.Find("[aria-label='Ask me about Hypothesis']"), Patience);

        H.ModelReplies("""{"say":"About the hypothesis.","question":"What do you expect to change, and how would you notice?","suggestions":[]}""");
        await ClickFreshAsync(() => cut.Find("[aria-label='Ask me about Hypothesis']"));

        cut.WaitForAssertion(() => StepOnScreen(cut).ShouldBe("Interview"), Patience);
        cut.FindAll(".turn-kvasir .turn-text")[^1].TextContent.ShouldContain("how would you notice?");
    }
}
