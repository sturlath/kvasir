using Kvasir.AI.Gaps;
using Kvasir.AI.Readers;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>The formats are the ones in <c>prompts/lenses/_shared.md</c> and the lens files.</summary>
public sealed class LensOutputParserTests
{
    private const string TwoFindings =
        """
        LENS: Scope
        VERDICT: findings

        FINDING 1
        Severity: blocker
        Section: Scope: Goals
        Quote: "every site"
        Problem: The goal covers every site. Nothing says which sites come first.
        Question for the requester: Which sites are in the first version?

        FINDING 2
        Severity: minor
        Section: Scope: Non-Goals
        Quote: (missing)
        Problem: There are no non-goals.
        Question for the requester: What is this feature not going to do?
        """;

    private static string Finding(int number, string severity = "important") =>
        $"""
        FINDING {number}
        Severity: {severity}
        Section: Summary
        Quote: "quote {number}"
        Problem: Problem {number}.
        Question for the requester: Question {number}?
        """;

    [Fact]
    public void A_well_formed_reply_gives_its_findings_in_order()
    {
        var output = LensOutputParser.Parse(TwoFindings, Lenses.Scope);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.Count.ShouldBe(2);
        output.Findings[0].Severity.ShouldBe(FindingSeverity.Blocker);
        output.Findings[0].Section.ShouldBe("Scope: Goals");
        output.Findings[0].Quote.ShouldBe("every site");
        output.Findings[0].Problem.ShouldBe("The goal covers every site. Nothing says which sites come first.");
        output.Findings[0].Question.ShouldBe("Which sites are in the first version?");
        output.Findings[0].Claims.ShouldBeEmpty();
        output.Findings[1].Severity.ShouldBe(FindingSeverity.Minor);
        output.Findings[1].Section.ShouldBe("Scope: Non-Goals");
        output.Findings[1].Quote.ShouldBe("(missing)");
        output.Findings[1].Problem.ShouldBe("There are no non-goals.");
        output.Findings[1].Question.ShouldBe("What is this feature not going to do?");
        output.TeachBack.ShouldBeNull();
        output.Criteria.ShouldBeEmpty();
        output.TechNotes.ShouldBeEmpty();
    }

    [Fact]
    public void Windows_line_endings_parse_the_same()
    {
        var output = LensOutputParser.Parse(TwoFindings.ReplaceLineEndings("\r\n"), Lenses.Scope);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.Select(f => f.Question).ShouldBe(["Which sites are in the first version?", "What is this feature not going to do?"]);
    }

    [Theory]
    [InlineData("LENS: Scope\nVERDICT: no findings")]
    [InlineData("LENS: Scope\nVERDICT: No findings.")]
    [InlineData("VERDICT: no findings\n")]
    public void No_findings_is_a_valid_reply_without_findings(string raw)
    {
        var output = LensOutputParser.Parse(raw, Lenses.Scope);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.ShouldBeEmpty();
    }

    [Fact]
    public void A_code_fence_and_bold_labels_are_tolerated()
    {
        var output = LensOutputParser.Parse(
            """
            Here is my review:

            ```
            **LENS:** Scope
            **VERDICT:** findings

            ### FINDING 1
            **Severity:** Important
            **Section:** Scope: Goals
            **Quote:** "all sites"
            **Problem:** "All" widens the scope.
            **Question for the requester:** Which sites do you mean?

            **FINDING 2:**
            - not a label line
            Severity: minor
            Problem: Short.
            Question: Why?
            ```
            """, Lenses.Scope);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.Count.ShouldBe(2);
        output.Findings[0].Severity.ShouldBe(FindingSeverity.Important);
        output.Findings[0].Section.ShouldBe("Scope: Goals");
        output.Findings[0].Quote.ShouldBe("all sites");
        output.Findings[0].Problem.ShouldBe("\"All\" widens the scope.");
        output.Findings[0].Question.ShouldBe("Which sites do you mean?");
        output.Findings[1].Severity.ShouldBe(FindingSeverity.Minor);
        output.Findings[1].Section.ShouldBeNull();
        output.Findings[1].Quote.ShouldBeNull();
        output.Findings[1].Question.ShouldBe("Why?");
    }

