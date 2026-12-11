using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Egm;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// A brief that came in a Kvasir file. Taken as it is, its lines are confirmed as received and
/// locked, and every output says so. Gone through again, every line is a suggestion and nothing of
/// it reaches an output until the receiver accepts it.
/// </summary>
public sealed class ReceivedTests
{
    private readonly ManualClock _clock = new(TestData.Start.AddDays(1));
    private readonly BriefEditor _editor;

    public ReceivedTests() => _editor = new BriefEditor(_clock);

    private const string AcceptedNote =
        "Received from Dana Sender as a Kvasir file exported 2026-11-07. Accepted as received on 2026-11-08, not checked again.";

    private static IEnumerable<string> Outputs(FeatureSession session)
    {
        var brief = ConfirmedBrief.From(session);
        yield return BriefMarkdownRenderer.Render(brief);
        yield return PlanningPage.Build(brief).ToMarkdown();
        yield return ConfluencePageRenderer.Render(brief, "a1");
        yield return AhaTextRenderer.Render(brief).DescriptionText;
        yield return AhaTextRenderer.BuildDocument(brief).ToMarkdown();
        yield return EgmConceptBrief.Build(brief).ToMarkdown();
    }

    /// <summary>Opens a brief as the receiver's Kvasir does: from the file's text, on a new feature.</summary>
    private FeatureSession Open(SentBrief sent, ReceivedMode mode)
    {
        var read = KvasirFile.TryRead(KvasirFileTests.Write(sent));
        read.Ok.ShouldBeTrue(read.Error);
        var session = new FeatureSession { Id = "f2", Slug = "received", Title = read.Brief!.Title, CreatedAt = _clock.GetUtcNow(), UpdatedAt = _clock.GetUtcNow() };
        _editor.AddReceived(session, read.Brief, read.Checksum!, mode);
        return session;
    }

    private FeatureSession Accepted() => Open(KvasirFileTests.Sent(new RenderedFilesTests().FullSession()), ReceivedMode.Accepted);

    [Fact]
    public void Accepted_as_it_is_the_brief_reads_the_same_and_is_as_ready_as_it_was_sent()
    {
        var sender = ConfirmedBrief.From(new RenderedFilesTests().FullSession());

        var session = Accepted();
        var brief = ConfirmedBrief.From(session);

        brief.Title.ShouldBe(sender.Title);
        brief.AllTexts().ShouldBe(sender.AllTexts());
        brief.Header.ShouldBe(sender.Header);
        brief.Readiness.DorLevel.ShouldBe(sender.Readiness.DorLevel);
        brief.Readiness.MissingForNextLevel.ShouldBe(sender.Readiness.MissingForNextLevel);
        brief.NotesDate.ShouldBe(sender.NotesDate);
        brief.ChallengeLog.ShouldBe(sender.ChallengeLog);

        // The Tester's verdicts are the sender's: one criterion passed, one kept with its remark.
        var criteria = brief.Lines(BriefSection.AcceptanceCriteria);
        criteria.Select(c => (c.TesterPassed, c.KeptTesterNote)).ShouldBe(sender.Lines(BriefSection.AcceptanceCriteria).Select(c => (c.TesterPassed, c.KeptTesterNote)));
        criteria.ShouldContain(c => c.TesterPassed);
        criteria.ShouldContain(c => c.KeptTesterNote == "Not observable.");

        session.Items.ShouldAllBe(i => i.Status == ItemStatus.Confirmed && i.Origin == ItemOrigin.Import);
        var material = session.Materials.ShouldHaveSingleItem();
        material.Kind.ShouldBe(MaterialKinds.Received);
        session.Items.ShouldAllBe(i => i.SourceIds.SequenceEqual(new[] { material.Id }), "a received line cites the received text, never an answer");
        session.Answers.ShouldBeEmpty();
    }

