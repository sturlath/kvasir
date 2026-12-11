using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class BriefEditorTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    [Fact]
    public void A_suggestion_starts_unconfirmed_and_is_not_rendered()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("Operators type weights from paper.");

        var item = _editor.AddSuggestion(session, BriefSection.ProblemAndContext, null, "Operators re-key weights from paper.", [a1.Id]);

        item.Status.ShouldBe(ItemStatus.Suggested);
        BriefMarkdownRenderer.Render(session).ShouldNotContain("re-key weights");
    }

    [Fact]
    public void A_suggestion_without_sources_is_refused()
    {
        var session = TestData.NewSession();

        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.Goals, null, "Faster", []));
    }

    [Fact]
    public void Confirming_needs_the_revision_the_requester_saw()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var item = _editor.AddSuggestion(session, BriefSection.Goals, null, "Goal", [a1.Id]);

        Should.Throw<BriefRuleException>(() => _editor.Confirm(session, item.Id, item.Revision + 1));
        item.Status.ShouldBe(ItemStatus.Suggested);

        _editor.Confirm(session, item.Id, item.Revision);
        item.Status.ShouldBe(ItemStatus.Confirmed);
        item.ConfirmedRevision.ShouldBe(1);
    }

    [Fact]
    public void Editing_makes_a_new_confirmed_revision_with_the_edit_as_source_and_resets_the_tester()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var item = _editor.AddSuggestion(session, BriefSection.AcceptanceCriteria, null, "It is done when X.", [a1.Id]);
        _editor.Confirm(session, item.Id, 1);
        _editor.RecordTester(session, item.Id, 1, LensState.Passed, null);

        _editor.Edit(session, item.Id, "It is done when Y.");

        item.Revision.ShouldBe(2);
        item.Status.ShouldBe(ItemStatus.Confirmed);
        item.ConfirmedRevision.ShouldBe(2);
        item.Tester.State.ShouldBe(LensState.NotRun);
        var edit = session.Answers[^1];
        edit.Kind.ShouldBe(AnswerKind.BriefEdit);
        item.SourceIds.ShouldContain(edit.Id);
    }

    [Fact]
    public void A_tester_verdict_for_an_older_revision_is_ignored()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var item = _editor.AddSuggestion(session, BriefSection.AcceptanceCriteria, null, "It is done when X.", [a1.Id]);
        _editor.Confirm(session, item.Id, 1);
        _editor.Edit(session, item.Id, "It is done when Y.");

        _editor.RecordTester(session, item.Id, 1, LensState.Passed, null);

        item.Tester.State.ShouldBe(LensState.NotRun);
    }

    [Fact]
    public void Technical_notes_cannot_be_confirmed_or_edited_only_removed()
    {
        var session = TestData.NewSession();
        var note = _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Touches label templates.", ["OV-019"]);

        Should.Throw<BriefRuleException>(() => _editor.Confirm(session, note.Id, 1));
        Should.Throw<BriefRuleException>(() => _editor.Edit(session, note.Id, "x"));

        _editor.Reject(session, note.Id);
        note.Status.ShouldBe(ItemStatus.Rejected);
    }

    [Fact]
    public void Confirming_a_new_header_value_supersedes_the_old_one()
    {
        var session = TestData.NewSession();
        _editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Product manager A");
        var second = _editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Product manager B");

        session.Header(HeaderField.RequestedBy).ShouldBe("Product manager B");
        session.Items.Count(i => i.Field == HeaderField.RequestedBy && i.Status == ItemStatus.Confirmed).ShouldBe(1);
        second.Status.ShouldBe(ItemStatus.Confirmed);
    }

    [Fact]
    public void Confirming_a_replacement_supersedes_the_replaced_line()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var old = _editor.AddSuggestion(session, BriefSection.Goals, null, "Old goal", [a1.Id]);
        _editor.Confirm(session, old.Id, 1);
        var replacement = _editor.AddSuggestion(session, BriefSection.Goals, null, "New goal", [a1.Id], replaces: old.Id);

        _editor.Confirm(session, replacement.Id, 1);

        old.Status.ShouldBe(ItemStatus.Superseded);
        session.Confirmed(BriefSection.Goals).Single().Text.ShouldBe("New goal");
    }

    [Fact]
    public void Two_new_versions_of_one_line_never_leave_two_lines_where_there_was_one()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var old = _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "Old hypothesis", [a1.Id]);
        _editor.Confirm(session, old.Id, 1);
        var first = _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "First new version", [a1.Id], replaces: old.Id);
        var second = _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "Second new version", [a1.Id], replaces: old.Id);

        _editor.Confirm(session, first.Id, 1);

        second.Replaces.ShouldBe(first.Id, "the waiting one now shows that it changes the accepted version");

        _editor.Confirm(session, second.Id, 1);

        session.Confirmed(BriefSection.Hypothesis).Single().Text.ShouldBe("Second new version");
        (old.Status, first.Status).ShouldBe((ItemStatus.Superseded, ItemStatus.Superseded));
    }

    [Fact]
    public void A_stored_second_version_that_still_names_the_first_line_replaces_the_version_accepted_since()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var old = _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "Old hypothesis", [a1.Id]);
        _editor.Confirm(session, old.Id, 1);
        var first = _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "First new version", [a1.Id], replaces: old.Id);
        _editor.Confirm(session, first.Id, 1);

        // As an earlier version stored it: still pointing at the line that is gone.
        var second = _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "Second new version", [a1.Id], replaces: old.Id);
        _editor.Confirm(session, second.Id, 1);

        session.Confirmed(BriefSection.Hypothesis).Single().Text.ShouldBe("Second new version");

        // And again, past two versions that were each replaced since.
        var third = _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "Third new version", [a1.Id], replaces: old.Id);
        _editor.Confirm(session, third.Id, 1);

        session.Confirmed(BriefSection.Hypothesis).Single().Text.ShouldBe("Third new version");
    }

    // ---- Accept all in a section ----

    private static ShownLine Shown(BriefItem item) => new(item.Id, item.Revision);

    [Fact]
    public void Accepting_all_in_a_section_confirms_the_lines_that_were_shown_and_no_other()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var first = _editor.AddSuggestion(session, BriefSection.Goals, null, "Fewer parcels go back.", [a1.Id]);
        var second = _editor.AddSuggestion(session, BriefSection.Goals, null, "Depots see late parcels.", [a1.Id]);
        var elsewhere = _editor.AddSuggestion(session, BriefSection.NonGoals, null, "No new scanner.", [a1.Id]);
        IReadOnlyList<ShownLine> shown = [Shown(first), Shown(second)];

        // A line that arrives after the requester looked is not part of the press.
        var late = _editor.AddSuggestion(session, BriefSection.Goals, null, "Customers get a text.", [a1.Id]);

        var result = _editor.ConfirmAll(session, BriefSection.Goals, shown);

        result.Accepted.ShouldBe([first.Id, second.Id]);
        result.StillWaiting.ShouldBeEmpty();
        first.ConfirmedRevision.ShouldBe(1);
        second.Status.ShouldBe(ItemStatus.Confirmed);
        late.Status.ShouldBe(ItemStatus.Suggested);
        elsewhere.Status.ShouldBe(ItemStatus.Suggested);
        BriefMarkdownRenderer.Render(session).ShouldNotContain("Customers get a text.");
    }

    [Fact]
    public void A_line_that_changed_since_it_was_shown_is_left_waiting_and_the_rest_is_accepted()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var read = _editor.AddSuggestion(session, BriefSection.Goals, null, "Fewer parcels go back.", [a1.Id]);
        var changed = _editor.AddSuggestion(session, BriefSection.Goals, null, "Depots see late parcels.", [a1.Id]);
        var gone = _editor.AddSuggestion(session, BriefSection.Goals, null, "Customers get a text.", [a1.Id]);
        IReadOnlyList<ShownLine> shown = [Shown(read), Shown(changed), Shown(gone)];
        changed.Text = "Depots see every late parcel within a minute.";
        changed.Revision = 2;
        _editor.Reject(session, gone.Id);

        var result = _editor.ConfirmAll(session, BriefSection.Goals, shown);

        result.Accepted.ShouldBe([read.Id]);
        result.StillWaiting.ShouldBe([changed.Id]);
        changed.Status.ShouldBe(ItemStatus.Suggested, "the requester has not read this wording");
        gone.Status.ShouldBe(ItemStatus.Rejected, "a line that is no longer waiting is left as it is");
    }

    [Fact]
    public void Accepting_all_puts_a_replaced_line_aside_as_accepting_one_does()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var old = _editor.AddSuggestion(session, BriefSection.Goals, null, "Old goal", [a1.Id]);
        _editor.Confirm(session, old.Id, 1);
        var replacement = _editor.AddSuggestion(session, BriefSection.Goals, null, "New goal", [a1.Id], replaces: old.Id);
        var other = _editor.AddSuggestion(session, BriefSection.Goals, null, "Another goal", [a1.Id]);

        _editor.ConfirmAll(session, BriefSection.Goals, [Shown(replacement), Shown(other)]);

        old.Status.ShouldBe(ItemStatus.Superseded);
        session.Confirmed(BriefSection.Goals).Select(i => i.Text).ShouldBe(["New goal", "Another goal"], ignoreOrder: true);
    }

    [Fact]
    public void Accept_all_is_for_one_section_and_never_for_details_or_technical_notes()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var goal = _editor.AddSuggestion(session, BriefSection.Goals, null, "Fewer parcels go back.", [a1.Id]);
        var nonGoal = _editor.AddSuggestion(session, BriefSection.NonGoals, null, "No new scanner.", [a1.Id]);
        var detail = _editor.AddSuggestion(session, BriefSection.Header, HeaderField.Industry, "Parcel delivery", [a1.Id]);

        Should.Throw<BriefRuleException>(() => _editor.ConfirmAll(session, BriefSection.Goals, [Shown(goal), Shown(nonGoal)]))
            .Message.ShouldContain($"Line {nonGoal.Id} is not a line of");
        Should.Throw<BriefRuleException>(() => _editor.ConfirmAll(session, BriefSection.Header, [Shown(detail)]));
        Should.Throw<BriefRuleException>(() => _editor.ConfirmAll(session, BriefSection.TechnicalNotes, []));
        Should.Throw<BriefRuleException>(() => _editor.ConfirmAll(session, BriefSection.Goals, [new ShownLine("B99", 1)]));

        // A press that is refused accepts nothing, not even the lines that were in order.
        goal.Status.ShouldBe(ItemStatus.Suggested);
        nonGoal.Status.ShouldBe(ItemStatus.Suggested);
        detail.Status.ShouldBe(ItemStatus.Suggested);
    }

    [Fact]
    public void Keeping_a_criterion_needs_a_current_tester_flag()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        var item = _editor.AddSuggestion(session, BriefSection.AcceptanceCriteria, null, "It works well.", [a1.Id]);
        _editor.Confirm(session, item.Id, 1);

        Should.Throw<BriefRuleException>(() => _editor.KeepDespiteFlag(session, item.Id));

        _editor.RecordTester(session, item.Id, 1, LensState.Flagged, "Not observable.");
        _editor.KeepDespiteFlag(session, item.Id);
        item.Tester.KeptDespiteFlag.ShouldBeTrue();
    }
}
