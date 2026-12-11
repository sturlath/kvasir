using Bunit;
using Kvasir.Core.Model;
using Kvasir.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>The way from the Export step to the interview and back, and the name of the step.</summary>
public sealed class ExportRoundTripTests : ComponentTestBase
{
    private const string Back = "Back to Export →";

    [Fact]
    public async Task The_interview_offers_no_way_back_to_Export_unless_the_requester_came_from_there()
    {
        var workspace = await OpenAsync();

        var cut = Context.Render<InterviewView>(p => p.Add(x => x.Workspace, workspace));

        ButtonTexts(cut.Find("section")).ShouldNotContain(Back);
    }

    [Fact]
    public async Task After_asking_from_Export_the_interview_says_so_and_leads_back()
    {
        var wentBack = 0;
        var workspace = await OpenAsync(s => s.Stage = Stage.Ready);
        var cut = Context.Render<InterviewView>(p => p
            .Add(x => x.Workspace, workspace)
            .Add(x => x.FromExport, true)
            .Add(x => x.OnBackToExport, EventCallback.Factory.Create(this, () => wentBack++)));

        cut.Markup.ShouldContain("You asked about a part of the brief that was still empty.");
        await ClickAsync(Button(cut, Back));

        wentBack.ShouldBe(1);
        workspace.Session.ShouldNotBeNull().Stage.ShouldBe(Stage.Ready, "going back and forth does not move the feature");
    }

    [Fact]
    public void The_fifth_step_is_called_Export_and_no_step_names_a_tool()
    {
        H.UseModules(Context.Services);

        var cut = Context.Render<StageRail>(p => p.Add(x => x.Current, Stage.Interview).Add(x => x.Viewing, Stage.Interview));

        cut.FindAll(".stage-label").Select(l => l.TextContent).ShouldBe(["Idea", "Interview", "Gaps", "Challenge", "Export"]);
        cut.FindAll(".stage-btn")[^1].GetAttribute("title").ShouldBe("Read or download the finished brief as files, or send it to a tool you connected");
        ShouldNameNoTool(string.Join(" ", cut.FindAll(".stage-btn").Select(b => b.GetAttribute("title") ?? "")), "The step bar");
    }
}
