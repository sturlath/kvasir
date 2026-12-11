using Bunit;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Settings;
using Kvasir.Web.Components.Layout;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Hosting;
using Kvasir.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// What tells the requester where they stand: the readiness meter in plain words, the count of
/// new suggestions under a turn, and the AI shown in the top bar.
/// </summary>
public sealed class ReadingAidsTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    [Fact]
    public void The_meter_names_the_planning_parts_that_are_missing_and_what_the_next_level_needs()
    {
        var readiness = new Readiness(1, ["an acceptance criterion", "a goal"], 2, ["non-goals", "risks and unknowns"]);

        var cut = Context.Render<ReadinessMeter>(p => p.Add(x => x.Readiness, readiness));

        var parts = cut.Find(".kickoff");
        parts.TextContent.ShouldBe("Planning parts 2/4");
        parts.GetAttribute("title").ShouldBe("Planning parts: goals, non-goals, risks, deliverables. Still missing: non-goals, risks and unknowns.");
        cut.Find(".dor-next").TextContent.ShouldBe("For DOR 2: an acceptance criterion (+1 more)");
        cut.Find(".readiness").TextContent.ShouldNotContain("Kickoff");
    }

    [Fact]
    public async Task Under_a_turn_the_app_counts_the_new_suggestions_and_says_nothing_when_there_are_none()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "What happens today?", At = DateTimeOffset.UnixEpoch, NewLines = 0 });
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "Thanks. When did it last happen?", At = DateTimeOffset.UnixEpoch, NewLines = 2 });
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "Noted.", At = DateTimeOffset.UnixEpoch, NewLines = 1 });
        });

        var cut = Context.Render<InterviewView>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll(".turn-waiting").Select(e => e.TextContent).ShouldBe(
        [
            "2 new suggestions are waiting on the right, to accept, edit or reject.",
            "1 new suggestion is waiting on the right, to accept, edit or reject.",
        ]);
    }

    [Fact]
    public async Task The_question_Kvasir_asks_stands_apart_from_what_it_says_before_it()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "Thanks, that explains why now.\n\nWho is hit hardest?", Question = "Who is hit hardest?", At = DateTimeOffset.UnixEpoch });
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Requester, Text = "The depots? Mostly.", At = DateTimeOffset.UnixEpoch });
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "Noted.", At = DateTimeOffset.UnixEpoch });
            // Saved before turns kept their question: the last paragraph, when it asks something.
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "I suggested a line.\n\nWhat happens today? Give an example.", At = DateTimeOffset.UnixEpoch });
            session.Conversation.Add(new ConversationTurn { Role = TurnRole.Kvasir, Text = "Is that so? I wrote it down.", At = DateTimeOffset.UnixEpoch });
        });

        var cut = Context.Render<InterviewView>(p => p.Add(x => x.Workspace, workspace));

        cut.FindAll(".turn-question").Select(e => e.TextContent).ShouldBe(["Who is hit hardest?", "What happens today? Give an example."]);
        cut.FindAll(".turn-lead").Select(e => e.TextContent).ShouldBe(["Thanks, that explains why now.", "The depots? Mostly.", "Noted.", "I suggested a line.", "Is that so? I wrote it down."]);
        cut.FindAll(".turn-text")[0].TextContent.ShouldBe("Thanks, that explains why now.Who is hit hardest?", "nothing but the two parts, so the spacing comes from the style");
    }

    [Fact]
    public async Task The_top_bar_shows_an_AI_chosen_on_another_page_at_once()
    {
        H.UseModules(Context.Services);
        Context.Services.AddSingleton(new KvasirRuntime(KvasirMode.Local));
        H.Settings.Current = new KvasirSettings { Welcomed = true };
        var cut = Context.Render<MainLayout>();
        cut.WaitForAssertion(() => cut.Find(".topbar .pill-warn").TextContent.ShouldBe("Choose an AI provider"), Patience);

        H.Settings.Current = new KvasirSettings { Welcomed = true, Provider = ProviderKind.ClaudeCode };
        await cut.InvokeAsync(() => Context.Services.GetRequiredService<SettingsChanged>().Raise());

        cut.WaitForAssertion(() => cut.Find(".topbar .pill-ok").TextContent.ShouldBe("AI: Claude Code"), Patience);
    }
}
