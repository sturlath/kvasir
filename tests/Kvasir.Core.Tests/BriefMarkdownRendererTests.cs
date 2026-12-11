using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class BriefMarkdownRendererTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    [Fact]
    public void A_flagged_tester_reason_does_not_appear_until_the_requester_keeps_the_line()
    {
        var session = TestData.NewSession();
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, "Nobody can observe well.");

        var flagged = BriefMarkdownRenderer.Render(session);

        flagged.ShouldContain("- It works well.");
        flagged.ShouldNotContain("Nobody can observe well.");
        flagged.ShouldNotContain("Tester note");

        _editor.KeepDespiteFlag(session, criterion.Id);
        var kept = BriefMarkdownRenderer.Render(session);

        kept.ShouldContain("(Tester note: Nobody can observe well.)");
    }

    [Fact]
    public void The_kept_tester_note_follows_its_own_criterion()
    {
        var session = TestData.NewSession();
        _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It is done when weights show per batch.");
        var vague = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        _editor.RecordTester(session, vague.Id, vague.Revision, LensState.Flagged, "Not observable.");
        _editor.KeepDespiteFlag(session, vague.Id);

        var lines = BriefMarkdownRenderer.Render(session, withSourceTags: false).ReplaceLineEndings("\n").Split('\n');

        lines.ShouldContain("- It is done when weights show per batch.");
        lines.ShouldContain("- It works well. (Tester note: Not observable.)");
    }

    [Fact]
    public void Answered_and_filed_critic_questions_are_rendered_as_challenge_log_rows()
    {
        var session = TestData.NewSession();
        session.AddChallenge(Critics.SkepticalDeveloper, "Why not a saved query?", "A saved query can't show weights per piece.", ChallengeOutcome.AcceptedConsequence);
        session.AddChallenge(Critics.Finance, "What is it worth?", "We don't know yet.", ChallengeOutcome.OpenQuestion);
        session.AddChallenge(Critics.Service, "Who gets the calls?", "Support does, and that changes the idea.", ChallengeOutcome.IdeaChanged);

        var brief = BriefMarkdownRenderer.Render(session);

        brief.ShouldContain("| Critic | Asked about | Answer | Outcome |");
        brief.ShouldContain("| Skeptical developer | Why not a saved query? | A saved query can't show weights per piece. | Accepted consequence |");
        brief.ShouldContain("| Finance / ROI | What is it worth? | We don't know yet. | Open question |");
        brief.ShouldContain("| Service & support | Who gets the calls? | Support does, and that changes the idea. | Idea changed |");
    }

    [Fact]
    public void Critic_questions_that_are_open_or_only_have_a_proposed_outcome_are_not_rendered()
    {
        var session = TestData.NewSession();
        session.AddChallenge(Critics.SkepticalDeveloper, "An open critic question?");
        session.AddChallenge(Critics.Finance, "An unfiled critic question?", "An unfiled answer.", outcome: null, proposed: ChallengeOutcome.AcceptedConsequence);

        var brief = BriefMarkdownRenderer.Render(session);

        brief.ShouldNotContain("An open critic question?");
        brief.ShouldNotContain("An unfiled critic question?");
        brief.ShouldNotContain("An unfiled answer.");
        brief.ShouldNotContain("Accepted consequence");
    }

    [Fact]
    public void Pipes_and_line_breaks_are_escaped_in_table_cells()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.Application, "Parcel Desk | Lockers");
        var question = _editor.Confirmed(session, BriefSection.OpenQuestions, "Scale A | scale B: which one?");
        question.WhoMightKnow = "Site lead | IT";
        session.AddChallenge(Critics.Operator, "Left | right?", "First line\nsecond | line", ChallengeOutcome.AcceptedConsequence);

        var lines = BriefMarkdownRenderer.Render(session, withSourceTags: false).ReplaceLineEndings("\n").Split('\n');

        lines.ShouldContain(@"| **Application** | Parcel Desk \| Lockers |");
        lines.ShouldContain(@"| Scale A \| scale B: which one? | Site lead \| IT | | |");
        lines.ShouldContain(@"| Everyday user | Left \| right? | First line second \| line | Accepted consequence |");
    }

    [Fact]
    public void Every_table_row_keeps_its_column_count_whatever_the_text_holds()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.RequestedBy, "A | B | C");
        _editor.Confirmed(session, BriefSection.OpenQuestions, "One | two | three?");
        session.AddChallenge(Critics.Finance, "a | b", "c | d\r\ne", ChallengeOutcome.OpenQuestion);

        var rows = BriefMarkdownRenderer.Render(session).ReplaceLineEndings("\n").Split('\n')
            .Where(l => l.StartsWith('|'))
            .ToList();

        static int Columns(string row) => row.Replace(@"\|", "", StringComparison.Ordinal).Count(c => c == '|') - 1;
        Columns(rows.Single(r => r.Contains("Requested by", StringComparison.Ordinal))).ShouldBe(2);
        Columns(rows.Single(r => r.Contains("three?", StringComparison.Ordinal))).ShouldBe(4);
        Columns(rows.Single(r => r.Contains("Finance", StringComparison.Ordinal))).ShouldBe(4);
    }

    [Fact]
    public void A_backslash_before_a_pipe_does_not_undo_the_escaping()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.Application, @"C:\|D");

        var row = BriefMarkdownRenderer.Render(session).ReplaceLineEndings("\n").Split('\n')
            .Single(l => l.Contains("**Application**", StringComparison.Ordinal));

        // In Markdown "\\|" is an escaped backslash followed by a live pipe, which splits the cell.
        row.ShouldBe(@"| **Application** | C:\\\|D |");
    }

    [Fact]
    public void Note_tags_are_shown_in_the_working_brief_answer_ids_never_and_readers_get_none()
    {
        var session = TestData.NewSession();
        var answer = session.AddAnswer("We lose 40 minutes a shift.");
        var line = _editor.AddSuggestion(session, BriefSection.ProblemAndContext, null, "About 40 minutes per shift are lost.", [answer.Id]);
        _editor.Confirm(session, line.Id, line.Revision);
        _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Touches label templates.", ["OV-019"]);

        var working = BriefMarkdownRenderer.Render(session);
        var forReaders = BriefMarkdownRenderer.Render(session, withSourceTags: false);

        working.ReplaceLineEndings("\n").ShouldContain("- About 40 minutes per shift are lost.\n");
        working.ShouldNotContain($"[{answer.Id}]", Case.Sensitive, "the answers are not in any file beside brief.md");
        working.ShouldContain("- Touches label templates. [OV-019]");
        forReaders.ShouldContain("- About 40 minutes per shift are lost.");
        forReaders.ShouldNotContain($"[{answer.Id}]");
        forReaders.ShouldNotContain("[OV-019]");
    }

    [Fact]
    public void Suggested_and_rejected_lines_and_raw_answers_are_not_rendered()
    {
        var session = TestData.NewSession();
        session.AddAnswer("A raw answer nobody turned into a line.");
        foreach (var section in Sections.BodySections)
        {
            _editor.Suggested(session, section, $"Suggested {section}");
            _editor.Rejected(session, section, $"Rejected {section}");
        }

        _editor.Suggested(session, BriefSection.Header, "Suggested requester", HeaderField.RequestedBy);

        var brief = BriefMarkdownRenderer.Render(session);

        brief.ShouldNotContain("Suggested");
        brief.ShouldNotContain("Rejected");
        brief.ShouldNotContain("A raw answer nobody turned into a line.");
        brief.ShouldNotContain("Something the requester said.");
    }

    [Fact]
    public void Technical_notes_are_labelled_as_unconfirmed_AI_text()
    {
        var session = TestData.NewSession();
        _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Touches label templates.", ["OV-019"]);

        var brief = BriefMarkdownRenderer.Render(session).ReplaceLineEndings("\n");

        var notes = brief[brief.IndexOf("## Technical Notes (AI, unverified, for developers)", StringComparison.Ordinal)..];
        notes.ShouldContain("not confirmed by the requester or the team");
        notes.ShouldContain("- Touches label templates. [OV-019]");
        brief[..brief.IndexOf("## Technical Notes", StringComparison.Ordinal)].ShouldNotContain("Touches label templates.");
    }

    [Fact]
    public void The_feature_link_row_exists_only_once_the_requester_has_set_a_link()
    {
        var session = TestData.NewSession();
        BriefMarkdownRenderer.Render(session).ShouldNotContain("Feature link");

        _editor.Suggested(session, BriefSection.Header, "https://example.aha.io/features/APP-11", HeaderField.FeatureLink);
        BriefMarkdownRenderer.Render(session).ShouldNotContain("Feature link");

        _editor.ConfirmedHeader(session, HeaderField.FeatureLink, "https://example.aha.io/features/APP-12");
        BriefMarkdownRenderer.Render(session).ReplaceLineEndings("\n").Split('\n')
            .ShouldContain("| **Feature link** | https://example.aha.io/features/APP-12 |");
    }

    [Fact]
    public void Every_header_field_is_a_detail_except_the_feature_link()
    {
        Enum.GetValues<HeaderField>().Except(Sections.DetailFields).ShouldBe([HeaderField.FeatureLink]);
        Sections.DetailFields.ShouldBeUnique();
    }

    [Fact]
    public void The_header_reports_the_DOR_level_and_which_reference_notes_were_used()
    {
        var session = _editor.Dor2Session();
        session.NotesDate = "2026-11-07";
        session.ContextSourceIds = ["0123456789abcdef0123456789abcdef"];

        BriefMarkdownRenderer.Render(session).ShouldContain("| **Readiness (DOR)** | 2 |");
        BriefMarkdownRenderer.Render(session).ShouldContain("| **Reference notes version** | 2026-11-07 |");

        // A feature that uses no notes has no such row at all.
        session.ContextSourceIds = [];
        BriefMarkdownRenderer.Render(session).ShouldNotContain("Reference notes version");

        BriefMarkdownRenderer.Render(TestData.NewSession()).ShouldContain("| **Readiness (DOR)** | 0, missing: ");
        BriefMarkdownRenderer.Render(TestData.NewSession()).ShouldNotContain("notes version");
    }
}
