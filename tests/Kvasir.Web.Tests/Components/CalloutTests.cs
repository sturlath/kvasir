using Bunit;
using Kvasir.Core.Model;
using Kvasir.Web.Components;
using Kvasir.Web.Components.Shared;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// Notes a user must not miss are shown as callouts, in normal text, and never as small grey print.
/// </summary>
public sealed class CalloutTests : ComponentTestBase
{
    private static string Words(AngleSharp.Dom.IElement element) =>
        string.Join(" ", element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Theory]
    [InlineData(CalloutKind.Info, "callout-info")]
    [InlineData(CalloutKind.Tip, "callout-tip")]
    [InlineData(CalloutKind.Warn, "callout-warn")]
    public void A_callout_is_a_note_with_bold_lead_words_and_its_own_class(CalloutKind kind, string css)
    {
        var cut = Context.Render<Callout>(p => p
            .Add(x => x.Kind, kind)
            .Add(x => x.Lead, "It's practice.")
            .Add(x => x.Class, "practice-note")
            .AddChildContent("“I don't know” is a fine answer."));

        var note = cut.Find("[role=note]");
        note.ClassList.ShouldBe(["callout", css, "practice-note"]);
        note.QuerySelector("strong.callout-lead").ShouldNotBeNull().TextContent.ShouldBe("It's practice.");
        Words(note).ShouldBe("It's practice. “I don't know” is a fine answer.");
        note.ClassList.ShouldNotContain("muted");
        note.ClassList.ShouldNotContain("small");
    }

    [Fact]
    public void A_callout_without_lead_words_has_no_empty_bold_text()
    {
        var cut = Context.Render<Callout>(p => p.AddChildContent("Plain note."));

        cut.FindAll("strong").ShouldBeEmpty();
        cut.Find(".callout").ClassList.ShouldContain("callout-info");
    }

    [Fact]
    public async Task The_challenge_step_says_it_is_practice_in_a_tip_and_not_in_grey_text()
    {
        var workspace = await OpenAsync();

        var cut = Context.Render<ChallengeView>(p => p.Add(x => x.Workspace, workspace));

        Words(cut.Find(".callout-tip.practice-note")).ShouldBe("It's practice. It's fine if some answers are “we accept that” or “I don't know yet”.");
        cut.Find(".stage-intro").ClassList.ShouldNotContain("muted");
        cut.FindAll("section.stage-view > p.muted").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_gaps_step_tells_where_to_start_in_a_tip()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Gaps.Findings.Add(new GapFinding { Id = "G1", Lens = Lenses.Scope, Severity = FindingSeverity.Blocker, Problem = "No smallest version.", Question = "What is the smallest version?" });
        });

        var cut = Context.Render<GapsView>(p => p.Add(x => x.Workspace, workspace));

        Words(cut.Find(".callout-tip.findings-tip")).ShouldStartWith("Start with the blockers. You don't have to answer every one:");
        cut.Find(".rerun-hint").TextContent.ShouldBe("Run them again after you change the brief.");
        cut.Find(".stage-intro").ClassList.ShouldNotContain("muted");
    }

    [Fact]
    public async Task The_gaps_tip_names_no_blockers_when_none_is_open()
    {
        var workspace = await OpenAsync(session =>
        {
            session.Gaps.Runs = 1;
            session.Gaps.Findings.Add(new GapFinding { Id = "G1", Lens = Lenses.Scope, Severity = FindingSeverity.Important, Problem = "No smallest version.", Question = "What is the smallest version?" });
        });

        var cut = Context.Render<GapsView>(p => p.Add(x => x.Workspace, workspace));

        Words(cut.Find(".callout-tip.findings-tip")).ShouldStartWith("No blockers are left. You don't have to answer every one:");
    }

    [Fact]
    public async Task The_interview_says_up_front_that_a_line_counts_only_when_accepted()
    {
        var workspace = await OpenAsync();

        var cut = Context.Render<InterviewView>(p => p.Add(x => x.Workspace, workspace));

        cut.Find(".conversation-intro strong").TextContent.ShouldBe("A line counts only when you accept it.");
        cut.Find(".composer-hint").TextContent.ShouldStartWith("“I don't know” becomes an open question for the team.");
    }

    [Fact]
    public async Task The_brief_panel_explains_itself_in_a_callout()
    {
        var workspace = await OpenAsync();

        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        var note = cut.Find(".callout.brief-explainer");
        note.QuerySelector("strong").ShouldNotBeNull().TextContent.ShouldBe("Only lines you accepted or wrote are exported.");
    }
}
