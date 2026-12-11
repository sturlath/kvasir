using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// Two versions of a brief are compared in two ways: is there anything a reader would see, and
/// what would a person be told has changed. Neither guesses which line became which.
/// </summary>
public sealed class BriefChangesTests
{
    private readonly ManualClock _clock = new(TestData.Start);
    private readonly BriefEditor _editor;

    public BriefChangesTests() => _editor = new BriefEditor(_clock);

    private static SentBrief Sent(FeatureSession session, string sender = "Dana Sender", int daysLater = 0) =>
        SentBrief.From(ConfirmedBrief.From(session), new SendStamp(sender, KvasirFileTests.SentAt.AddDays(daysLater), session.Id, session.Revision + daysLater));

    private static FeatureSession Full() => new RenderedFilesTests().FullSession();

    private static BriefItem Line(FeatureSession session, string text) => session.Items.Single(i => i.Text == text && i.Status == ItemStatus.Confirmed);

    [Fact]
    public void The_same_brief_sent_again_by_someone_else_on_another_day_is_the_same()
    {
        var session = Full();
        var before = Sent(session);
        var after = Sent(session, "Robin Developer", daysLater: 3);

        BriefChanges.Same(before, after).ShouldBeTrue();
        BriefChanges.Between(before, after).ShouldBeEmpty();
    }

    [Fact]
    public void A_reworded_line_is_changed_and_shows_what_it_said_before()
    {
        var session = Full();
        var before = Sent(session);
        var goal = Line(session, "Fewer parcels go back to the carrier.");
        _editor.Edit(session, goal.Id, "Half as many parcels go back to the carrier.");

        var after = Sent(session);

        BriefChanges.Same(before, after).ShouldBeFalse();
        BriefChanges.Between(before, after).ShouldBe(
        [
            new BriefChange(BriefChangeKind.Changed, "goals", "Half as many parcels go back to the carrier.", "Fewer parcels go back to the carrier."),
        ]);
    }

    [Fact]
    public void Lines_that_came_and_went_are_added_and_removed_in_the_order_the_brief_is_read()
    {
        var session = Full();
        var before = Sent(session);
        _editor.Reject(session, Line(session, "No change to the courier app.").Id);
        _editor.AddByRequester(session, BriefSection.Goals, null, "Depots get fewer calls.");
        _editor.AddByRequester(session, BriefSection.RisksAndUnknowns, null, "A text may arrive at night.");

        var changes = BriefChanges.Between(before, Sent(session));

        changes.ShouldBe(
        [
            new BriefChange(BriefChangeKind.Added, "goals", "Depots get fewer calls."),
            new BriefChange(BriefChangeKind.Removed, "non-goals", "No change to the courier app."),
            new BriefChange(BriefChangeKind.Added, "risks", "A text may arrive at night."),
        ]);
    }

    [Fact]
    public void A_line_replaced_by_another_is_one_removed_and_one_added_and_never_guessed_to_be_the_same()
    {
        var session = Full();
        var before = Sent(session);
        var old = Line(session, "Send the reminder with the pickup code.");
        _editor.Reject(session, old.Id);
        _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "Send the reminder with the pickup code and the depot's hours.");

        var changes = BriefChanges.Between(before, Sent(session));

