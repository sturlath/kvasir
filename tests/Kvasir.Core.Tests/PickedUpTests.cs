using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Egm;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>A feature picked up from one that already existed, and checked by its author or by a reviewer.</summary>
public sealed class PickedUpTests
{
    private static IEnumerable<string> Outputs(FeatureSession session)
    {
        var brief = ConfirmedBrief.From(session);
        yield return BriefMarkdownRenderer.Render(brief);
        yield return PlanningPage.Build(brief).ToMarkdown();
        yield return ConfluencePageRenderer.Render(brief, "a1");
        yield return AhaTextRenderer.Render(brief).DescriptionText;
        yield return AhaTextRenderer.BuildDocument(brief).ToMarkdown();
        yield return EgmConceptBrief.Build(brief).ToMarkdown();
    }

    [Fact]
    public void Every_output_says_when_a_reviewer_confirmed_the_lines()
    {
        var session = new RenderedFilesTests().FullSession();
        session.PickedUpBy = PickedUpRole.Reviewer;

        foreach (var output in Outputs(session))
        {
            output.ShouldContain(ConfirmedBrief.ReviewerNote);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PickedUpRole.Author)]
    public void Nothing_is_added_when_the_person_who_asked_for_it_confirmed_the_lines(PickedUpRole? role)
    {
        var session = new RenderedFilesTests().FullSession();
        session.PickedUpBy = role;

        foreach (var output in Outputs(session))
        {
            output.ShouldNotContain(ConfirmedBrief.ReviewerNote);
            output.ShouldNotContain("Confirmed by a", Case.Sensitive);
        }
    }

    [Fact]
    public void The_planning_page_and_the_page_a_tool_creates_keep_the_same_details_for_a_reviewer()
    {
        var session = new RenderedFilesTests().FullSession();
        session.PickedUpBy = PickedUpRole.Reviewer;
        var brief = ConfirmedBrief.From(session);

        var names = PlanningPage.Details(brief).Select(d => d.Name).ToList();

        names.ShouldContain("Checked by");
        System.Text.RegularExpressions.Regex.Matches(ConfluencePageRenderer.Render(brief, "a1"), "<tr><th>(.*?)</th><td>")
            .Select(m => m.Groups[1].Value).ShouldBe(names);
    }

    [Fact]
    public void Who_checks_it_is_stored_and_an_older_feature_without_it_still_loads()
    {
        var session = TestData.NewSession();
        session.PickedUpBy = PickedUpRole.Reviewer;

        var json = SessionJson.Serialize(session);
        json.Replace(" ", "", StringComparison.Ordinal).ShouldContain("\"pickedUpBy\":\"reviewer\"");
        SessionJson.Deserialize(json).PickedUpBy.ShouldBe(PickedUpRole.Reviewer);

        var older = SessionJson.Serialize(TestData.NewSession());
        older.ShouldNotContain("pickedUpBy");
        SessionJson.Deserialize(older).PickedUpBy.ShouldBeNull();
    }
}
