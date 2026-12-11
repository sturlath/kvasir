using Bunit;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Model;
using Kvasir.Web.Components.Shared;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

public sealed class ChallengeViewTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private static ChallengeQuestion Question(string id, string critic, ChallengeStatus status, ChallengeOutcome? outcome = null, int round = 1) => new()
    {
        Id = id,
        Critic = critic,
        Intensity = Intensity.Tough,
        Ask = $"{id} question?",
        Status = status,
        Outcome = outcome,
        Round = round,
    };

    /// <summary>One finished round: two critics, two answers filed and one question skipped.</summary>
    private static void FinishedRound(FeatureSession session)
    {
        session.Challenge.Rounds = 1;
        session.Challenge.Questions.AddRange(
        [
            Question("CH1", Critics.Finance, ChallengeStatus.Answered, ChallengeOutcome.AcceptedConsequence),
            Question("CH2", Critics.Operator, ChallengeStatus.Answered, ChallengeOutcome.OpenQuestion),
            Question("CH3", Critics.Finance, ChallengeStatus.Skipped),
        ]);
    }

    private static string Words(AngleSharp.Dom.IElement element) =>
        string.Join(" ", element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public async Task Every_critic_can_be_picked_including_the_inventor_and_nothing_is_asked_yet()
    {
        var workspace = await OpenAsync();

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        var picks = cut.FindAll(".critic-grid label.critic-pick").Select(l => l.QuerySelector("strong")!.TextContent).ToList();
        picks.ShouldBe([.. Critics.All.Select(Critics.Name)]);
        picks.ShouldContain("Inventor");
        cut.Markup.ShouldContain(Critics.Blurb(Critics.Inventor));
        cut.FindAll(".round-done").ShouldBeEmpty("nothing was asked yet, so there is no round to sum up");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task Three_critics_are_picked_to_start_with()
    {
        var workspace = await OpenAsync();

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll(".critic-grid label.critic-pick").Where(l => l.QuerySelector("input")!.HasAttribute("checked"))
            .Select(l => l.QuerySelector("strong")!.TextContent)
            .ShouldBe(["Skeptical developer", "Everyday user", "Finance / ROI"], ignoreOrder: true);
        cut.Markup.ShouldContain("one or two questions");
    }

    [Fact]
    public async Task An_answer_is_filed_under_the_topic_the_requester_leaves_and_Kvasirs_outcome_comes_first()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Challenge.Rounds = 1;
            var answer = new Answer { Id = session.NextAnswerId(), Kind = AnswerKind.Answer, Text = "Nobody pays for it today.", At = DateTimeOffset.UnixEpoch };
            session.Answers.Add(answer);
            session.Challenge.Questions.Add(new ChallengeQuestion
            {
                Id = "CH1", Critic = Critics.Finance, Intensity = Intensity.Tough, Round = 1,
                Ask = "Customers already pay €9 for this, so why build it?",
                Status = ChallengeStatus.Answered, AnswerId = answer.Id, Note = "That is a real cost.",
                ProposedOutcome = ChallengeOutcome.AcceptedConsequence, TopicNeeded = true, ProposedTopic = "Who pays for it",
            });
        });
        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        var topic = cut.Find("#challenge-topic-CH1");
        topic.GetAttribute("value").ShouldBe("Who pays for it");
        var first = cut.Find(".outcome-choices button");
        first.ClassList.ShouldContain("btn-primary");
        first.TextContent.ShouldContain("Kvasir's suggestion");

        topic.Input("Who pays for moving a delivery day");
        await ClickAsync(cut.Find(".outcome-choices button"));

        var stored = (await H.StoredAsync(workspace.Session!.Slug)).Challenge.Questions.Single();
        (stored.Outcome, stored.Topic).ShouldBe((ChallengeOutcome.AcceptedConsequence, "Who pays for moving a delivery day"));
        Kvasir.Core.Brief.ConfirmedBrief.From(workspace.Session).ChallengeLog.Single().Question.ShouldBe("Who pays for moving a delivery day");
        Kvasir.Core.Brief.BriefMarkdownRenderer.Render(workspace.Session).ShouldNotContain("€9", customMessage: "the critic's premise stays out of the brief");
    }

    [Fact]
    public async Task A_finished_round_is_summed_up_and_another_round_of_Rude_QA_is_offered()
    {
        var workspace = await OpenAsync(FinishedRound);

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        cut.Find(".round-done h3").TextContent.ShouldBe("Round 1 is done");
        Words(cut.Find(".round-summary")).ShouldBe(
            "You answered 2 of 3 questions; 1 was skipped. You filed 1 accepted consequence, 1 open question. The exported brief lists them in its Challenge Log.");
        Words(cut.Find(".round-offer")).ShouldStartWith("Another round of Rude Q&A? The same critics come back with new, deliberately unfair questions.");
        cut.Find("#rude-round").TextContent.ShouldBe("Start a round of Rude Q&A");
        cut.FindAll(".critic-grid").ShouldBeEmpty("the picker opens only when the user asks for it");
        ShouldNameNoTool(cut.Find(".round-done").TextContent, "The round summary");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task While_a_question_waits_no_round_is_offered()
    {
        var workspace = await OpenAsync(session =>
        {
            FinishedRound(session);
            session.Challenge.Questions.Add(Question("CH4", Critics.Finance, ChallengeStatus.Open));
        });

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll(".round-done").ShouldBeEmpty();
        cut.FindAll(".critic-grid").ShouldBeEmpty();
        cut.Find(".challenge-current .finding-question").TextContent.ShouldBe("CH4 question?");
    }

    [Fact]
    public async Task The_offer_starts_a_Rude_round_with_the_critics_of_the_last_one()
    {
        var workspace = await OpenAsync(FinishedRound);
        var requests = new List<ModelRequest>();
        A.CallTo(() => H.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest request, CancellationToken _) =>
            {
                lock (requests)
                {
                    requests.Add(request);
                }

                return Task.FromResult(new ModelReply("CRITIC: x\nINTENSITY: rude\n\nQUESTION 1\nAsk: A new unfair question?\nWhy it matters: It would cost a week.\nClaims: —"));
            });
        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        await ClickAsync(cut.Find("#rude-round"));

        cut.WaitForAssertion(() => cut.FindAll(".challenge-current").ShouldHaveSingleItem(), Patience);
        workspace.Error.ShouldBeNull();
        requests.Count.ShouldBe(2, "the two critics of round 1, not all six");
        requests.ShouldAllBe(r => r.Turns[0].Text.StartsWith("Intensity: rude", StringComparison.Ordinal));
        requests.ShouldAllBe(r => r.SystemPrompt.Contains("Don't ask any of those again.", StringComparison.Ordinal));
        var challenge = workspace.Session.ShouldNotBeNull().Challenge;
        challenge.Rounds.ShouldBe(2);
        challenge.Questions.Where(q => q.Round == 2).Select(q => (q.Critic, q.Intensity)).Order().ShouldBe(
            new[] { (Critics.Finance, Intensity.Rude), (Critics.Operator, Intensity.Rude) }.Order());
        cut.Find(".callout.rude-note").TextContent.ShouldContain("deliberately unfair");
        cut.FindAll(".round-done").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_user_can_choose_critics_and_intensity_for_the_next_round_instead()
    {
        var workspace = await OpenAsync(FinishedRound);
        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        await ClickAsync(cut.Find("#choose-critics"));

        cut.FindAll(".round-done").ShouldBeEmpty();
        cut.FindAll(".critic-grid label.critic-pick").Count.ShouldBe(Critics.All.Count);
        Button(cut, "Start another round").ShouldNotBeNull();

        await ClickAsync(cut.Find("#back-to-offer"));

        cut.FindAll(".round-done").ShouldHaveSingleItem();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_round_in_which_everything_was_skipped_says_so()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Challenge.Rounds = 1;
            session.Challenge.Questions.AddRange(
            [
                Question("CH1", Critics.Inventor, ChallengeStatus.Skipped),
                Question("CH2", Critics.Inventor, ChallengeStatus.Skipped),
            ]);
        });

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        Words(cut.Find(".round-summary")).ShouldBe("None of the 2 questions was answered.");
        Words(cut.Find(".round-offer")).ShouldContain("The same critic comes back");
    }

    [Fact]
    public async Task A_question_that_stands_for_other_critics_names_them_and_shows_their_wording()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Challenge.Rounds = 1;
            var answered = Question("CH1", Critics.Finance, ChallengeStatus.Answered, ChallengeOutcome.AcceptedConsequence);
            answered.AlsoAskedBy = [new CriticAlsoAsked { Critic = Critics.Operator, Question = "Who restarts it at night?" }];
            var current = Question("CH2", Critics.Operator, ChallengeStatus.Open);
            current.AlsoAskedBy =
            [
                new CriticAlsoAsked { Critic = Critics.Finance, Question = "What does a late parcel cost, and who pays for the night shift?" },
                new CriticAlsoAsked { Critic = Critics.SkepticalDeveloper, Question = "Where does the cost of a late parcel come from?" },
            ];
            session.Challenge.Questions.AddRange([answered, current, Question("CH3", Critics.Finance, ChallengeStatus.Open)]);
        });

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        var also = cut.Find(".challenge-current details.also-asked");
        Words(also.QuerySelector("summary")!).ShouldBe($"Also asked by: {Critics.Name(Critics.Finance)}, {Critics.Name(Critics.SkepticalDeveloper)}");
        also.QuerySelectorAll("li").Select(Words).ShouldBe(
        [
            $"{Critics.Name(Critics.Finance)}: What does a late parcel cost, and who pays for the night shift?",
            $"{Critics.Name(Critics.SkepticalDeveloper)}: Where does the cost of a late parcel come from?",
        ]);
        Words(cut.Find("details.closed-findings .finding-closed")).ShouldStartWith(
            $"{Critics.Name(Critics.Finance)}, also asked by {Critics.Name(Critics.Operator)} · ");
    }

    [Fact]
    public async Task A_question_only_one_critic_asked_shows_no_one_else()
    {
        var workspace = await OpenAsync(session =>
        {
            FinishedRound(session);
            session.Challenge.Questions.Add(Question("CH4", Critics.Operator, ChallengeStatus.Open));
        });

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll(".also-asked").ShouldBeEmpty();
        cut.Markup.ShouldNotContain("also asked by", Case.Insensitive);
    }

    [Fact]
    public async Task A_stopped_round_tells_skipped_questions_from_the_ones_never_asked()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Challenge.Rounds = 1;
            session.Challenge.Questions.AddRange(
            [
                Question("CH1", Critics.Finance, ChallengeStatus.Answered, ChallengeOutcome.IdeaChanged),
                Question("CH2", Critics.Operator, ChallengeStatus.Skipped),
                Question("CH3", Critics.Finance, ChallengeStatus.NotAsked),
                Question("CH4", Critics.Operator, ChallengeStatus.NotAsked),
            ]);
        });

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        Words(cut.Find(".round-summary")).ShouldBe(
            "You answered 1 of 4 questions; 1 was skipped and 2 were not asked. You filed 1 change to the idea. The exported brief lists them in its Challenge Log.");
        var history = cut.FindAll("details.closed-findings .finding-closed").Select(Words).ToList();
        history.Count.ShouldBe(4, "a question that was never asked can still be read afterwards");
        history[1].ShouldStartWith($"{Critics.Name(Critics.Operator)} · not answered");
        history[2].ShouldStartWith($"{Critics.Name(Critics.Finance)} · not asked");
    }

    [Fact]
    public async Task A_round_stopped_before_any_answer_says_what_was_not_asked()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Challenge.Rounds = 1;
            session.Challenge.Questions.AddRange(
            [
                Question("CH1", Critics.Inventor, ChallengeStatus.Skipped),
                Question("CH2", Critics.Inventor, ChallengeStatus.NotAsked),
                Question("CH3", Critics.Inventor, ChallengeStatus.NotAsked),
            ]);
        });

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        Words(cut.Find(".round-summary")).ShouldBe("None of the 3 questions was answered. You stopped the round: 1 was skipped and 2 were not asked.");
    }

    [Fact]
    public async Task I_dont_know_is_filed_as_an_open_question_without_asking_what_it_means()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Challenge.Rounds = 1;
            session.Challenge.Questions.AddRange([Question("CH1", Critics.Finance, ChallengeStatus.Open), Question("CH2", Critics.Operator, ChallengeStatus.Open)]);
        });
        A.CallTo(() => H.Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .Returns(Task.FromResult(new ModelReply("""{"say":"Noted as an open question.","suggestions":[],"outcome":"open-question"}""")));
        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        await ClickAsync(cut.FindAll(".challenge-current button").Single(b => b.TextContent.Trim() == "I don't know"));

        var first = workspace.Session.ShouldNotBeNull().Challenge.Questions[0];
        cut.WaitForAssertion(() => first.Outcome.ShouldBe(ChallengeOutcome.OpenQuestion), Patience);
        cut.FindAll(".outcome-choices").ShouldBeEmpty("the requester already said what the answer means");
        cut.Find(".challenge-current .finding-question").TextContent.ShouldBe("CH2 question?");
    }

    [Fact]
    public async Task The_way_on_to_Export_stands_above_the_earlier_questions()
    {
        var workspace = await OpenAsync(FinishedRound);

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        var history = cut.Find("details.closed-findings");
        history.HasAttribute("open").ShouldBeFalse();
        cut.FindAll(".next-step, details.closed-findings").Select(e => e.ClassName).ShouldBe(["alert alert-info next-step", "closed-findings"]);
        history.TextContent.ShouldContain("not answered", customMessage: "a question the requester saw and skipped");
    }
}
