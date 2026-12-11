using Kvasir.AI.Challenge;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>The format is the one in <c>prompts/critics/_shared.md</c>.</summary>
public sealed class CriticOutputParserTests
{
    private static string Question(int number, string claims = "—") =>
        $"""
        QUESTION {number}
        Ask: Ask {number}?
        Why it matters: Reason {number}.
        Claims: {claims}
        """;

    [Theory]
    [InlineData("For the team: Whose budget pays the redelivery cost?\n", "Whose budget pays the redelivery cost?")]
    [InlineData("", null)]
    [InlineData("For the team: —\n", null)]
    public void A_form_for_the_team_is_read_when_the_critic_gives_one(string line, string? expected)
    {
        var output = CriticOutputParser.Parse($"CRITIC: Finance / ROI\nINTENSITY: tough\n\nQUESTION 1\nAsk: You put €7, so who pays?\nWhy it matters: X.\n{line}Claims: —");

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Questions.Single().ForTeam.ShouldBe(expected);
    }

    [Fact]
    public void A_form_for_the_team_that_is_too_long_is_left_out()
    {
        var output = CriticOutputParser.Parse($"QUESTION 1\nAsk: Who pays?\nFor the team: {new string('x', CriticOutputParser.MaxForTeam + 1)}\nClaims: —");

        output.Questions.Single().ForTeam.ShouldBeNull();
    }

    [Fact]
    public void Two_questions_are_parsed_in_order()
    {
        var output = CriticOutputParser.Parse(
            $"CRITIC: Skeptical developer\nINTENSITY: tough\n\n{Question(1, "OV-012, GL-034")}\n\n{Question(2)}");

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Questions.Select(q => q.Ask).ShouldBe(["Ask 1?", "Ask 2?"]);
        output.Questions.Select(q => q.WhyItMatters).ShouldBe(["Reason 1.", "Reason 2."]);
        output.Questions[0].Claims.ShouldBe(["OV-012", "GL-034"]);
        output.Questions[1].Claims.ShouldBeEmpty("a dash means no claims");
    }

    [Fact]
    public void A_third_question_is_dropped()
    {
        var output = CriticOutputParser.Parse(string.Join("\n\n", Enumerable.Range(1, 4).Select(n => Question(n))));

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        output.Questions.Select(q => q.Ask).ShouldBe(["Ask 1?", "Ask 2?"]);
    }

    [Fact]
    public void A_code_fence_bold_labels_and_a_missing_reason_are_tolerated()
    {
        var output = CriticOutputParser.Parse(
            "```\n**CRITIC:** Finance\n\n**QUESTION 1**\n**Ask:** What is it worth\nat one site?\n```");

        output.IsValid.ShouldBeTrue(string.Join("; ", output.Errors));
        var question = output.Questions.ShouldHaveSingleItem();
        question.Ask.ShouldBe("What is it worth at one site?");
        question.WhyItMatters.ShouldBeNull();
        question.Claims.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("QUESTION 1\nWhy it matters: No ask line.\nClaims: —")]
    [InlineData("QUESTION 1\nAsk:\nWhy it matters: An empty ask.")]
    [InlineData("QUESTION 1\nAsk: A good one?\n\nQUESTION 2\nWhy it matters: The second has no ask.")]
    public void A_question_without_an_ask_is_an_error(string raw)
    {
        var output = CriticOutputParser.Parse(raw);

        output.IsValid.ShouldBeFalse();
        output.Errors.ShouldContain(e => e.Contains("Ask", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("CRITIC: Finance\nINTENSITY: rude")]
    [InlineData("I have no questions. The brief is fine.")]
    [InlineData("Ask: A question outside any QUESTION block?")]
    public void A_reply_without_questions_is_an_error(string raw)
    {
        var output = CriticOutputParser.Parse(raw);

        output.IsValid.ShouldBeFalse("a reply that can't be read is a failed critic, not a critic with nothing to ask");
        output.Questions.ShouldBeEmpty();
    }
}
