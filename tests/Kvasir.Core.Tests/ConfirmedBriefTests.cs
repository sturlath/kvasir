using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// <see cref="ConfirmedBrief"/> is the only thing renderers see, so these tests pin the scribe
/// rule: what the requester did not confirm is not in it.
/// </summary>
public sealed class ConfirmedBriefTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    [Fact]
    public void Suggested_rejected_and_superseded_lines_are_absent_from_every_section()
    {
        var session = TestData.NewSession();
        foreach (var section in Sections.BodySections)
        {
            _editor.Confirmed(session, section, $"Confirmed {section}");
            _editor.Suggested(session, section, $"Suggested {section}");
            _editor.Rejected(session, section, $"Rejected {section}");
            _editor.Superseded(session, section, $"Old {section}", $"New {section}");
        }

        var brief = ConfirmedBrief.From(session);

        foreach (var section in Sections.BodySections)
        {
            brief.Lines(section).Select(l => l.Text).ShouldBe([$"Confirmed {section}", $"New {section}"], ignoreOrder: true);
        }

        brief.AllTexts().ShouldNotContain(t =>
            t.StartsWith("Suggested", StringComparison.Ordinal)
            || t.StartsWith("Rejected", StringComparison.Ordinal)
            || t.StartsWith("Old", StringComparison.Ordinal));
    }

    [Fact]
    public void A_line_that_was_confirmed_and_then_rejected_is_absent()
    {
        var session = TestData.NewSession();
        var goal = _editor.Confirmed(session, BriefSection.Goals, "A goal the requester later dropped.");

        _editor.Reject(session, goal.Id);

        ConfirmedBrief.From(session).Lines(BriefSection.Goals).ShouldBeEmpty();
    }

    [Fact]
    public void A_section_with_nothing_confirmed_is_present_and_empty()
    {
        var brief = ConfirmedBrief.From(TestData.NewSession());

        brief.Sections.Keys.ShouldBe(Sections.BodySections, ignoreOrder: true);
        brief.Sections.Values.ShouldAllBe(lines => lines.Count == 0);
        brief.Header.ShouldBeEmpty();
        brief.TechnicalNotes.ShouldBeEmpty();
        brief.ChallengeLog.ShouldBeEmpty();
    }

    [Fact]
    public void Confirmed_header_values_are_present_and_unconfirmed_ones_are_not()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.RequestedBy, "Quality manager");
        _editor.ConfirmedHeader(session, HeaderField.TargetRelease, "2027.1");
        _editor.ConfirmedHeader(session, HeaderField.Industry, "Retail");
        _editor.ConfirmedHeader(session, HeaderField.Industry, "Logistics");
        _editor.Suggested(session, BriefSection.Header, "Suggested product manager", HeaderField.ProductManager);
        var rejected = _editor.Suggested(session, BriefSection.Header, "Rejected application", HeaderField.Application);
        _editor.Reject(session, rejected.Id);

        var brief = ConfirmedBrief.From(session);

        brief.HeaderValue(HeaderField.RequestedBy).ShouldBe("Quality manager");
        brief.HeaderValue(HeaderField.TargetRelease).ShouldBe("2027.1");
        brief.HeaderValue(HeaderField.Industry).ShouldBe("Logistics", "the newer confirmed value supersedes the older one");
        brief.HeaderValue(HeaderField.ProductManager).ShouldBeNull();
        brief.HeaderValue(HeaderField.Application).ShouldBeNull();
        brief.Header.Count.ShouldBe(3);
    }

    [Fact]
    public void A_suggested_header_value_does_not_replace_the_confirmed_one()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.RequestedBy, "Quality manager");
        _editor.Suggested(session, BriefSection.Header, "Someone the AI guessed", HeaderField.RequestedBy);

        ConfirmedBrief.From(session).HeaderValue(HeaderField.RequestedBy).ShouldBe("Quality manager");
    }

    [Fact]
    public void Header_lines_never_show_up_as_body_lines()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.RequestedBy, "Quality manager");

        var brief = ConfirmedBrief.From(session);

        brief.Sections.Values.SelectMany(l => l).ShouldBeEmpty();
        brief.Sections.ContainsKey(BriefSection.Header).ShouldBeFalse();
        brief.Sections.ContainsKey(BriefSection.TechnicalNotes).ShouldBeFalse();
    }

    [Fact]
    public void Technical_notes_hold_suggested_notes_but_not_rejected_ones()
    {
        var session = TestData.NewSession();
        var kept = _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Touches label templates.", ["OV-019"]);
        var removed = _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Needs the raw data processor.", ["OV-012"]);
        _editor.Reject(session, removed.Id);

        var notes = ConfirmedBrief.From(session).TechnicalNotes;

        var note = notes.ShouldHaveSingleItem();
        note.Id.ShouldBe(kept.Id);
        note.Text.ShouldBe("Touches label templates.");
        note.SourceIds.ShouldBe(["OV-019"]);
    }

    [Fact]
    public void A_superseded_technical_note_is_not_exported()
    {
        var session = TestData.NewSession();
        var note = _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "An old note.", ["OV-019"]);
        note.Status = ItemStatus.Superseded;

        ConfirmedBrief.From(session).TechnicalNotes.ShouldBeEmpty();
    }

    [Fact]
    public void A_tester_reason_is_exported_only_after_the_requester_kept_the_flagged_line()
    {
        var session = TestData.NewSession();
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");

        ConfirmedBrief.From(session).Lines(BriefSection.AcceptanceCriteria).Single().KeptTesterNote.ShouldBeNull();

        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, "Nobody can observe 'well'.");
        ConfirmedBrief.From(session).Lines(BriefSection.AcceptanceCriteria).Single().KeptTesterNote
            .ShouldBeNull("a flag alone is AI text the requester has not accepted");

        _editor.KeepDespiteFlag(session, criterion.Id);
        ConfirmedBrief.From(session).Lines(BriefSection.AcceptanceCriteria).Single().KeptTesterNote
            .ShouldBe("Nobody can observe 'well'.");
    }

    [Fact]
    public void A_kept_tester_reason_is_dropped_when_the_criterion_is_edited_after_the_flag()
    {
        var session = TestData.NewSession();
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, "Nobody can observe 'well'.");
        _editor.KeepDespiteFlag(session, criterion.Id);

        _editor.Edit(session, criterion.Id, "It is done when weights show per batch.");

        var line = ConfirmedBrief.From(session).Lines(BriefSection.AcceptanceCriteria).Single();
        line.Text.ShouldBe("It is done when weights show per batch.");
        line.KeptTesterNote.ShouldBeNull();
    }

    [Fact]
    public void A_kept_tester_reason_for_an_older_revision_is_not_exported()
    {
        // Even if a stale result survives in the data, it only counts for the revision it was made on.
        var session = TestData.NewSession();
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        criterion.Tester = new LensResult(LensState.Flagged, ForRevision: criterion.Revision, "Stale remark.", KeptDespiteFlag: true);
        criterion.Revision++;

        ConfirmedBrief.From(session).Lines(BriefSection.AcceptanceCriteria).Single().KeptTesterNote.ShouldBeNull();
    }

    [Theory]
    [InlineData(LensState.Passed)]
    [InlineData(LensState.Failed)]
    public void A_tester_reason_on_a_line_that_is_not_flagged_is_not_exported(LensState state)
    {
        var session = TestData.NewSession();
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It is done when weights show per batch.");
        criterion.Tester = new LensResult(state, criterion.Revision, "The Tester gave no verdict for this line.", KeptDespiteFlag: true);

        ConfirmedBrief.From(session).Lines(BriefSection.AcceptanceCriteria).Single().KeptTesterNote.ShouldBeNull();
    }

    [Fact]
    public void A_kept_tester_reason_outside_the_acceptance_criteria_is_not_exported()
    {
        var session = TestData.NewSession();
        var goal = _editor.Confirmed(session, BriefSection.Goals, "A goal.");
        goal.Tester = new LensResult(LensState.Flagged, goal.Revision, "Not a criterion.", KeptDespiteFlag: true);

        ConfirmedBrief.From(session).Lines(BriefSection.Goals).Single().KeptTesterNote.ShouldBeNull();
    }

    [Fact]
    public void The_challenge_log_holds_only_answered_questions_with_an_outcome_the_requester_chose()
    {
        var session = TestData.NewSession();
        session.AddChallenge(Critics.SkepticalDeveloper, "Open question from the critic?");
        session.AddChallenge(Critics.Finance, "Answered but only proposed?", "My unfiled answer.", outcome: null, proposed: ChallengeOutcome.OpenQuestion);
        session.AddChallenge(Critics.Operator, "Answered and filed?", "Sites without scales won't benefit, and that is fine.", ChallengeOutcome.AcceptedConsequence, proposed: ChallengeOutcome.IdeaChanged);
        var skipped = session.AddChallenge(Critics.Service, "Skipped with a stray outcome?", "An answer.", ChallengeOutcome.IdeaChanged);
        skipped.Status = ChallengeStatus.Skipped;

        var row = ConfirmedBrief.From(session).ChallengeLog.ShouldHaveSingleItem();

        row.Critic.ShouldBe("Everyday user");
        row.Question.ShouldBe("Answered and filed?");
        row.Answer.ShouldBe("Sites without scales won't benefit, and that is fine.", "the answer is the requester's own words");
        row.Outcome.ShouldBe(ChallengeOutcome.AcceptedConsequence, "the requester's choice counts, not Kvasir's proposal");
    }

    [Fact]
    public void A_filed_question_without_a_recorded_answer_is_not_logged()
    {
        var session = TestData.NewSession();
        var question = session.AddChallenge(Critics.Finance, "What is it worth?", "An answer.", ChallengeOutcome.OpenQuestion);
        question.AnswerId = "A99";

        ConfirmedBrief.From(session).ChallengeLog.ShouldBeEmpty();
    }

    [Fact]
    public void The_notes_date_is_only_reported_for_a_feature_that_reads_or_cites_notes()
    {
        var session = TestData.NewSession();
        session.NotesDate = "2026-11-07";

        ConfirmedBrief.From(session).NotesDate.ShouldBeNull("a date left by an earlier version says nothing while the feature has no sources and cites no note");

        session.ContextSourceIds = ["0123456789abcdef0123456789abcdef"];
        ConfirmedBrief.From(session).NotesDate.ShouldBe("2026-11-07");

        session.ContextSourceIds = [];
        session.Items.Add(new BriefItem { Id = "B1", Section = BriefSection.TechnicalNotes, Text = "A note.", SourceIds = ["OV-001"], Status = ItemStatus.Suggested });
        ConfirmedBrief.From(session).NotesDate.ShouldBe("2026-11-07", "a line still cites a note");

        session.NotesDate = null;
        ConfirmedBrief.From(session).NotesDate.ShouldBeNull();
    }

    [Fact]
    public void Readiness_and_title_come_from_the_session()
    {
        var session = _editor.Dor2Session();

        var brief = ConfirmedBrief.From(session);

        brief.Title.ShouldBe(session.Title);
        brief.Readiness.DorLevel.ShouldBe(2);
    }
}
