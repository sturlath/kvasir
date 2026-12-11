using Kvasir.AI.Protocol;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.TestSupport;
using Shouldly;

namespace Kvasir.AI.Tests;

public sealed class ReplyParserTests : IAsyncLifetime
{
    private readonly FeatureSession _session = Sessions.WithOneAnswer();

    /// <summary>What the run had to go on: the sample notes, read on every turn.</summary>
    private FeatureContext _context = FeatureContext.None;

    public async ValueTask InitializeAsync() => _context = await TestContexts.WithSampleNotesAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public void A_valid_reply_gives_its_suggestions()
    {
        var result = ReplyParser.Parse("""
            {"say":"Thanks.","question":"Who notices it first?","topic":"who",
             "suggestions":[{"section":"problem","text":"Operators re-key weights from paper.","sources":["A1"]}]}
            """, _session, _context);

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.Suggestions.Single().Section.ShouldBe(BriefSection.ProblemAndContext);
    }

    [Fact]
    public void A_reply_wrapped_in_a_code_fence_still_parses()
    {
        var result = ReplyParser.Parse("Here you go:\n```json\n{\"question\":\"Why?\"}\n```", _session, _context);

        result.IsValid.ShouldBeTrue();
        result.Reply!.Question.ShouldBe("Why?");
    }

    [Fact]
    public void An_unknown_source_invalidates_the_whole_reply()
    {
        var result = ReplyParser.Parse("""
            {"question":"Q?","suggestions":[
              {"section":"goals","text":"Good goal","sources":["A1"]},
              {"section":"goals","text":"Invented goal","sources":["A99"]}]}
            """, _session, _context);

        result.IsValid.ShouldBeFalse();
        result.Suggestions.ShouldBeEmpty();
        result.Errors.ShouldContain(e => e.Contains("A99", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"question":"Q?","suggestions":[{"section":"wishes","text":"x","sources":["A1"]}]}""")]
    [InlineData("""{"question":"Q?","suggestions":[{"section":"header","field":"favourite-colour","text":"x","sources":["A1"]}]}""")]
    [InlineData("""{"question":"Q?","suggestions":[{"section":"header","field":"aha-link","text":"https://example.aha.io/features/APP-12","sources":["A1"]}]}""")]
    [InlineData("""{"question":"Q?","suggestions":[{"section":"header","field":"feature-link","text":"https://example.com/features/APP-12","sources":["A1"]}]}""")]
    [InlineData("""{"question":"Q?","suggestions":[{"section":"goals","text":"x","sources":[]}]}""")]
    [InlineData("""{"question":"","suggestions":[]}""")]
    [InlineData("""not json at all""")]
    [InlineData("""{"question":"Q?","lookups":null}""")]
    [InlineData("""{"question":"Q?","suggestions":null}""")]
    [InlineData("""{"question":"Q?","suggestions":[null]}""")]
    [InlineData("""{"question":"Q?","suggestions":[{"section":"goals","text":"x","sources":null}]}""")]
    [InlineData("""{"question":"Q?","suggestions":[{"section":"goals","text":"x","sources":[null]}]}""")]
    public void Malformed_or_incomplete_replies_are_rejected(string raw) =>
        ReplyParser.Parse(raw, _session, _context).IsValid.ShouldBeFalse();

    [Fact]
    public void Technical_notes_may_cite_claims_from_the_reference_notes_only()
    {
        var fromAnswer = ReplyParser.Parse("""{"question":"Q?","suggestions":[{"section":"technical-notes","text":"x","sources":["A1"]}]}""", _session, _context);
        var fromClaim = ReplyParser.Parse("""{"question":"Q?","suggestions":[{"section":"technical-notes","text":"Touches the label service.","sources":["OV-012"]}]}""", _session, _context);

        fromAnswer.IsValid.ShouldBeFalse();
        fromClaim.IsValid.ShouldBeTrue(string.Join("; ", fromClaim.Errors));
    }

    [Fact]
    public void A_lookup_round_needs_no_question_and_carries_no_suggestions()
    {
        var result = ReplyParser.Parse("""
            {"lookups":[{"id":"L1","kind":"source","query":"S1/D1"}],
             "suggestions":[{"section":"goals","text":"sneaky","sources":["A1"]}]}
            """, _session, _context);

        result.IsValid.ShouldBeTrue();
        result.Reply!.IsLookupRound.ShouldBeTrue();
        result.Suggestions.ShouldBeEmpty();
    }

    [Fact]
    public void A_line_already_in_the_brief_is_not_suggested_twice()
    {
        _session.Items.Add(new BriefItem { Id = "B1", Section = BriefSection.Goals, Text = "Same goal", SourceIds = ["A1"], Status = ItemStatus.Confirmed });

        var result = ReplyParser.Parse("""{"question":"Q?","suggestions":[{"section":"goals","text":"same goal","sources":["A1"]}]}""", _session, _context);

        result.IsValid.ShouldBeTrue();
        result.Suggestions.ShouldBeEmpty();
    }
}

internal static class Sessions
{
    public static FeatureSession WithOneAnswer()
    {
        var session = new FeatureSession { Id = "f", Slug = "f", Title = "Feature" };
        session.Answers.Add(new Answer { Id = "A1", Kind = AnswerKind.Answer, Text = "Operators type weights from paper." });
        return session;
    }
}