    [Fact]
    public void Sent_on_again_an_accepted_brief_is_the_same_brief()
    {
        var first = KvasirFileTests.Sent(new RenderedFilesTests().FullSession());

        var second = SentBrief.From(ConfirmedBrief.From(Open(first, ReceivedMode.Accepted)), new SendStamp("Robin Receiver", KvasirFileTests.SentAt.AddDays(2), "f2", 3));

        second.Sections.Select(s => (s.Section, string.Join("|", s.Lines.Select(l => $"{l.Text}/{l.WhoMightKnow}/{l.TesterNote}/{l.TesterPassed}"))))
            .ShouldBe(first.Sections.Select(s => (s.Section, string.Join("|", s.Lines.Select(l => $"{l.Text}/{l.WhoMightKnow}/{l.TesterNote}/{l.TesterPassed}")))));
        second.Details.Select(d => (d.Field, d.Value)).ShouldBe(first.Details.Select(d => (d.Field, d.Value)));
        second.TechnicalNotes.Select(n => (n.Text, string.Join(",", n.NoteIds))).ShouldBe(first.TechnicalNotes.Select(n => (n.Text, string.Join(",", n.NoteIds))));
        second.ChallengeLog.Select(a => (a.Critic, a.Question, a.Answer, a.Outcome)).ShouldBe(first.ChallengeLog.Select(a => (a.Critic, a.Question, a.Answer, a.Outcome)));
        second.DorLevel.ShouldBe(first.DorLevel);
        second.Hops.ShouldHaveSingleItem().ShouldBe(new Hop("Dana Sender", KvasirFileTests.SentAt, true, TestData.Start.AddDays(1)));
    }

    [Fact]
    public void Every_output_says_the_lines_were_accepted_as_received()
    {
        var session = Accepted();

        ConfirmedBrief.From(session).ConfirmationNote.ShouldNotBeNull().ShouldStartWith(AcceptedNote);
        foreach (var output in Outputs(session))
        {
            output.ShouldContain(AcceptedNote);
            output.ShouldContain("The technical notes came with it: they cite the sender");
        }
    }

    [Fact]
    public void Who_confirmed_the_lines_travels_from_a_reviewer_through_two_receivers()
    {
        // A reviewer checked an existing feature and sent it. The first receiver accepted it as it
        // was and sent it on. The second receiver accepted that.
        var reviewed = new RenderedFilesTests().FullSession();
        reviewed.PickedUpBy = PickedUpRole.Reviewer;
        var first = Open(KvasirFileTests.Sent(reviewed), ReceivedMode.Accepted);
        _clock.Advance(TimeSpan.FromDays(2));
        var onward = SentBrief.From(ConfirmedBrief.From(first), new SendStamp("Robin Receiver", _clock.GetUtcNow(), first.Id, 4));
        _clock.Advance(TimeSpan.FromDays(1));

        var second = Open(onward, ReceivedMode.Accepted);

        const string expected =
            "Received from Robin Receiver as a Kvasir file exported 2026-11-10. Accepted as received on 2026-11-11, not checked again. " +
            ConfirmedBrief.ReviewerNote +
            " Before that, Robin Receiver received it from Dana Sender (exported 2026-11-07) and accepted it as received on 2026-11-08.";
        foreach (var output in Outputs(second))
        {
            output.ShouldContain(expected);
        }

        foreach (var output in Outputs(first))
        {
            output.ShouldContain(AcceptedNote + " " + ConfirmedBrief.ReviewerNote);
        }

        BriefSummary.Of(onward).Facts.ShouldContain(f => f.Name == "Who confirmed it" && f.Value == ConfirmedBrief.ReviewerNote);
        BriefSummary.Of(onward).Facts.ShouldContain(f => f.Name == "Before that" && f.Value.StartsWith("Robin Receiver received it from Dana Sender", StringComparison.Ordinal));
    }

    [Fact]
    public void Nothing_is_said_about_receiving_for_a_feature_that_started_here()
    {
        var session = new RenderedFilesTests().FullSession();

        ConfirmedBrief.From(session).ConfirmationNote.ShouldBeNull();
        ConfirmedBrief.From(session).Hops.ShouldBeEmpty();
        foreach (var output in Outputs(session))
        {
            output.ShouldNotContain("Received from");
            output.ShouldNotContain("Accepted as received");
        }
    }

    // ---- a line keeps its id when it travels