    [Fact]
    public void A_problem_that_runs_over_several_lines_is_joined()
    {
        var output = LensOutputParser.Parse(
            """
            LENS: Measurement
            VERDICT: findings

            FINDING 1
            Severity: important
            Section: Hypothesis
            Quote: "customers are happier"
            Problem: Nobody can count happier customers.
              The hypothesis names no report or number,

            so there is nothing to compare later.
            Question for the requester: Where would you see that it worked?
            """, Lenses.Measurement);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.Single().Problem.ShouldBe(
            "Nobody can count happier customers. The hypothesis names no report or number, so there is nothing to compare later.");
        output.Findings.Single().Question.ShouldBe("Where would you see that it worked?");
    }

    [Fact]
    public void A_plain_words_finding_is_parsed_like_any_other()
    {
        var output = LensOutputParser.Parse(
            """
            LENS: Plain words
            VERDICT: findings

            FINDING 1
            Severity: important
            Section: Solution Direction (requester)
            Quote: "The reminder should go out quickly and be user-friendly."
            Problem: "Quickly" and "user-friendly" don't say what to build or how to check it.
            Question for the requester: How soon after the second day should the text go out, and what must it say?
            """, Lenses.PlainWords);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.Single().Quote.ShouldBe("The reminder should go out quickly and be user-friendly.");
        output.Findings.Single().Question.ShouldStartWith("How soon after the second day");
    }

    [Theory]
    [InlineData("\"per batch\"", "per batch")]
    [InlineData("“per batch”", "per batch")]
    [InlineData("'per batch'", "per batch")]
    [InlineData("per batch", "per batch")]
    [InlineData("\"per \"batch\" data\"", "per \"batch\" data")]
    public void Quotes_around_the_quote_are_stripped(string written, string expected)
    {
        var output = LensOutputParser.Parse(
            $"LENS: Scope\nVERDICT: findings\n\nFINDING 1\nSeverity: minor\nQuote: {written}\nProblem: P.\nQuestion for the requester: Q?",
            Lenses.Scope);

        output.Findings.Single().Quote.ShouldBe(expected);
    }

    [Fact]
    public void The_tester_gives_a_verdict_per_criterion()
    {
        var output = LensOutputParser.Parse(
            """
            LENS: Tester
            VERDICT: findings

            CRITERION: "It is done when weights show per batch."
            RESULT: passed

            CRITERION: "It works well."
            RESULT: flagged
            REASON: Nobody can observe "well".

            CRITERION: It is done when the report opens in two seconds.
            RESULT: Passed
            REASON: Observable and specific.

            FINDING 1
            Severity: important
            Section: Acceptance Criteria / Deliverables
            Quote: (missing)
            Problem: No criterion says what happens without a connection.
            Question for the requester: What should happen when the scale is offline?
            """, Lenses.Tester);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Criteria.ShouldBe(
        [
            new ParsedCriterion("It is done when weights show per batch.", true, null),
            new ParsedCriterion("It works well.", false, "Nobody can observe \"well\"."),
            new ParsedCriterion("It is done when the report opens in two seconds.", true, null),
        ]);
        output.Findings.Single().Question.ShouldBe("What should happen when the scale is offline?");
    }

