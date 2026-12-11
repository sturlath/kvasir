using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class AhaTextRendererTests
{
    private const string Script = "<script>alert(1)</script>";
    private const string Image = "\"><img src=x onerror=1>";

    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    private static AhaCopy Render(FeatureSession session, string? publishedUrl = null) =>
        AhaTextRenderer.Render(ConfirmedBrief.From(session), publishedUrl);

    private FeatureSession FullSession()
    {
        var session = _editor.Dor2Session();
        _editor.Confirmed(session, BriefSection.Summary, "Piece weights are shown per batch in registration.");
        _editor.Confirmed(session, BriefSection.Goals, "Quality managers see piece weights per batch.");
        _editor.Confirmed(session, BriefSection.Goals, "Operators stop re-keying weights.");
        _editor.Confirmed(session, BriefSection.NonGoals, "Sites without scales: they have no weights to show.");
        _editor.Confirmed(session, BriefSection.RisksAndUnknowns, "Some scales report late.");
        _editor.Confirmed(session, BriefSection.OpenQuestions, "Which sites have scales?");
        return session;
    }

    [Fact]
    public void The_blocks_follow_the_Aha_template()
    {
        var session = FullSession();

        var copy = Render(session);

        copy.Name.ShouldBe("Piece data in registration");
        copy.DescriptionText.ReplaceLineEndings("\n").ShouldBe(
            """
            Summary
            Piece weights are shown per batch in registration.

            Problem
            Operators re-key piece weights from paper.

            Goals
            - Quality managers see piece weights per batch.
            - Operators stop re-keying weights.

            Not in scope
            - Sites without scales: they have no weights to show.

            Solution direction
            None given.

            Risks and unknowns
            - Some scales report late.

            Open questions
            - Which sites have scales?

            Readiness: DOR 2.
            """.ReplaceLineEndings("\n"));
        copy.Hypothesis.ShouldBe("We believe piece weights per batch will cut re-keying. We will know when the paper forms are gone.");
        var requirement = copy.Requirements.ShouldHaveSingleItem();
        requirement.Name.ShouldBe("Weights show per batch");
        requirement.Description.ShouldBe("It is done when weights show per batch.");
    }

    [Fact]
    public void The_html_description_has_a_heading_per_section_with_lists_and_paragraphs()
    {
        var copy = Render(FullSession());

        copy.DescriptionHtml.ShouldStartWith("<h3>Summary</h3><p>Piece weights are shown per batch in registration.</p><h3>Problem</h3>");
        copy.DescriptionHtml.ShouldContain("<h3>Goals</h3><ul><li>Quality managers see piece weights per batch.</li><li>Operators stop re-keying weights.</li></ul>");
        copy.DescriptionHtml.ShouldContain("<h3>Not in scope</h3><ul><li>");
        copy.DescriptionHtml.ShouldContain("<h3>Solution direction</h3><p>None given.</p>");
        copy.DescriptionHtml.ShouldEndWith("<p>Readiness: DOR 2.</p>");
    }

    [Fact]
    public void There_is_one_requirement_per_confirmed_acceptance_criterion_in_order()
    {
        var session = TestData.NewSession();
        _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It is done when weights show per batch.");
        _editor.Suggested(session, BriefSection.AcceptanceCriteria, "It is done when an unconfirmed thing happens.");
        _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "Done when the report opens in under two seconds.");
        _editor.Rejected(session, BriefSection.AcceptanceCriteria, "It is done when a rejected thing happens.");

        var requirements = Render(session).Requirements;

        requirements.Select(r => r.Description).ShouldBe(
            ["It is done when weights show per batch.", "Done when the report opens in under two seconds."]);
        requirements.Select(r => r.Name).ShouldBe(["Weights show per batch", "The report opens in under two seconds"]);
    }

    [Fact]
    public void Empty_sections_are_left_out()
    {
        var session = TestData.NewSession();
        _editor.Confirmed(session, BriefSection.Summary, "Only a summary so far.");

        var copy = Render(session);

        copy.DescriptionText.ReplaceLineEndings("\n").ShouldStartWith("Summary\nOnly a summary so far.\n\nReadiness: DOR 0.");
        foreach (var heading in new[] { "Problem", "Goals", "Not in scope", "Solution direction", "Risks and unknowns", "Open questions" })
        {
            copy.DescriptionText.ReplaceLineEndings("\n").Split('\n').ShouldNotContain(heading);
            copy.DescriptionHtml.ShouldNotContain($"<h3>{heading}</h3>");
        }

        copy.Hypothesis.ShouldBeEmpty();
        copy.Requirements.ShouldBeEmpty();
    }

    [Fact]
    public void The_readiness_line_states_the_DOR_level_and_what_is_missing()
    {
        var empty = Render(TestData.NewSession());

        empty.DescriptionText.ShouldStartWith("Readiness: DOR 0. Still missing: ");
        empty.DescriptionText.ShouldContain("a hypothesis");
        empty.DescriptionText.ShouldContain("the problem and its context");
        empty.DescriptionHtml.ShouldStartWith("<p>Readiness: DOR 0. Still missing: ");

        var dor1 = _editor.Dor2Session();
        var criterion = dor1.Confirmed(BriefSection.AcceptanceCriteria).Single();
        _editor.Edit(dor1, criterion.Id, "It is done when weights show per batch, the same day.");

        Render(dor1).DescriptionText.ShouldContain("Readiness: DOR 1. Still missing: the Tester to read 1 acceptance criterion.");

        Render(_editor.Dor2Session()).DescriptionText.ShouldEndWith("Readiness: DOR 2.");
    }

    [Fact]
    public void Hostile_text_in_confirmed_lines_is_encoded_in_the_html()
    {
        var session = TestData.NewSession($"Title {Script}");
        _editor.Confirmed(session, BriefSection.Summary, $"Summary {Script} {Image}");
        _editor.Confirmed(session, BriefSection.ProblemAndContext, $"Problem {Script} {Image}");
        _editor.Confirmed(session, BriefSection.Goals, $"Goal {Script} {Image}");
        _editor.Confirmed(session, BriefSection.NonGoals, $"Non-goal {Script} {Image}");
        _editor.Confirmed(session, BriefSection.SolutionDirection, $"Solution {Script} {Image}");
        _editor.Confirmed(session, BriefSection.RisksAndUnknowns, $"Risk {Script} {Image}");
        _editor.Confirmed(session, BriefSection.OpenQuestions, $"Question {Script} {Image}");

        var html = Render(session, "https://example.atlassian.net/wiki/x?a=1&b=\"2\"").DescriptionHtml;

        html.ShouldNotContain("<script");
        html.ShouldNotContain("<img");
        html.ShouldNotContain("onerror=1>");
        html.ShouldContain("Goal &lt;script&gt;alert(1)&lt;/script&gt; &quot;&gt;&lt;img src=x onerror=1&gt;");

        // Nothing but Kvasir's own tags is left once the encoded text is taken out.
        var tags = System.Text.RegularExpressions.Regex.Matches(html, "<[^>]*>").Select(m => m.Value).Distinct().ToList();
        tags.Where(t => !t.StartsWith("<a href=\"https://example.atlassian.net/", StringComparison.Ordinal))
            .ShouldBeSubsetOf(["<h3>", "</h3>", "<p>", "</p>", "<ul>", "</ul>", "<li>", "</li>", "</a>"]);
    }

    [Fact]
    public void Hostile_text_stays_as_written_in_the_plain_text_fields()
    {
        var session = TestData.NewSession();
        _editor.Confirmed(session, BriefSection.Summary, $"Summary {Script}");
        _editor.Confirmed(session, BriefSection.AcceptanceCriteria, $"It is done when {Image} shows.");

        var copy = Render(session);

        copy.DescriptionText.ShouldContain($"Summary {Script}");
        copy.Requirements.Single().Description.ShouldBe($"It is done when {Image} shows.");
    }

    [Fact]
    public void The_published_link_is_written_for_an_https_address()
    {
        var copy = Render(_editor.Dor2Session(), "  https://example.atlassian.net/wiki/spaces/B/pages/123  ");

        copy.DescriptionText.ShouldEndWith("Readiness: DOR 2. Full brief: https://example.atlassian.net/wiki/spaces/B/pages/123");
        copy.DescriptionHtml.ShouldEndWith(
            "<p>Readiness: DOR 2. Full brief: <a href=\"https://example.atlassian.net/wiki/spaces/B/pages/123\">https://example.atlassian.net/wiki/spaces/B/pages/123</a></p>");
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JAVASCRIPT:alert(1)")]
    [InlineData("http://example.atlassian.net/wiki/x")]
    [InlineData("https://user:secret@example.atlassian.net/wiki/x")]
    [InlineData("https://user@example.atlassian.net/wiki/x")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("file:///c:/windows/win.ini")]
    [InlineData("//example.atlassian.net/wiki/x")]
    [InlineData("/wiki/x")]
    [InlineData("\"><script>alert(1)</script>")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_but_a_plain_https_address_is_not_written_as_a_link(string? url)
    {
        var copy = Render(_editor.Dor2Session(), url);

        copy.DescriptionText.ShouldEndWith("Readiness: DOR 2.");
        copy.DescriptionHtml.ShouldEndWith("<p>Readiness: DOR 2.</p>");
        copy.DescriptionHtml.ShouldNotContain("<a ");
        copy.DescriptionHtml.ShouldNotContain("<script");
        copy.DescriptionText.ShouldNotContain("Full brief");
    }

    [Theory]
    [InlineData("It is done when weights show per batch.", "Weights show per batch")]
    [InlineData("it is done when weights show per batch", "Weights show per batch")]
    [InlineData("Done when the report opens.", "The report opens")]
    [InlineData("  The report opens in two seconds.  ", "The report opens in two seconds")]
    [InlineData("ábyrgð er skráð.", "Ábyrgð er skráð")]
    public void A_requirement_name_drops_the_lead_in_and_starts_with_a_capital(string criterion, string expected) =>
        AhaTextRenderer.ShortName(criterion).ShouldBe(expected);

    [Fact]
    public void A_long_requirement_name_is_cut_at_a_word_with_an_ellipsis()
    {
        const string Rest = "a quality manager can open the batch report and see the piece weight of every single piece registered during the shift";

        var name = AhaTextRenderer.ShortName($"It is done when {Rest}.");

        name.ShouldEndWith("…");
        name.Length.ShouldBeLessThanOrEqualTo(71);
        var kept = name[..^1];
        kept.ShouldStartWith("A quality manager can open");
        Rest[1..].ShouldStartWith(kept[1..]);
        Rest[kept.Length].ShouldBe(' ', "the cut is at a word boundary");
        kept.ShouldNotEndWith(" ");
    }

    [Fact]
    public void A_long_name_without_spaces_is_cut_at_the_limit()
    {
        var name = AhaTextRenderer.ShortName(new string('x', 200));

        name.ShouldBe("X" + new string('x', 69) + "…");
    }

    [Fact]
    public void A_short_requirement_name_is_not_cut()
    {
        var seventy = "A" + new string('b', 69);

        AhaTextRenderer.ShortName(seventy).ShouldBe(seventy);
    }

    [Fact]
    public void Unconfirmed_lines_never_appear_in_any_block()
    {
        var session = FullSession();
        foreach (var section in Sections.BodySections)
        {
            _editor.Suggested(session, section, $"Suggested {section}");
            _editor.Rejected(session, section, $"Rejected {section}");
            _editor.Superseded(session, section, $"Outdated {section}", $"Replacement {section}");
        }

        _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Technical note for developers.", ["OV-019"]);
        session.AddChallenge(Critics.Finance, "A critic question?", "A critic answer.", ChallengeOutcome.AcceptedConsequence);

        var copy = Render(session);
        var everything = string.Join("\n", [copy.Name, copy.DescriptionText, copy.DescriptionHtml, copy.Hypothesis,
            .. copy.Requirements.Select(r => r.Name), .. copy.Requirements.Select(r => r.Description)]);

        everything.ShouldNotContain("Suggested");
        everything.ShouldNotContain("Rejected");
        everything.ShouldNotContain("Outdated");
        everything.ShouldNotContain("Something the requester said.");
        everything.ShouldNotContain("Technical note for developers.");
        everything.ShouldNotContain("A critic question?");
        everything.ShouldContain("Replacement Goals");
    }

    [Fact]
    public void Source_tags_are_not_part_of_the_Aha_text()
    {
        var session = FullSession();

        var copy = Render(session);
        var everything = string.Join("\n", [copy.DescriptionText, copy.DescriptionHtml, copy.Hypothesis, .. copy.Requirements.Select(r => r.Description)]);

        foreach (var answer in session.Answers)
        {
            everything.ShouldNotContain($"[{answer.Id}]");
        }
    }

    [Fact]
    public void A_tester_note_reaches_a_requirement_only_when_the_requester_kept_the_line()
    {
        var session = TestData.NewSession();
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, "Not observable.");

        Render(session).Requirements.Single().Description.ShouldBe("It works well.");

        _editor.KeepDespiteFlag(session, criterion.Id);

        Render(session).Requirements.Single().Description.ShouldBe("It works well. (Tester note: Not observable.)");
    }
}