    [Theory]
    [InlineData(ReceivedMode.Accepted)]
    [InlineData(ReceivedMode.Reviewed)]
    public void A_received_line_keeps_the_id_it_had_and_new_ids_start_above_the_highest(ReceivedMode mode)
    {
        var origin = new RenderedFilesTests().FullSession();
        var sent = KvasirFileTests.Sent(origin);
        sent.Format.ShouldBe(KvasirFile.Format);

        var session = Open(sent, mode);

        foreach (var section in Sections.BodySections)
        {
            var there = ConfirmedBrief.From(origin).Lines(section).Select(l => (l.Id, l.Text));
            session.Items.Where(i => i.Section == section).Select(i => (i.Id, i.Text)).ShouldBe(there);
        }

        var highest = sent.Sections.SelectMany(s => s.Lines).Max(l => int.Parse(l.Key![1..], System.Globalization.CultureInfo.InvariantCulture));
        var details = session.Items.Where(i => i.Section == BriefSection.Header).Select(i => int.Parse(i.Id[1..], System.Globalization.CultureInfo.InvariantCulture)).ToList();
        details.ShouldNotBeEmpty();
        details.ShouldAllBe(n => n > highest);
        session.Items.Select(i => i.Id).ShouldBeUnique();
        session.NextItemId().ShouldBe($"B{session.Items.Max(i => int.Parse(i.Id[1..], System.Globalization.CultureInfo.InvariantCulture)) + 1}");
    }

    [Fact]
    public void A_brief_that_went_there_and_came_back_changed_is_compared_line_by_line()
    {
        var origin = new RenderedFilesTests().FullSession();
        var first = KvasirFileTests.Sent(origin);
        var there = Open(first, ReceivedMode.Reviewed);
        foreach (var item in there.Items.Where(i => i.Status == ItemStatus.Suggested).ToList())
        {
            _editor.Confirm(there, item.Id, item.Revision);
        }

        var goal = there.Items.Single(i => i.Text == "Fewer parcels go back to the carrier.");
        _editor.Edit(there, goal.Id, "A third fewer parcels go back to the carrier.");

        var changes = BriefChanges.Between(first, KvasirFileTests.Sent(there, "Robin Developer"));

        changes.ShouldContain(new BriefChange(BriefChangeKind.Changed, "goals", "A third fewer parcels go back to the carrier.", "Fewer parcels go back to the carrier."));
        changes.ShouldNotContain(c => c.Kind == BriefChangeKind.Removed && c.Part == "goals");
    }

