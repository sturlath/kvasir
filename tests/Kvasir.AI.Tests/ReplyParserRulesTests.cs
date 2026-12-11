using Kvasir.AI.Protocol;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.TestSupport;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>What a reply may cite, and what each task's reply must hold.</summary>
public sealed class ReplyParserRulesTests : IAsyncLifetime
{
    private readonly FeatureSession _session = Sessions.WithOneAnswer();

    /// <summary>What the run had to go on: the sample notes, read on every turn.</summary>
    private FeatureContext _context = FeatureContext.None;

    public async ValueTask InitializeAsync() => _context = await TestContexts.WithSampleNotesAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public ReplyParserRulesTests() =>
        _session.Materials.Add(new Material { Id = "M1", Kind = MaterialKinds.Imported, Title = "Description", Origin = "APP-1 description", Text = "Weights come from the scale." });

    private static string Suggestion(string section, string source) =>
        $$"""{"question":"Q?","suggestions":[{"section":"{{section}}","text":"A line.","sources":["{{source}}"]}]}""";

    private ParseResult Parse(string raw, ReplyRules? rules = null) => ReplyParser.Parse(raw, _session, _context, rules);

    [Fact]
    public void A_suggestion_may_cite_imported_material_of_this_session()
    {
        var result = Parse(Suggestion("problem", "M1"));

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.Suggestions.Single().Sources.ShouldBe(["M1"]);
    }

    [Fact]
    public void An_unknown_material_id_invalidates_the_whole_reply()
    {
        var result = Parse("""
            {"question":"Q?","suggestions":[
              {"section":"goals","text":"From the answer.","sources":["A1"]},
              {"section":"goals","text":"From nowhere.","sources":["M9"]}]}
            """);

        result.IsValid.ShouldBeFalse();
        result.Suggestions.ShouldBeEmpty();
        result.Errors.ShouldContain(e => e.Contains("M9", StringComparison.Ordinal));
    }

    [Fact]
    public void A_claim_is_a_source_only_when_its_note_was_in_front_of_the_model()
    {
        Parse(Suggestion("problem", "OV-001")).IsValid.ShouldBeTrue();

        // The same reply in a run that read no notes.
        var off = ReplyParser.Parse(Suggestion("problem", "OV-001"), _session, FeatureContext.None);

        off.IsValid.ShouldBeFalse();
        off.Errors.ShouldContain(e => e.Contains("unknown source ids OV-001", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("OV-999", "an id the notes do not have")]
    [InlineData("ov-001", "ids are matched exactly")]
    [InlineData("XX-001", "an id that only looks like one")]
    public void An_id_that_is_not_in_the_notes_is_not_a_source(string id, string because)
    {
        var result = Parse(Suggestion("problem", id));

        result.IsValid.ShouldBeFalse(because);
        result.Errors.ShouldContain(e => e.Contains($"unknown source ids {id}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_id_that_stands_for_two_notes_cannot_be_cited()
    {
        var context = await TestContexts.WithNotesAsync(
            TestContext.Current.CancellationToken,
            ("one.md", "### AB-001 First\n- Status: current\n\nOne thing.\n\n### AB-002 Only here\n- Status: current\n\nAnother thing."),
            ("two.md", "### AB-001 Second\n- Status: planned\n\nSomething else."));

        context.DuplicateIds.ShouldBe(["AB-001"]);
        ReplyParser.Parse(Suggestion("technical-notes", "AB-001"), _session, context).IsValid.ShouldBeFalse();
        ReplyParser.Parse(Suggestion("technical-notes", "AB-002"), _session, context).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("M1")]
    [InlineData("A1")]
    public void Technical_notes_citing_material_or_an_answer_are_rejected(string source)
    {
        var result = Parse(Suggestion("technical-notes", source));

        result.IsValid.ShouldBeFalse();
        result.Suggestions.ShouldBeEmpty();
        result.Errors.ShouldContain(e => e.Contains("claims from the reference notes only", StringComparison.Ordinal));
    }

    [Fact]
    public void A_technical_note_that_mixes_a_claim_with_material_is_rejected()
    {
        var result = Parse("""{"question":"Q?","suggestions":[{"section":"technical-notes","text":"x","sources":["OV-001","M1"]}]}""");

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void A_technical_note_citing_a_claim_is_accepted_only_when_the_notes_were_read()
    {
        Parse(Suggestion("technical-notes", "OV-001")).IsValid.ShouldBeTrue();

        ReplyParser.Parse(Suggestion("technical-notes", "OV-001"), _session, FeatureContext.None).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Folding_a_gap_answer_needs_no_question()
    {
        var result = Parse("""{"say":"Noted.","question":"","suggestions":[{"section":"non-goals","text":"Sites abroad are left out.","sources":["A1"]}]}""", ReplyRules.FoldGap);

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.Suggestions.Single().Text.ShouldBe("Sites abroad are left out.");
        result.Outcome.ShouldBeNull();
    }

    [Fact]
    public void Folding_still_checks_every_source()
    {
        Parse("""{"say":"Noted.","suggestions":[{"section":"goals","text":"Invented.","sources":["A7"]}]}""", ReplyRules.FoldGap).IsValid.ShouldBeFalse();
        Parse("""{"outcome":"open-question","suggestions":[{"section":"goals","text":"Invented.","sources":["M9"]}]}""", ReplyRules.FoldChallenge).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("accepted-consequence", ChallengeOutcome.AcceptedConsequence)]
    [InlineData("open-question", ChallengeOutcome.OpenQuestion)]
    [InlineData("idea-changed", ChallengeOutcome.IdeaChanged)]
    [InlineData(" Idea-Changed ", ChallengeOutcome.IdeaChanged)]
    public void Folding_a_challenge_answer_returns_the_proposed_outcome(string written, ChallengeOutcome expected)
    {
        var result = Parse($$"""{"say":"That is a real cost.","outcome":"{{written}}"}""", ReplyRules.FoldChallenge);

        result.IsValid.ShouldBeTrue(string.Join("; ", result.Errors));
        result.Outcome.ShouldBe(expected);
    }

    [Theory]
    [InlineData("""{"say":"Noted."}""")]
    [InlineData("""{"say":"Noted.","outcome":null}""")]
    [InlineData("""{"say":"Noted.","outcome":""}""")]
    [InlineData("""{"say":"Noted.","outcome":"accepted"}""")]
    [InlineData("""{"say":"Noted.","outcome":"accepted consequence"}""")]
    public void Folding_a_challenge_answer_without_a_valid_outcome_is_rejected(string raw)
    {
        var result = Parse(raw, ReplyRules.FoldChallenge);

        result.IsValid.ShouldBeFalse();
        result.Outcome.ShouldBeNull();
        result.Errors.ShouldContain(e => e.Contains("outcome", StringComparison.Ordinal));
    }

    [Fact]
    public void An_interview_reply_still_needs_a_question_and_carries_no_outcome()
    {
        Parse("""{"say":"Noted.","suggestions":[]}""", ReplyRules.Interview).IsValid.ShouldBeFalse();
        Parse("""{"say":"Noted.","suggestions":[]}""").IsValid.ShouldBeFalse("interview rules are the default");

        var withOutcome = Parse("""{"question":"Q?","outcome":"idea-changed"}""", ReplyRules.Interview);

        withOutcome.IsValid.ShouldBeTrue();
        withOutcome.Outcome.ShouldBeNull();
    }
}
