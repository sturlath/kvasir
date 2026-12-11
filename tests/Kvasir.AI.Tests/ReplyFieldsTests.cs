using Kvasir.AI.Protocol;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.TestSupport;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>
/// The reply fields that belong to one task only: which open findings an answer also settles,
/// whether it answered the question, and the topic a challenge answer is logged under.
/// </summary>
public sealed class ReplyFieldsTests
{
    private readonly FeatureSession _session = Sessions.WithOneAnswer();

    private static readonly ReplyRules Gap = ReplyRules.FoldGap with { Settleable = ["G2", "G3"] };

    private ParseResult Parse(string raw, ReplyRules rules) => ReplyParser.Parse(raw, _session, FeatureContext.None, rules);

    [Fact]
    public void A_figure_is_a_line_of_the_in_numbers_section()
    {
        var result = Parse("""{"question":"Q?","suggestions":[{"section":"figures","text":"Calls: about 900 a week","sources":["A1"]}]}""", ReplyRules.Interview);

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.Suggestions.Single().Section.ShouldBe(BriefSection.Figures);
    }

    [Fact]
    public void A_line_already_in_the_brief_comes_through_again_only_to_name_who_might_know()
    {
        _session.Items.Add(new BriefItem
        {
            Id = "B1", Section = BriefSection.OpenQuestions, Text = "Who sets the dwell time?", SourceIds = ["A1"],
            Status = ItemStatus.Confirmed,
        });

        var same = Parse("""{"question":"Q?","suggestions":[{"section":"open-questions","text":"Who sets the dwell time?","sources":["A1"]}]}""", ReplyRules.Interview);
        var named = Parse("""{"question":"Q?","suggestions":[{"section":"open-questions","text":"Who sets the dwell time?","sources":["A1"],"replaces":"B1","whoMightKnow":"Kim in sales"}]}""", ReplyRules.Interview);

        same.Suggestions.ShouldBeEmpty("the same line again changes nothing");
        named.IsValid.ShouldBeTrue(string.Join("; ", named.Errors));
        named.Suggestions.Single().WhoMightKnow.ShouldBe("Kim in sales");
        named.Suggestions.Single().Replaces.ShouldBe("B1");
    }

    [Fact]
    public void A_gap_answer_may_settle_open_findings_it_was_shown()
    {
        var result = Parse("""{"say":"Noted.","settles":["G3"]}""", Gap);

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.Settles.ShouldBe(["G3"]);
        result.AnswersQuestion.ShouldBeTrue("an answer answers its question unless the reply says otherwise");
    }

    [Theory]
    [InlineData("a finding that is not open", """{"say":"Noted.","settles":["G9"]}""")]
    [InlineData("a path", """{"say":"Noted.","settles":["../G2"]}""")]
    [InlineData("nothing", """{"say":"Noted.","settles":[null]}""")]
    public void Settling_anything_but_a_listed_open_finding_invalidates_the_reply(string what, string raw)
    {
        var result = Parse(raw, Gap);

        result.IsValid.ShouldBeFalse(what);
        result.Settles.ShouldBeEmpty();
    }

    [Fact]
    public void A_gap_answer_can_say_it_did_not_answer_the_question()
    {
        var result = Parse("""{"say":"That is about the price.","answered":false}""", Gap);

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.AnswersQuestion.ShouldBeFalse();
    }

    [Theory]
    [InlineData("settles in an interview turn", """{"question":"Q?","settles":["G2"]}""")]
    [InlineData("answered in an interview turn", """{"question":"Q?","answered":false}""")]
    [InlineData("a log topic in an interview turn", """{"question":"Q?","logTopic":"Cost"}""")]
    public void A_field_of_another_task_invalidates_an_interview_reply(string what, string raw) =>
        Parse(raw, ReplyRules.Interview).IsValid.ShouldBeFalse(what);

    [Theory]
    [InlineData("settles", """{"say":"Noted.","outcome":"open-question","settles":["G2"]}""")]
    [InlineData("answered", """{"say":"Noted.","outcome":"open-question","answered":false}""")]
    public void A_gap_field_invalidates_a_challenge_reply(string what, string raw) =>
        Parse(raw, ReplyRules.FoldChallenge).IsValid.ShouldBeFalse(what);

    [Fact]
    public void A_log_topic_invalidates_a_gap_reply() =>
        Parse("""{"say":"Noted.","logTopic":"Cost"}""", Gap).IsValid.ShouldBeFalse();

    [Fact]
    public void A_challenge_reply_proposes_a_topic_on_one_short_line()
    {
        var longTopic = string.Join(' ', Enumerable.Repeat("cost", 60));
        var result = Parse($$"""{"say":"Noted.","outcome":"accepted-consequence","logTopic":"Who pays\nfor   the scales"}""", ReplyRules.FoldChallenge);
        var cut = Parse($$"""{"say":"Noted.","outcome":"accepted-consequence","logTopic":"{{longTopic}}"}""", ReplyRules.FoldChallenge);

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.LogTopic.ShouldBe("Who pays for the scales");
        cut.LogTopic!.Length.ShouldBeLessThanOrEqualTo(ReplyRules.MaxLogTopic);
        cut.LogTopic.ShouldEndWith("…");
        cut.LogTopic.ShouldNotContain("cos…", customMessage: "cut at a word");
    }
}