    [Fact]
    public void A_flagged_criterion_without_a_reason_is_an_error()
    {
        var output = LensOutputParser.Parse(
            """
            LENS: Tester
            VERDICT: no findings

            CRITERION: "It works well."
            RESULT: flagged
            """, Lenses.Tester);

        output.IsValid.ShouldBeFalse();
        output.Errors.ShouldContain(e => e.Contains("It works well.", StringComparison.Ordinal) && e.Contains("REASON", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("RESULT: maybe")]
    [InlineData("RESULT: ")]
    [InlineData("REASON: No result line at all.")]
    public void A_criterion_without_a_passed_or_flagged_result_is_an_error(string resultLine)
    {
        var output = LensOutputParser.Parse(
            $"LENS: Tester\nVERDICT: no findings\n\nCRITERION: \"It works well.\"\n{resultLine}\n", Lenses.Tester);

        output.IsValid.ShouldBeFalse();
        output.Criteria.ShouldBeEmpty("an unreadable verdict never counts as passed");
        output.Errors.ShouldContain(e => e.Contains("RESULT", StringComparison.Ordinal));
    }

    [Fact]
    public void The_newcomer_gives_a_teach_back()
    {
        var output = LensOutputParser.Parse(
            """
            LENS: Newcomer developer
            TEACH-BACK: I would add a weights column to the registration screen for quality managers.
            I would be done when the weights show per batch.
            VERDICT: no findings
            """, Lenses.Newcomer);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.TeachBack.ShouldBe(
            "I would add a weights column to the registration screen for quality managers. I would be done when the weights show per batch.");
    }

    [Theory]
    [InlineData("LENS: Newcomer developer\nVERDICT: no findings")]
    [InlineData("LENS: Newcomer developer\nTEACH-BACK:\nVERDICT: no findings")]
    public void A_newcomer_reply_without_a_teach_back_is_an_error(string raw)
    {
        var output = LensOutputParser.Parse(raw, Lenses.Newcomer);

        output.IsValid.ShouldBeFalse();
        output.Errors.ShouldContain(e => e.Contains("TEACH-BACK", StringComparison.Ordinal));
    }

    [Fact]
    public void Other_lenses_need_no_teach_back() =>
        LensOutputParser.Parse("LENS: Scope\nVERDICT: no findings", Lenses.Scope).IsValid.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("The brief looks fine to me.")]
    [InlineData("LENS: Scope\n\nFINDING 1\nSeverity: minor\nProblem: P.\nQuestion for the requester: Q?")]
    public void A_reply_without_a_verdict_is_an_error(string raw)
    {
        var output = LensOutputParser.Parse(raw, Lenses.Scope);

        output.IsValid.ShouldBeFalse("a reply that can't be read is never 'no findings'");
        output.Errors.ShouldContain(e => e.Contains("VERDICT", StringComparison.Ordinal));
    }

    [Fact]
    public void A_verdict_of_findings_without_any_finding_is_an_error()
    {
        var output = LensOutputParser.Parse("LENS: Scope\nVERDICT: findings\n\nThe goals contradict the non-goals.", Lenses.Scope);

        output.IsValid.ShouldBeFalse();
        output.Findings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("critical")]
    [InlineData("high")]
    [InlineData("")]
    [InlineData("blocker | important | minor")]
    public void A_severity_outside_the_three_levels_is_an_error(string severity)
    {
        var output = LensOutputParser.Parse($"LENS: Scope\nVERDICT: findings\n\n{Finding(1, severity)}", Lenses.Scope);

        output.IsValid.ShouldBeFalse();
        output.Findings.ShouldBeEmpty();
        output.Errors.ShouldContain(e => e.Contains("Severity", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public void A_number_is_not_a_severity(string severity)
    {
        var output = LensOutputParser.Parse($"LENS: Scope\nVERDICT: findings\n\n{Finding(1, severity)}", Lenses.Scope);

        output.IsValid.ShouldBeFalse();
        output.Findings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("blocker", FindingSeverity.Blocker)]
    [InlineData("Important", FindingSeverity.Important)]
    [InlineData("MINOR", FindingSeverity.Minor)]
    [InlineData("minor.", FindingSeverity.Minor)]
    public void The_three_severities_are_read_whatever_their_case(string written, FindingSeverity expected) =>
        LensOutputParser.Parse($"LENS: Scope\nVERDICT: findings\n\n{Finding(1, written)}", Lenses.Scope)
            .Findings.Single().Severity.ShouldBe(expected);

    [Theory]
    [InlineData("Severity: minor\nQuestion for the requester: Q?")]
    [InlineData("Severity: minor\nProblem: P.")]
    [InlineData("Severity: minor\nProblem:\nQuestion for the requester: Q?")]
    public void A_finding_without_a_problem_or_a_question_is_an_error(string body)
    {
        var output = LensOutputParser.Parse($"LENS: Scope\nVERDICT: findings\n\nFINDING 1\n{body}", Lenses.Scope);

        output.IsValid.ShouldBeFalse();
        output.Findings.ShouldBeEmpty();
    }

    [Fact]
    public void One_bad_finding_makes_the_whole_reply_unusable()
    {
        var output = LensOutputParser.Parse(
            $"LENS: Scope\nVERDICT: findings\n\n{Finding(1)}\n\nFINDING 2\nSeverity: minor\nProblem: No question follows.", Lenses.Scope);

        output.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void More_than_three_findings_are_capped_at_the_first_three()
    {
        var raw = "LENS: Scope\nVERDICT: findings\n\n" + string.Join("\n\n", Enumerable.Range(1, 7).Select(n => Finding(n)));

        var output = LensOutputParser.Parse(raw, Lenses.Scope);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.Count.ShouldBe(LensOutputParser.MaxFindings);
        output.Findings.Select(f => f.Question).ShouldBe(["Question 1?", "Question 2?", "Question 3?"]);
    }

    [Fact]
    public void Claim_ids_are_taken_from_the_claims_line()
    {
        var output = LensOutputParser.Parse(
            """
            LENS: Platform expert
            VERDICT: findings

            FINDING 1
            Severity: important
            Section: Problem & Context
            Quote: "piece weights"
            Problem: The platform already stores piece weights per batch.
            Question for the requester: How is this different from what exists?
            Claims: OV-012, GL-034 and IN-021 (see also OV-012)

            FINDING 2
            Severity: minor
            Section: Summary
            Quote: (missing)
            Problem: No claim backs this.
            Question for the requester: Why?
            Claims: —
            """, Lenses.PlatformExpert);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings[0].Claims.ShouldBe(["OV-012", "GL-034", "IN-021"]);
        output.Findings[1].Claims.ShouldBeEmpty();
    }

    [Fact]
    public void A_tech_note_gives_its_text_without_the_bracket_and_its_claims()
    {
        var output = LensOutputParser.Parse(
            """
            LENS: Platform expert
            VERDICT: no findings

            TECH NOTE: The raw data processor already writes piece data. [OV-012, GL-003]
            TECH NOTE: A note that cites nothing.
            TECH NOTE: Uses an [index] in the text and cites one claim. [IN-007]
            """, Lenses.PlatformExpert);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.TechNotes.Count.ShouldBe(3);
        output.TechNotes[0].Text.ShouldBe("The raw data processor already writes piece data.");
        output.TechNotes[0].Claims.ShouldBe(["OV-012", "GL-003"]);
        output.TechNotes[1].Text.ShouldBe("A note that cites nothing.");
        output.TechNotes[1].Claims.ShouldBeEmpty();
        output.TechNotes[2].Text.ShouldBe("Uses an [index] in the text and cites one claim.");
        output.TechNotes[2].Claims.ShouldBe(["IN-007"]);
    }

    [Fact]
    public void Tech_notes_after_findings_do_not_swallow_the_last_finding()
    {
        var output = LensOutputParser.Parse(
            $"LENS: Platform expert\nVERDICT: findings\n\n{Finding(1)}\nClaims: OV-001\n\nTECH NOTE: A note. [OV-002]", Lenses.PlatformExpert);

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Findings.Single().Claims.ShouldBe(["OV-001"]);
        output.Findings.Single().Question.ShouldBe("Question 1?");
        output.TechNotes.Single().Claims.ShouldBe(["OV-002"]);
    }

    [Fact]
    public void More_than_five_tech_notes_are_capped()
    {
        var raw = "LENS: Platform expert\nVERDICT: no findings\n\n" + string.Join("\n", Enumerable.Range(1, 8).Select(n => $"TECH NOTE: Note {n}. [OV-00{n}]"));

        LensOutputParser.Parse(raw, Lenses.PlatformExpert).TechNotes.Count.ShouldBe(LensOutputParser.MaxTechNotes);
    }

    [Fact]
    public void Labelled_text_splits_fields_and_keeps_continuation_lines()
    {
        var fields = LabelledText.Parse(
            "Intro without a label\nAsk: first line\nsecond line\n\nWhy it matters: because\nQUESTION 2\nask: lower case label",
            ["Ask", "Why it matters"]);

        fields.ShouldBe(
        [
            new LabelledText.Field("Ask", "first line second line"),
            new LabelledText.Field("Why it matters", "because"),
            new LabelledText.Field("QUESTION", ""),
            new LabelledText.Field("Ask", "lower case label"),
        ]);
    }

    [Fact]
    public void Labelled_text_prefers_the_longest_label()
    {
        var fields = LabelledText.Parse("Question for the requester: Which sites?\nQuestion: Why?", ["Question", "Question for the requester"]);

        fields.Select(f => f.Label).ShouldBe(["Question for the requester", "Question"]);
        fields[0].Value.ShouldBe("Which sites?");
    }

    [Fact]
    public void Claim_ids_are_found_anywhere_in_a_value_once_each()
    {
        ClaimText.IdsIn("OV-012, GL-034; see PLAT-021 and OV-012. Not ids: ov-001, OV-12, X-123, ABCDEF-123, OV-0123").ShouldBe(["OV-012", "GL-034", "PLAT-021"]);
        ClaimText.IdsIn("—").ShouldBeEmpty();
        ClaimText.IdsIn(null).ShouldBeEmpty();
    }
}