    [Theory]
    [InlineData(ReceivedMode.Accepted)]
    [InlineData(ReceivedMode.Reviewed)]
    public void A_file_with_the_highest_key_there_is_can_not_make_two_lines_share_an_id(ReceivedMode mode)
    {
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(new RenderedFilesTests().FullSession())));
        var read = KvasirFile.TryRead(KvasirFileTests.Block(json.Replace("\"key\":\"B8\"", "\"key\":\"B999999\"", StringComparison.Ordinal)));
        read.Ok.ShouldBeTrue(read.Error);
        var session = new FeatureSession { Id = "f5", Slug = "high-keys", Title = read.Brief!.Title, CreatedAt = _clock.GetUtcNow(), UpdatedAt = _clock.GetUtcNow() };
        _editor.AddReceived(session, read.Brief, read.Checksum!, mode);
        session.Items.ShouldContain(i => i.Id == "B1000000", "a detail got the first id above the highest key");

        // What the receiver writes next is a line of its own, found by its own id.
        var own = mode == ReceivedMode.Accepted
            ? _editor.AddByRequester(session, BriefSection.PlanApproach, null, "Read the carrier's feed every five minutes.")
            : _editor.AddByRequester(session, BriefSection.Goals, null, "Depots get fewer calls.");

        session.Items.Select(i => i.Id).ShouldBeUnique();
        session.FindItem(own.Id).ShouldBeSameAs(own);
        own.Status.ShouldBe(ItemStatus.Confirmed);
        session.Items.Where(i => i.Section == BriefSection.Header).ShouldAllBe(i => i.Status == (mode == ReceivedMode.Accepted ? ItemStatus.Confirmed : ItemStatus.Suggested));
    }

    [Fact]
    public void An_id_that_is_taken_is_never_handed_out_again()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        _editor.AddSuggestion(session, BriefSection.Goals, null, "One", [a1.Id]);

        // Ids of a shape this version never wrote, as an older or damaged feature could hold.
        session.Items.Add(new BriefItem { Id = "B3", Section = BriefSection.Goals, Text = "Three", SourceIds = [a1.Id] });
        session.Items.Add(new BriefItem { Id = "B04", Section = BriefSection.Goals, Text = "Four, written oddly", SourceIds = [a1.Id] });
        session.Items.Add(new BriefItem { Id = "X9", Section = BriefSection.Goals, Text = "Something else", SourceIds = [a1.Id] });

        var next = _editor.AddSuggestion(session, BriefSection.Goals, null, "Next", [a1.Id]);

        next.Id.ShouldBe("B5");
        session.Items.Select(i => i.Id).ShouldBeUnique();
    }

    [Fact]
    public void A_file_of_the_format_before_keys_still_opens_and_its_lines_get_new_ids()
    {
        var read = KvasirFile.TryRead(File.ReadAllText(Path.Combine(GoldenFolder(), "kvasir-file-v2.md")));
        read.Ok.ShouldBeTrue(read.Error);
        read.Brief!.Format.ShouldBe(2);
        read.Brief.Sections.Concat(read.Brief.Plan ?? []).SelectMany(s => s.Lines).ShouldAllBe(l => l.Key == null);

        var session = new FeatureSession { Id = "f4", Slug = "older-file", Title = read.Brief.Title, CreatedAt = _clock.GetUtcNow(), UpdatedAt = _clock.GetUtcNow() };
        _editor.AddReceived(session, read.Brief, read.Checksum!, ReceivedMode.Accepted);

        session.Items.Select(i => i.Id).ShouldBe(Enumerable.Range(1, session.Items.Count).Select(n => $"B{n}"));
        session.Items.ShouldContain(i => Sections.IsPlan(i.Section));
    }

    [Theory]
    [InlineData("a key twice", "\"key\":\"B2\"", "\"key\":\"B1\"")]
    [InlineData("a key of another shape", "\"key\":\"B1\"", "\"key\":\"D1\"")]
    [InlineData("a key with a leading zero", "\"key\":\"B1\"", "\"key\":\"B01\"")]
    [InlineData("a key that is a path", "\"key\":\"B1\"", "\"key\":\"../B1\"")]
    [InlineData("a key too long to be one", "\"key\":\"B1\"", "\"key\":\"B1234567\"")]
    [InlineData("a key in a file of a format that has none", "\"format\":4", "\"format\":2")]
    public void A_file_with_keys_that_are_not_as_Kvasir_writes_them_is_refused_whole(string what, string from, string to)
    {
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(new RenderedFilesTests().FullSession())));
        json.ShouldContain(from, customMessage: what);
        var at = json.IndexOf(from, StringComparison.Ordinal);
        var changed = json[..at] + to + json[(at + from.Length)..];

        var read = KvasirFile.TryRead(KvasirFileTests.Block(changed, changed.Contains("\"format\":2", StringComparison.Ordinal) ? 2 : KvasirFile.Format));

        read.Ok.ShouldBeFalse(what);
        read.Error.ShouldNotBeNull().ShouldContain("not whole");
    }

    [Fact]
    public void A_line_without_a_key_in_a_file_of_the_format_that_has_them_is_refused()
    {
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(new RenderedFilesTests().FullSession())));
        var changed = json.Replace("\"key\":\"B1\",", "", StringComparison.Ordinal);
        changed.ShouldNotBe(json);

        KvasirFile.TryRead(KvasirFileTests.Block(changed)).Ok.ShouldBeFalse();
    }

    private static string GoldenFolder([System.Runtime.CompilerServices.CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "Golden");

    [Fact]
    public void Accept_all_cannot_put_a_received_line_aside_while_accepted()
    {
        var session = Accepted();
        var goal = session.Confirmed(BriefSection.Goals).First();

        // No path adds such a line while the brief is accepted. If one ever got in, one press must not get it past the lock.
        var intruder = new BriefItem { Id = session.NextItemId(), Section = BriefSection.Goals, Text = "Another goal entirely.", SourceIds = ["A1"], Replaces = goal.Id };
        session.Items.Add(intruder);

        var result = _editor.ConfirmAll(session, BriefSection.Goals, [new ShownLine(intruder.Id, intruder.Revision)]);

        result.Accepted.ShouldBeEmpty();
        result.StillWaiting.ShouldBe([intruder.Id]);
        intruder.Status.ShouldBe(ItemStatus.Suggested);
        goal.Status.ShouldBe(ItemStatus.Confirmed);
        ConfirmedBrief.From(session).Lines(BriefSection.Goals).ShouldNotContain(l => l.Text == "Another goal entirely.");
    }

    [Fact]
    public void A_received_line_cannot_be_edited_removed_or_replaced_while_accepted()
    {
        var session = Accepted();
        var goal = session.Confirmed(BriefSection.Goals).First();
        var requestedBy = session.Items.Single(i => i.Field == HeaderField.RequestedBy);
        var kept = session.Confirmed(BriefSection.AcceptanceCriteria).Single(c => c.Tester.KeptDespiteFlag);

        session.IsLocked(goal).ShouldBeTrue();
        Should.Throw<BriefRuleException>(() => _editor.Edit(session, goal.Id, "Something else.")).Message.ShouldBe(BriefEditor.AcceptedAsReceived);
        Should.Throw<BriefRuleException>(() => _editor.Reject(session, goal.Id)).Message.ShouldBe(BriefEditor.AcceptedAsReceived);
        Should.Throw<BriefRuleException>(() => _editor.Reject(session, requestedBy.Id));
        Should.Throw<BriefRuleException>(() => _editor.KeepDespiteFlag(session, kept.Id));
        Should.Throw<BriefRuleException>(() => _editor.Confirm(session, goal.Id, goal.Revision));
        _editor.RecordTester(session, kept.Id, kept.Revision, LensState.Passed, null);

        goal.Text.ShouldBe("Fewer parcels go back to the carrier.");
        goal.Status.ShouldBe(ItemStatus.Confirmed);
        requestedBy.Status.ShouldBe(ItemStatus.Confirmed);
        kept.Tester.State.ShouldBe(LensState.Flagged, "a verdict that came with the brief is not written over");
        session.Answers.ShouldBeEmpty("a refused edit records nothing");
    }

    [Fact]
    public void No_line_can_be_added_while_accepted_except_the_link_to_the_feature()
    {
        var session = Accepted();
        var goal = session.Confirmed(BriefSection.Goals).First();
        var count = session.Items.Count;

        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.Goals, null, "One more goal.", [session.Materials[0].Id]));
        Should.Throw<BriefRuleException>(() => _editor.AddSuggestion(session, BriefSection.Goals, null, "Instead.", [session.Materials[0].Id], replaces: goal.Id));
        Should.Throw<BriefRuleException>(() => _editor.AddByRequester(session, BriefSection.Goals, null, "My own goal."));
        Should.Throw<BriefRuleException>(() => _editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Someone else"));
        session.Items.Count.ShouldBe(count);
        session.Answers.ShouldBeEmpty();

        // Where a copy lives is the receiver's to say: it is not what the sender confirmed.
        var link = _editor.AddByRequester(session, BriefSection.Header, HeaderField.FeatureLink, "https://example.com/mine/7");
        session.Header(HeaderField.FeatureLink).ShouldBe("https://example.com/mine/7");
        session.IsLocked(link).ShouldBeFalse();
        _editor.Reject(session, link.Id);
    }

    [Fact]
    public void Confirming_a_line_that_would_put_a_received_line_aside_is_refused()
    {
        var session = Accepted();
        var goal = session.Confirmed(BriefSection.Goals).First();
        // A line no rule lets in while accepted, as an older or hand-edited file could hold it.
        session.Items.Add(new BriefItem { Id = "B99", Section = BriefSection.Goals, Text = "Instead.", SourceIds = ["M1"], Replaces = goal.Id });
        session.Items.Add(new BriefItem { Id = "B98", Section = BriefSection.Header, Field = HeaderField.RequestedBy, Text = "Someone else", SourceIds = ["M1"] });

        Should.Throw<BriefRuleException>(() => _editor.Confirm(session, "B99", 1));
        Should.Throw<BriefRuleException>(() => _editor.Confirm(session, "B98", 1));

        goal.Status.ShouldBe(ItemStatus.Confirmed);
        session.Header(HeaderField.RequestedBy).ShouldBe("Quality manager");
    }

    [Fact]
    public void A_received_brief_can_only_be_opened_on_a_feature_with_no_lines()
    {
        var sent = KvasirFileTests.Sent(new RenderedFilesTests().FullSession());
        var read = KvasirFile.TryRead(KvasirFileTests.Write(sent));

        var withLines = TestData.NewSession();
        _editor.Confirmed(withLines, BriefSection.Goals, "A goal of my own.");
        Should.Throw<BriefRuleException>(() => _editor.AddReceived(withLines, read.Brief!, read.Checksum!, ReceivedMode.Accepted));
        withLines.Received.ShouldBeNull();
        withLines.Items.ShouldHaveSingleItem();

        var twice = Accepted();
        var count = twice.Items.Count;
        Should.Throw<BriefRuleException>(() => _editor.AddReceived(twice, read.Brief!, read.Checksum!, ReceivedMode.Accepted));
        twice.Items.Count.ShouldBe(count);
    }

    [Fact]
    public void A_received_technical_note_keeps_its_label_and_is_not_a_line()
    {
        var session = Accepted();

        session.Items.ShouldNotContain(i => i.Section == BriefSection.TechnicalNotes);
        var kept = session.Received!.TechnicalNotes.ShouldNotBeNull().ShouldHaveSingleItem();
        kept.Text.ShouldBe("Touches the message provider.");
        kept.NoteIds.ShouldBe(["IN-003"]);
        session.CitesNotes.ShouldBeFalse("the sender's notes were not read here, so nothing here cites them");

        var brief = ConfirmedBrief.From(session);
        brief.TechnicalNotes.ShouldHaveSingleItem().Text.ShouldBe("Touches the message provider.");
        var markdown = BriefMarkdownRenderer.Render(brief);
        markdown.ShouldContain(Sections.Title(BriefSection.TechnicalNotes));
        markdown.ShouldContain("not confirmed by the requester or the team");
        markdown.ShouldContain("Touches the message provider. [IN-003]");
    }

    [Fact]
    public void Gone_through_again_every_received_line_is_a_suggestion_and_none_reaches_an_output()
    {
        var session = Open(KvasirFileTests.Sent(new RenderedFilesTests().FullSession()), ReceivedMode.Reviewed);
        session.PickedUpBy = PickedUpRole.Reviewer;

        session.Items.ShouldNotBeEmpty();
        session.Items.ShouldAllBe(i => i.Status == ItemStatus.Suggested && i.Origin == ItemOrigin.Import && i.ConfirmedRevision == null);
        session.Items.ShouldAllBe(i => i.Tester.State == LensState.NotRun, "the sender's Tester verdicts are not carried when the lines are checked again");
        session.Items.ShouldAllBe(i => i.SourceIds.Count == 1 && i.SourceIds[0] == session.Materials[0].Id);
        session.Items.ShouldNotContain(i => i.Section == BriefSection.TechnicalNotes);
        session.Items.ShouldNotContain(i => i.Field == HeaderField.FeatureLink, "the sender's link is not a line to check");
        session.Materials[0].Text.ShouldContain("https://example.com/features/12");
        session.Items.ShouldAllBe(i => !session.IsLocked(i));

        var brief = ConfirmedBrief.From(session);
        brief.AllTexts().ShouldBeEmpty();
        brief.Header.ShouldBeEmpty();
        brief.ChallengeLog.ShouldBeEmpty("the sender's answers to the critics are material, not this feature's log");
        brief.Hops.ShouldBeEmpty();
        brief.ConfirmationNote.ShouldBe(ConfirmedBrief.ReviewerNote);
        foreach (var output in Outputs(session))
        {
            output.ShouldNotContain("Fewer parcels go back to the carrier.");
            output.ShouldNotContain("Touches the message provider.");
            output.ShouldNotContain("Received from");
        }

        // The receiver accepts one line: it is theirs now, and it can be edited like any other.
        var goal = session.Items.First(i => i.Section == BriefSection.Goals);
        _editor.Confirm(session, goal.Id, goal.Revision);
        _editor.Edit(session, goal.Id, "Fewer parcels go back.");
        ConfirmedBrief.From(session).AllTexts().ShouldBe(["Fewer parcels go back."]);
    }

    [Fact]
    public void Going_through_an_accepted_brief_again_turns_every_received_line_into_a_suggestion_and_keeps_the_rest()
    {
        var session = Accepted();
        var link = _editor.AddByRequester(session, BriefSection.Header, HeaderField.FeatureLink, "https://example.com/mine/7");
        _clock.Advance(TimeSpan.FromDays(3));

        _editor.ReopenReceived(session, PickedUpRole.Reviewer);

        session.Received!.Mode.ShouldBe(ReceivedMode.Reviewed);
        session.Received.OpenedAt.ShouldBe(_clock.GetUtcNow());
        session.PickedUpBy.ShouldBe(PickedUpRole.Reviewer);
        session.IsAcceptedAsReceived.ShouldBeFalse();
        var sendersLink = session.Items.Single(i => i.Origin == ItemOrigin.Import && i.Field == HeaderField.FeatureLink);
        sendersLink.Status.ShouldBe(ItemStatus.Superseded, "the receiver set their own link, which is theirs to do");
        session.Items.Where(i => i.Origin == ItemOrigin.Import && i.Field != HeaderField.FeatureLink)
            .ShouldAllBe(i => i.Status == ItemStatus.Suggested && i.ConfirmedRevision == null && i.Tester.State == LensState.NotRun);
        link.Status.ShouldBe(ItemStatus.Confirmed, "what the receiver wrote themselves stays theirs");

        var brief = ConfirmedBrief.From(session);
        brief.AllTexts().ShouldBe(["https://example.com/mine/7"], "only what the receiver set themselves is left");
        brief.ChallengeLog.ShouldBeEmpty();
        brief.TechnicalNotes.ShouldBeEmpty();
        brief.ConfirmationNote.ShouldBe(ConfirmedBrief.ReviewerNote);

        Should.Throw<BriefRuleException>(() => _editor.ReopenReceived(session, PickedUpRole.Author), "it is one way");
        var goal = session.Items.First(i => i.Section == BriefSection.Goals);
        _editor.Confirm(session, goal.Id, goal.Revision);
        _editor.Edit(session, goal.Id, "Fewer parcels go back.");
    }

    [Fact]
    public void A_received_feature_is_stored_with_a_schema_an_older_Kvasir_refuses_and_every_other_feature_is_not()
    {
        // Without figures, which have a schema of their own.
        var ordinary = new RenderedFilesTests().FullSession();
        ordinary.Items.RemoveAll(i => i.Section == BriefSection.Figures);
        SessionJson.Serialize(ordinary).ShouldContain($"\"schemaVersion\": {FeatureSession.CurrentSchemaVersion}");

        var session = Accepted();
        session.Items.RemoveAll(i => i.Section == BriefSection.Figures);
        var json = SessionJson.Serialize(session);
        json.ShouldContain($"\"schemaVersion\": {FeatureSession.ReceivedSchemaVersion}");
        FeatureSession.ReceivedSchemaVersion.ShouldBeGreaterThan(FeatureSession.CurrentSchemaVersion, "a Kvasir from before received briefs must refuse the feature, not open it with the locks off");

        var again = SessionJson.Deserialize(json);
        again.IsAcceptedAsReceived.ShouldBeTrue();
        again.Items.Where(i => i.Field != HeaderField.FeatureLink).ShouldAllBe(i => again.IsLocked(i));
        again.IsLocked(again.Items.Single(i => i.Field == HeaderField.FeatureLink)).ShouldBeFalse("where a copy lives is the receiver's to change");
        again.Received!.Sender.ShouldBe("Dana Sender");
        again.Received.Checksum.ShouldBe(session.Received!.Checksum);
        again.Materials.ShouldHaveSingleItem().Kind.ShouldBe(MaterialKinds.Received);
        SessionJson.Serialize(again).ShouldBe(json);
        BriefMarkdownRenderer.Render(again).ShouldBe(BriefMarkdownRenderer.Render(session));
    }
}