        changes.Select(c => c.Kind).ShouldBe([BriefChangeKind.Added, BriefChangeKind.Removed]);
        changes.ShouldAllBe(c => c.Part == "solution" && c.Before == null);
    }

    [Fact]
    public void A_detail_the_title_and_the_readiness_are_compared_too()
    {
        var session = Full();
        var before = Sent(session);
        session.Title = "Parcel reminders by text";
        _editor.ConfirmedHeader(session, HeaderField.TargetRelease, "Spring 2027");
        _editor.Reject(session, session.Items.Single(i => i.Field == HeaderField.Application && i.Status == ItemStatus.Confirmed).Id);
        var after = Sent(session);

        var changes = BriefChanges.Between(before, after);

        changes.ShouldContain(new BriefChange(BriefChangeKind.Changed, BriefChanges.TitlePart, "Parcel reminders by text", before.Title));
        changes.ShouldContain(new BriefChange(BriefChangeKind.Added, "target-release", "Spring 2027"));
        changes.ShouldContain(new BriefChange(BriefChangeKind.Removed, "application", "Parcel Desk | Lockers"));
        BriefChanges.Same(before, after).ShouldBeFalse();

        var lower = Sent(TestData.NewSession(session.Title));
        BriefChanges.Between(after, lower).ShouldContain(c => c.Part == BriefChanges.ReadinessPart && c.Kind == BriefChangeKind.Changed && c.Text == "DOR 0");
    }

    [Fact]
    public void A_change_only_in_a_remark_or_in_an_answered_question_is_still_a_change()
    {
        var session = Full();
        var before = Sent(session);
        Line(session, "Scale A | scale B: which one?").WhoMightKnow = "The depot manager";
        session.AddChallenge(Critics.Operator, "What if the phone number is wrong?", "The text is not sent, and the paper notice still is.", ChallengeOutcome.AcceptedConsequence);
        var after = Sent(session);

        BriefChanges.Same(before, after).ShouldBeFalse();
        BriefChanges.Between(before, after).ShouldBe(
        [
            new BriefChange(BriefChangeKind.Changed, "open-questions", "Scale A | scale B: which one?"),
            new BriefChange(BriefChangeKind.Added, BriefChanges.ChallengeLogPart, "Everyday user: What if the phone number is wrong?"),
        ]);
    }

    [Fact]
    public void The_order_of_the_lines_is_part_of_what_a_reader_sees()
    {
        var session = Full();
        var before = Sent(session);
        var after = Sent(session);
        after.Lines(BriefSection.OpenQuestions).Count.ShouldBe(2);
        after.Sections.Single(s => s.Section == "open-questions").Lines.Reverse();

        BriefChanges.Same(before, after).ShouldBeFalse();
        BriefChanges.Between(before, after).ShouldBeEmpty("no line was added, changed or removed");
    }

    [Fact]
    public void Against_a_version_without_keys_a_line_is_the_same_only_when_its_text_is()
    {
        var session = Full();
        var old = KvasirFile.TryRead(File.ReadAllText(Path.Combine(GoldenFolder(), "kvasir-file-v1.md"))).Brief.ShouldNotBeNull();
        old.Sections.SelectMany(s => s.Lines).ShouldAllBe(l => l.Key == null);
        var now = Sent(session);

        var changes = BriefChanges.Between(old, now);

        changes.ShouldNotContain(c => c.Text == "Fewer parcels go back to the carrier.", "the same text is the same line");
        changes.ShouldNotContain(c => c.Kind == BriefChangeKind.Changed && c.Before != null && c.Part == "goals");
    }

    [Fact]
    public void A_developers_part_is_compared_like_the_brief_and_an_empty_one_is_no_part()
    {
        var session = Full();
        var before = Sent(session);
        var withEmptyPlan = Sent(session);
        typeof(SentBrief).GetProperty(nameof(SentBrief.Plan))!.SetValue(withEmptyPlan, new List<SentSection> { new() { Section = "plan-approach", Lines = [] } });

        BriefChanges.Same(before, withEmptyPlan).ShouldBeTrue();

        typeof(SentBrief).GetProperty(nameof(SentBrief.Plan))!.SetValue(withEmptyPlan, new List<SentSection>
        {
            new() { Section = "plan-approach", Lines = [new SentLine { Key = "B90", Text = "Read the carrier's feed every five minutes." }] },
        });
        BriefChanges.Same(before, withEmptyPlan).ShouldBeFalse();
        BriefChanges.Between(before, withEmptyPlan).ShouldBe([new BriefChange(BriefChangeKind.Added, "plan-approach", "Read the carrier's feed every five minutes.")]);
    }

    [Theory]
    [InlineData("goals", "Scope: Goals")]
    [InlineData("plan-risks", "Technical risks")]
    [InlineData("requested-by", "Requested by")]
    [InlineData("title", "Title")]
    [InlineData("readiness", "Readiness")]
    [InlineData("challenge-log", "Challenge Log")]
    [InlineData("something-else", "something-else")]
    public void A_part_has_the_heading_a_person_knows_it_by(string part, string title) =>
        BriefChanges.PartTitle(part).ShouldBe(title);

    private static string GoldenFolder([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "Golden");

    // ---- The history a page keeps

    [Fact]
    public void A_new_page_starts_its_history_with_one_row_and_no_changes()
    {
        var first = Sent(Full());

        var history = BriefChanges.History(null, first, KvasirFileTests.SentAt, "Dana Sender");

        var row = history.ShouldHaveSingleItem();
        row.First.ShouldBeTrue();
        row.By.ShouldBe("Dana Sender");
        row.Changes.ShouldBeNull();
        (row.Added + row.Changed + row.Removed).ShouldBe(0);
    }

    [Fact]
    public void An_update_goes_on_top_of_the_history_the_page_had()
    {
        var session = Full();
        var before = Sent(session);
        before.Updates = BriefChanges.History(null, before, KvasirFileTests.SentAt, "Dana Sender");
        _editor.AddByRequester(session, BriefSection.Goals, null, "Depots get fewer calls.");
        var after = Sent(session, "Robin Developer", daysLater: 2);

        var history = BriefChanges.History(before, after, KvasirFileTests.SentAt.AddDays(2), "Robin Developer");

        history.Count.ShouldBe(2);
        history[0].By.ShouldBe("Robin Developer");
        history[0].First.ShouldBeFalse();
        history[0].Added.ShouldBe(1);
        history[0].Changes.ShouldNotBeNull().ShouldHaveSingleItem().Text.ShouldBe("Depots get fewer calls.");
        history[1].First.ShouldBeTrue();
        history[1].By.ShouldBe("Dana Sender");
    }

    [Fact]
    public void Only_the_newest_updates_keep_their_changes_and_the_history_has_an_end()
    {
        var session = Full();
        var page = Sent(session);
        page.Updates = BriefChanges.History(null, page, KvasirFileTests.SentAt, "Dana Sender");
        for (var i = 1; i <= SentBrief.MaxUpdates + 5; i++)
        {
            _editor.AddByRequester(session, BriefSection.Goals, null, $"Goal number {i}.");
            var next = Sent(session, daysLater: i);
            next.Updates = BriefChanges.History(page, next, KvasirFileTests.SentAt.AddDays(i), "Dana Sender");
            page = next;
        }

        var history = page.Updates.ShouldNotBeNull();
        history.Count.ShouldBe(SentBrief.MaxUpdates);
        history.Take(BriefChanges.FullUpdates).ShouldAllBe(u => u.Changes != null);
        history.Skip(BriefChanges.FullUpdates).ShouldAllBe(u => u.Changes == null);
        history[BriefChanges.FullUpdates].Added.ShouldBe(1, "an older update keeps its counts");
        page.Problem().ShouldBeNull();
    }

    [Fact]
    public void The_history_and_the_page_version_are_not_part_of_what_the_brief_says()
    {
        var session = Full();
        var before = Sent(session);
        var after = Sent(session);
        after.PageVersion = 7;
        after.Updates = BriefChanges.History(null, after, KvasirFileTests.SentAt, "Dana Sender");

        BriefChanges.Same(before, after).ShouldBeTrue();
    }

    [Fact]
    public void Two_briefs_that_did_not_grow_from_one_another_are_compared_by_their_text_alone()
    {
        // Two features grew from one brief, and each gave its new line the next free id.
        var one = Full();
        var other = Full();
        var mine = _editor.AddByRequester(one, BriefSection.Goals, null, "Depots get fewer calls.");
        var theirs = _editor.AddByRequester(other, BriefSection.Goals, null, "Recipients can choose another day.");
        mine.Id.ShouldBe(theirs.Id);

        var byKey = BriefChanges.Between(Sent(other), Sent(one));
        var byText = BriefChanges.Between(Sent(other), Sent(one), byKey: false);

        byKey.ShouldHaveSingleItem().Kind.ShouldBe(BriefChangeKind.Changed, "by key, the two lines look like one line that was reworded");
        byText.Select(c => (c.Kind, c.Text)).ShouldBe(
        [
            (BriefChangeKind.Added, "Depots get fewer calls."),
            (BriefChangeKind.Removed, "Recipients can choose another day."),
        ]);
    }

    [Theory]
    [InlineData("\"pageVersion\":0")]
    [InlineData("\"updates\":[{\"at\":\"2026-11-12T09:00:00+00:00\",\"by\":\" \"}]")]
    [InlineData("\"updates\":[{\"at\":\"2026-11-12T09:00:00+00:00\",\"by\":\"Dana\",\"dorLevel\":5}]")]
    [InlineData("\"updates\":[{\"at\":\"2026-11-12T09:00:00+00:00\",\"by\":\"Dana\",\"changes\":[{\"kind\":\"added\",\"part\":\"goals\",\"text\":\"\"}]}]")]
    public void A_history_that_is_not_whole_is_refused(string extra)
    {
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(Sent(Full())));
        var read = KvasirFile.TryRead(KvasirFileTests.Block(json[..^1] + "," + extra + "}"));

        read.Ok.ShouldBeFalse();
    }

    [Fact]
    public void A_file_of_an_earlier_format_can_not_carry_a_history()
    {
        var json = KvasirFileTests.PayloadJson(File.ReadAllText(Path.Combine(GoldenFolder(), "kvasir-file-v2.md")));
        KvasirFile.TryRead(KvasirFileTests.Block(json, version: 2)).Ok.ShouldBeTrue("the fixture itself reads");

        KvasirFile.TryRead(KvasirFileTests.Block(json[..^1] + ",\"pageVersion\":3}", version: 2)).Ok.ShouldBeFalse();
    }
}
