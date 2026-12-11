using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Egm;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class EgmConceptBriefTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    private static MarkdownDocument Build(FeatureSession session) => EgmConceptBrief.Build(ConfirmedBrief.From(session));

    private static List<string> Headings(MarkdownDocument document, int level) =>
        [.. document.Blocks.OfType<MarkdownHeading>().Where(h => h.Level == level).Select(h => h.Text)];

    [Fact]
    public void The_top_level_headings_are_the_concept_brief_template_headings_in_order()
    {
        var document = Build(new RenderedFilesTests().FullSession());

        Headings(document, 1).ShouldBe(["Piece data in registration"]);
        Headings(document, 2).ShouldBe(
        [
            "Overview",
            "Analysis",
            "Goals vs. Non-Goals",
            "Alternatives Weighed",
            "Key Decisions & Staging for Next Steps",
        ]);
    }

    [Fact]
    public void The_concept_brief_file_is_unchanged() =>
        RenderedFilesTests.Golden("egm-concepts-brief.md", Build(new RenderedFilesTests().FullSession()).ToMarkdown());

    [Fact]
    public void Only_confirmed_lines_are_in_it_and_the_technical_notes_keep_their_label()
    {
        var file = Build(new RenderedFilesTests().FullSession()).ToMarkdown();

        file.ShouldContain("Fewer parcels go back to the carrier.");
        file.ShouldContain("Print the pickup date on the paper notice: not chosen, because recipients lose the notice.");
        file.ShouldNotContain("An alternative nobody named.");
        file.ShouldNotContain("A suggestion nobody accepted.");
        file.ShouldNotContain("A rejected goal.");
        file.ShouldNotContain("[A1]");
        file.ShouldContain(PlanningPage.TechnicalNotesWarning);
        file.ShouldContain("Touches the message provider. [IN-003]");
    }

    [Fact]
    public void Without_a_confirmed_alternative_or_author_those_parts_are_left_out_so_the_draft_asks()
    {
        var session = TestData.NewSession();
        _editor.Suggested(session, BriefSection.Alternatives, "An alternative nobody named.");
        _editor.Suggested(session, BriefSection.Header, "Someone", HeaderField.RequestedBy);

        var document = Build(session);
        var file = document.ToMarkdown().ReplaceLineEndings("\n");

        Headings(document, 2).ShouldNotContain(EgmConceptBrief.AlternativesWeighed);
        file.ShouldNotContain("Author");
        file.ShouldNotContain("Someone");
        file.ShouldContain("## Overview\n\n_Not yet discussed._");
        file.ShouldContain("- **DOR level:** 0, missing: ");
    }

    [Fact]
    public void The_author_is_who_asked_for_it_and_else_the_product_manager()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.ProductManager, "Product manager A");
        Build(session).ToMarkdown().ShouldContain("- **Author:** Product manager A");

        _editor.ConfirmedHeader(session, HeaderField.RequestedBy, "Quality manager");
        Build(session).ToMarkdown().ShouldContain("- **Author:** Quality manager");
    }

    [Fact]
    public void A_challenge_that_changed_the_idea_is_a_key_decision_on_one_line()
    {
        var session = _editor.Dor2Session();
        session.AddChallenge(Critics.Inventor, "Must it be per batch?", "No.\nPer day is enough.", ChallengeOutcome.IdeaChanged);

        var document = Build(session);

        Headings(document, 3).ShouldContain("Changed during the challenge");
        document.ToMarkdown().ShouldContain("asked about: Must it be per batch? Answer: No. Per day is enough. Outcome: ");
    }

    [Fact]
    public void Fields_are_written_as_a_list_of_bold_names()
    {
        var document = new MarkdownDocument().Fields(new MarkdownField("Author", "A"), new MarkdownField("DOR level", "2"));

        document.ToMarkdown().ReplaceLineEndings("\n").ShouldBe("- **Author:** A\n- **DOR level:** 2\n");
    }
}
