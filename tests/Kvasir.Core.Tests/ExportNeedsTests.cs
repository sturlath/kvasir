using System.Text.RegularExpressions;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class ExportNeedsTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    private static IReadOnlyList<ExportNeed> Aha(FeatureSession session) => AhaExportNeeds.For(ConfirmedBrief.From(session));

    private static IReadOnlyList<ExportNeed> Page(FeatureSession session) => ConfluenceExportNeeds.For(ConfirmedBrief.From(session));

    [Fact]
    public void A_new_feature_has_every_Aha_field_empty()
    {
        var needs = Aha(TestData.NewSession());

        needs.Select(n => n.Target).ShouldBe(["Description (summary)", "Description (problem)", "Hypothesis / benefit", "Requirements"]);
        needs.ShouldAllBe(n => !n.Met && n.Field == null);
    }

    [Fact]
    public void A_suggested_line_fills_nothing_until_the_requester_accepts_it()
    {
        var session = TestData.NewSession();
        var suggestion = _editor.Suggested(session, BriefSection.Hypothesis, "We believe weights per batch will cut re-keying.");

        Aha(session).Single(n => n.Section == BriefSection.Hypothesis).Met.ShouldBeFalse();
        Page(session).Single(n => n.Section == BriefSection.Hypothesis).Met.ShouldBeFalse();

        _editor.Confirm(session, suggestion.Id, suggestion.Revision);

        Aha(session).Single(n => n.Section == BriefSection.Hypothesis).Met.ShouldBeTrue();
        Page(session).Single(n => n.Section == BriefSection.Hypothesis).Met.ShouldBeTrue();
    }

    [Fact]
    public void A_rejected_line_fills_nothing()
    {
        var session = TestData.NewSession();
        _editor.Rejected(session, BriefSection.Summary, "Weights are shown per batch.");

        Aha(session).Single(n => n.Section == BriefSection.Summary).Met.ShouldBeFalse();
    }

    /// <summary>
    /// Keeps the list and the copy blocks in step: a line confirmed in the section a row names must
    /// turn that row to met, and must show up in the Aha block the row is named after.
    /// </summary>
    [Theory]
    [InlineData(BriefSection.Summary, "Description (summary)")]
    [InlineData(BriefSection.ProblemAndContext, "Description (problem)")]
    [InlineData(BriefSection.Hypothesis, "Hypothesis / benefit")]
    [InlineData(BriefSection.AcceptanceCriteria, "Requirements")]
    public void Each_Aha_row_is_filled_from_the_section_the_Aha_text_reads(BriefSection section, string target)
    {
        const string Text = "It is done when the marker line shows.";
        var session = TestData.NewSession();
        _editor.Confirmed(session, section, Text);

        var needs = Aha(session);
        var copy = AhaTextRenderer.Render(ConfirmedBrief.From(session));

        needs.Where(n => n.Met).Select(n => n.Target).ShouldBe([target]);
        var block = target switch
        {
            "Hypothesis / benefit" => copy.Hypothesis,
            "Requirements" => string.Join("\n", copy.Requirements.Select(r => r.Description)),
            _ => copy.DescriptionText,
        };
        block.ShouldContain(Text);
    }

    [Fact]
    public void With_nothing_confirmed_the_Aha_blocks_are_empty_too()
    {
        // The other direction: with nothing confirmed, the blocks the rows are named after are empty too.
        var copy = AhaTextRenderer.Render(ConfirmedBrief.From(TestData.NewSession()));

        copy.Hypothesis.ShouldBeEmpty();
        copy.Requirements.ShouldBeEmpty();
        copy.DescriptionText.ShouldStartWith("Readiness: DOR 0.", Case.Sensitive, "with nothing confirmed the description is the readiness line alone");
    }

    [Fact]
    public void The_page_list_has_the_details_a_plan_needs_then_every_section_but_the_optional_ones()
    {
        var needs = Page(TestData.NewSession());

        needs.Where(n => n.Section == BriefSection.Header).Select(n => n.Field)
            .ShouldBe([HeaderField.ProductManager, HeaderField.RequestedBy, HeaderField.ExpectedDelivery]);
        needs.Where(n => n.Section != BriefSection.Header).Select(n => n.Section)
            .ShouldBe(Sections.BodySections.Where(s => s is not (BriefSection.OpenQuestions or BriefSection.Figures)));
        needs.Take(3).ShouldAllBe(n => n.Section == BriefSection.Header);
        needs.ShouldNotContain(n => n.Field == HeaderField.Industry || n.Field == HeaderField.Application || n.Field == HeaderField.TargetRelease);
        needs.ShouldAllBe(n => !n.Met);
        needs.ShouldNotContain(n => n.Field == HeaderField.FeatureLink);
        needs.ShouldNotContain(n => n.Section == BriefSection.TechnicalNotes);
    }

    [Fact]
    public void A_detail_is_met_once_the_requester_set_it()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.RequestedBy, "Quality manager");
        _editor.Suggested(session, BriefSection.Header, "In March, for the trade fair", HeaderField.ExpectedDelivery);

        var needs = Page(session);

        needs.Single(n => n.Field == HeaderField.RequestedBy).Met.ShouldBeTrue();
        needs.Single(n => n.Field == HeaderField.ExpectedDelivery).Met.ShouldBeFalse();
        needs.Single(n => n.Field == HeaderField.RequestedBy).Target.ShouldBe("Requested by");
    }

    /// <summary>
    /// Keeps the list and the page in step: every section the list calls empty is one the page
    /// names once as not covered yet, and no other.
    /// </summary>
    [Fact]
    public void The_page_names_every_section_the_list_calls_empty_once_as_not_covered()
    {
        var empty = TestData.NewSession();
        var partly = _editor.Dor2Session();
        var full = _editor.Dor2Session();
        foreach (var section in Sections.BodySections)
        {
            _editor.Confirmed(full, section, $"A confirmed line for {Sections.Key(section)}.");
        }

        foreach (var session in new[] { empty, partly, full })
        {
            var brief = ConfirmedBrief.From(session);
            var emptySections = ConfluenceExportNeeds.For(brief).Count(n => n.Section != BriefSection.Header && !n.Met);

            var page = ConfluencePageRenderer.Render(brief, "a1");

            var notCovered = Regex.Match(page, "Not covered yet: ([^<]*)\\.<");
            (notCovered.Success ? notCovered.Groups[1].Value.Split(", ").Length : 0).ShouldBe(emptySections);
            page.ShouldNotContain("Not yet discussed.");
        }

        ConfluenceExportNeeds.For(ConfirmedBrief.From(empty)).Count(n => n.Section != BriefSection.Header && !n.Met).ShouldBe(9);
        ConfluenceExportNeeds.For(ConfirmedBrief.From(full)).ShouldNotContain(n => n.Section != BriefSection.Header && !n.Met);
    }

    [Fact]
    public void Open_questions_are_never_reported_as_missing()
    {
        Page(TestData.NewSession()).ShouldNotContain(n => n.Section == BriefSection.OpenQuestions);
        Aha(TestData.NewSession()).ShouldNotContain(n => n.Section == BriefSection.OpenQuestions);
    }
}
