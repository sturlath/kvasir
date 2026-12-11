using FakeItEasy;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// A page Kvasir wrote can be written again. Kvasir reads it first, writes only to a page that
/// holds its own data, refuses a page that changed elsewhere until the user presses Replace, and
/// sends one request a press.
/// </summary>
public sealed class ConfluencePageUpdaterTests : IDisposable
{
    private const string Title = "Late parcel alerts";
    private const string FirstLine = "Recipients get a text when a parcel is late.";
    private const string SecondLine = "Depots get fewer calls.";
    private const string PageId = "701";

    private readonly KvasirHarness _h = new();
    private readonly List<(string PageId, string Title, string Body, int Version, string? Message)> _updates = [];
    private ConfluencePage? _page;

    public ConfluencePageUpdaterTests()
    {
        _h.ConnectConfluence();
        _h.Settings.Current.YourName = "Dana Requester";
        _h.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            _page = ConfluenceCalls.Page(PageId, call.GetArgument<string>(3)!, call.GetArgument<string>(4)!);
            return Task.FromResult(_page);
        });
        _h.Confluence.GetPageCalls().ReturnsLazily(() => Task.FromResult(_page));
        _h.Confluence.UpdatePageCalls().ReturnsLazily(call =>
        {
            var sent = (call.GetArgument<string>(1)!, call.GetArgument<string>(2)!, call.GetArgument<string>(3)!, call.GetArgument<int>(4), call.GetArgument<string?>(5));
            _updates.Add(sent);
            _page = ConfluenceCalls.Page(sent.Item1, sent.Item2, sent.Item3, sent.Item4);
            return Task.FromResult(_page);
        });
    }

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A feature with one accepted line and the page that was created from it.</summary>
    private async Task<FeatureSession> FeatureWithPageAsync()
    {
        var session = await _h.NewFeatureAsync(Title, s => _h.Confirm(s, BriefSection.Goals, FirstLine));
        (await _h.Publisher.PublishAsync(session, Ct)).Url.ShouldNotBeNull();
        return session;
    }

    private SentBrief OnPage() => KvasirFile.TryReadBlock(_page!.StorageBody).Brief.ShouldNotBeNull();

    [Fact]
    public async Task A_created_page_holds_its_history_and_the_brief_as_data()
    {
        var session = await FeatureWithPageAsync();

        var body = _page!.StorageBody.ShouldNotBeNull();
        body.ShouldContain("<h2>Updates</h2>");
        body.ShouldContain("First version.");
        body.ShouldContain("Dana Requester");
        var data = OnPage();
        data.PageVersion.ShouldBe(1);
        data.Lines(BriefSection.Goals).ShouldHaveSingleItem().Text.ShouldBe(FirstLine);
        var attempt = session.PublishAttempts.ShouldHaveSingleItem();
        attempt.Kind.ShouldBeNull();
        attempt.PageVersion.ShouldBe(1);
        SessionJson.Serialize(session).ShouldContain($"\"schemaVersion\": {FeatureSession.CurrentSchemaVersion}");
        OwnPage.Of(session).ShouldBe(new OwnPage("acme", PageId, 1, ConfluenceCalls.PageUrl(PageId).ToString(), Title));
    }

    [Fact]
    public async Task Without_a_name_the_history_says_who_is_signed_in()
    {
        _h.Settings.Current.YourName = null;

        await FeatureWithPageAsync();

        OnPage().Sender.ShouldBe(LocalUserContext.User.DisplayName);
    }

    [Fact]
    public async Task Looking_reads_the_page_and_says_what_an_update_would_write()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);

        var look = (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull();

        look.Problem.ShouldBeNull();
        look.Elsewhere.ShouldBeNull();
        look.NothingToWrite.ShouldBeFalse();
        look.Changes.ShouldBe([$"Added under “Scope: Goals”: {SecondLine}"]);
        _updates.ShouldBeEmpty();
        session.PublishAttempts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_feature_with_no_page_has_nothing_to_look_at_or_update()
    {
        var session = await _h.NewFeatureAsync(Title, s => _h.Confirm(s, BriefSection.Goals, FirstLine));

        (await _h.Updater.LookAsync(session, Ct)).ShouldBeNull();
        (await _h.Updater.UpdateAsync(session, replace: true, Ct)).Url.ShouldBeNull();
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task An_update_is_one_request_that_adds_a_row_of_history_and_keeps_the_pages_title_and_marker()
    {
        var session = await FeatureWithPageAsync();
        var marker = ConfluencePageRenderer.MarkerId(_page!.StorageBody).ShouldNotBeNull();
        _page = _page with { Title = "Renamed in Confluence" };
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        _h.Settings.Current.YourName = "Robin Developer";
        _h.Clock.Advance(TimeSpan.FromDays(2));

        var result = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        result.Problem.ShouldBeNull();
        result.Url.ShouldBe(ConfluenceCalls.PageUrl(PageId).ToString());
        var sent = _updates.ShouldHaveSingleItem();
        sent.PageId.ShouldBe(PageId);
        sent.Title.ShouldBe("Renamed in Confluence");
        sent.Version.ShouldBe(2);
        sent.Message.ShouldBe("Kvasir: 1 added.");
        ConfluencePageRenderer.MarkerId(sent.Body).ShouldBe(marker);
        sent.Body.ShouldContain($"<li>Added under “Scope: Goals”: {SecondLine}</li>");
        sent.Body.IndexOf("Robin Developer", StringComparison.Ordinal).ShouldBeLessThan(sent.Body.IndexOf("Dana Requester", StringComparison.Ordinal));
        var data = OnPage();
        data.PageVersion.ShouldBe(2);
        data.Updates.ShouldNotBeNull().Select(u => (u.By, u.First)).ShouldBe([("Robin Developer", false), ("Dana Requester", true)]);

        var attempt = session.PublishAttempts[^1];
        attempt.IsUpdate.ShouldBeTrue();
        attempt.State.ShouldBe(PublishState.Succeeded);
        attempt.PageVersion.ShouldBe(2);
        attempt.Title.ShouldBe("Renamed in Confluence");
        var stored = await File.ReadAllTextAsync(Path.Combine(_h.FeaturesFolder, session.Slug, "session.json"), Ct);
        stored.ShouldContain($"\"schemaVersion\": {FeatureSession.PageUpdateSchemaVersion}");
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task The_attempt_is_saved_before_the_update_is_sent()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        PublishState? stateWhenSent = null;
        _h.Confluence.UpdatePageCalls().ReturnsLazily(async call =>
        {
            var stored = await _h.Store.LoadAsync(session.Slug, Ct);
            stateWhenSent = stored!.PublishAttempts[^1].IsUpdate ? stored.PublishAttempts[^1].State : null;
            return ConfluenceCalls.Page(PageId, Title, call.GetArgument<string>(3)!, 2);
        });

        await _h.Updater.UpdateAsync(session, replace: false, Ct);

        stateWhenSent.ShouldBe(PublishState.Started);
    }

    [Fact]
    public async Task With_nothing_changed_nothing_is_sent()
    {
        var session = await FeatureWithPageAsync();

        var look = (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull();
        var result = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        look.NothingToWrite.ShouldBeTrue();
        result.Problem.ShouldBe(ConfluencePageUpdater.NothingChanged);
        result.Url.ShouldNotBeNull();
        _updates.ShouldBeEmpty();
        session.PublishAttempts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_change_only_in_what_goes_with_a_line_still_counts_as_a_change()
    {
        var session = await FeatureWithPageAsync();
        session.Items.Single(i => i.Text == FirstLine).WhoMightKnow = "The depot lead";

        var look = (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull();

        look.NothingToWrite.ShouldBeFalse();
        look.Changes.ShouldHaveSingleItem().ShouldStartWith("Changed under “Scope: Goals”, in what goes with the line");
    }

    [Fact]
    public async Task A_page_changed_in_Confluence_is_refused_until_the_user_presses_Replace()
    {
        var session = await FeatureWithPageAsync();
        _page = _page! with { Version = 2, StorageBody = _page.StorageBody!.Replace(FirstLine, FirstLine + " Typed by hand.", StringComparison.Ordinal) };
        _h.Confirm(session, BriefSection.Goals, SecondLine);

        var look = (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull();
        var refused = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        look.Elsewhere.ShouldBe(ConfluencePageUpdater.EditedNote);
        refused.Url.ShouldBeNull();
        refused.Problem.ShouldNotBeNull().ShouldStartWith(ConfluencePageUpdater.EditedNote);
        _updates.ShouldBeEmpty();
        session.PublishAttempts.Count.ShouldBe(1);

        var replaced = await _h.Updater.UpdateAsync(session, replace: true, Ct);

        replaced.Problem.ShouldBeNull();
        var sent = _updates.ShouldHaveSingleItem();
        sent.Version.ShouldBe(3);
        sent.Body.ShouldNotContain("Typed by hand.");
        OnPage().Updates.ShouldNotBeNull()[0].Replaced.ShouldBeTrue();
    }

    [Fact]
    public async Task A_page_updated_from_another_feature_is_refused_and_then_compared_by_text()
    {
        var session = await FeatureWithPageAsync();
        var other = await _h.NewFeatureAsync("The same brief elsewhere", s =>
        {
            _h.Confirm(s, BriefSection.Goals, FirstLine);
            _h.Confirm(s, BriefSection.Goals, "Recipients can choose another day.");
        });
        var theirs = SentBrief.From(Kvasir.Core.Brief.ConfirmedBrief.From(other), new SendStamp("Robin Developer", _h.Clock.GetUtcNow(), other.Id, other.Revision));
        theirs.PageVersion = 2;
        theirs.Updates = BriefChanges.History(OnPage(), theirs, _h.Clock.GetUtcNow(), "Robin Developer");
        KvasirFile.TryWriteBlock(theirs, out var block, out _).ShouldBeTrue();
        _page = _page! with { Version = 2, StorageBody = ConfluencePageRenderer.Render(Kvasir.Core.Brief.ConfirmedBrief.From(other), "b2", theirs.Updates, block) };
        var mine = _h.Confirm(session, BriefSection.Goals, SecondLine);
        mine.Id.ShouldBe(other.Items[^1].Id, "the two features gave their new lines the same id");

        var look = (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull();
        var refused = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        look.Elsewhere.ShouldBe(ConfluencePageUpdater.ForkedNote);
        look.Changes.Where(c => !c.Contains("“Title”", StringComparison.Ordinal)).ShouldBe([$"Added under “Scope: Goals”: {SecondLine}", "Removed from “Scope: Goals”: Recipients can choose another day."]);
        refused.Problem.ShouldNotBeNull().ShouldStartWith(ConfluencePageUpdater.ForkedNote);
        _updates.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("<p>A page someone made by hand.</p>", ConfluencePageUpdater.NoData)]
    [InlineData("<p>KVASIR-BRIEF-BEGIN v3 AAAA KVASIR-BRIEF-END</p>", ConfluencePageUpdater.DamagedData)]
    public async Task A_page_Kvasir_can_not_read_its_data_from_is_never_overwritten(string body, string problem)
    {
        var session = await FeatureWithPageAsync();
        _page = _page! with { StorageBody = body };
        _h.Confirm(session, BriefSection.Goals, SecondLine);

        (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull().Problem.ShouldBe(problem);
        (await _h.Updater.UpdateAsync(session, replace: false, Ct)).Problem.ShouldBe(problem);
        (await _h.Updater.UpdateAsync(session, replace: true, Ct)).Problem.ShouldBe(problem);
        _updates.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("trashed")]
    [InlineData("draft")]
    [InlineData(null)]
    public async Task A_page_in_the_bin_or_a_draft_is_never_written_to(string? status)
    {
        var session = await FeatureWithPageAsync();
        _page = _page! with { Status = status };
        _h.Confirm(session, BriefSection.Goals, SecondLine);

        (await _h.Updater.UpdateAsync(session, replace: true, Ct)).Problem.ShouldBe(ConfluencePageUpdater.NotCurrent);
        _updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_page_that_is_gone_says_so_and_nothing_is_sent()
    {
        var session = await FeatureWithPageAsync();
        _page = null;

        (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull().Problem.ShouldBe(ConfluencePageUpdater.Gone);
        (await _h.Updater.UpdateAsync(session, replace: true, Ct)).Problem.ShouldBe(ConfluencePageUpdater.Gone);
        _updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_page_on_one_site_is_never_read_or_written_on_another()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        _h.Settings.Current.Set(ConfluenceSettings.SiteKey, "other");
        Fake.ClearRecordedCalls(_h.Confluence);

        var result = await _h.Updater.UpdateAsync(session, replace: true, Ct);

        result.Url.ShouldBeNull();
        result.Problem.ShouldNotBeNull().ShouldContain("“acme”");
        result.Problem.ShouldContain("“other”");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Without_a_token_nothing_is_read_or_sent()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        TestSecrets.Set(_h.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null));
        Fake.ClearRecordedCalls(_h.Confluence);

        var result = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        result.Url.ShouldBeNull();
        result.Problem.ShouldNotBeNull().ShouldContain("Settings");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task No_clear_answer_is_settled_by_reading_the_page_and_the_update_is_not_sent_again()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        string? sentBody = null;
        _h.Confluence.UpdatePageCalls().ReturnsLazily(call =>
        {
            sentBody = call.GetArgument<string>(3);
            return Task.FromException<ConfluencePage>(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        });

        var first = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        first.Pending.ShouldBeTrue();
        session.PublishAttempts[^1].State.ShouldBe(PublishState.Started);
        ConfluencePublisher.HasOpenAttempt(session).ShouldBeTrue();
        (await _h.Publisher.PublishAsync(session, Ct)).Problem.ShouldBe(ConfluencePublisher.OpenUpdate);
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();

        // The update did land: the page holds what was sent.
        _page = ConfluenceCalls.Page(PageId, Title, sentBody, 2);
        var second = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        second.Url.ShouldNotBeNull();
        second.Problem.ShouldBeNull();
        session.PublishAttempts[^1].State.ShouldBe(PublishState.Succeeded);
        _h.Confluence.UpdatePageCalls().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task No_clear_answer_and_a_page_that_did_not_change_means_the_update_is_sent_once_more()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        _h.Confluence.UpdatePageCalls().Throws(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true }).Once()
            .Then.ReturnsLazily(call => Task.FromResult(ConfluenceCalls.Page(PageId, Title, call.GetArgument<string>(3)!, 2)));

        (await _h.Updater.UpdateAsync(session, replace: false, Ct)).Pending.ShouldBeTrue();
        var second = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        second.Url.ShouldNotBeNull();
        session.PublishAttempts.Select(a => (a.IsUpdate, a.State)).ShouldBe([(false, PublishState.Succeeded), (true, PublishState.Failed), (true, PublishState.Succeeded)]);
        _h.Confluence.UpdatePageCalls().MustHaveHappenedTwiceExactly();
    }

    [Fact]
    public async Task A_page_that_changed_while_Kvasir_was_writing_is_not_written_and_not_tried_again()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        _h.Confluence.UpdatePageCalls().Throws(new IntegrationException(IntegrationFailure.Conflict, "Confluence refused the page.") { Status = 409 });

        var result = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        result.Url.ShouldBeNull();
        result.Pending.ShouldBeFalse();
        result.Problem.ShouldNotBeNull().ShouldStartWith("The page changed while Kvasir was writing");
        session.PublishAttempts[^1].State.ShouldBe(PublishState.Failed);
        _h.Confluence.UpdatePageCalls().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task While_a_new_page_is_still_being_looked_for_no_update_is_sent()
    {
        var session = await _h.NewFeatureAsync(Title, s => _h.Confirm(s, BriefSection.Goals, FirstLine));
        _h.Confluence.SearchCalls().Returns([]);
        _h.Confluence.CreatePageCalls().Throws(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        (await _h.Publisher.PublishAsync(session, Ct)).Pending.ShouldBeTrue();

        var result = await _h.Updater.UpdateAsync(session, replace: true, Ct);

        result.Problem.ShouldBe(ConfluencePageUpdater.OpenCreate);
        result.Pending.ShouldBeTrue();
        _h.Confluence.UpdatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task A_developer_picks_the_page_up_adds_a_plan_and_updates_the_same_page()
    {
        await FeatureWithPageAsync();
        var read = await new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection).ReadAsync(ConfluenceCalls.PageUrl(PageId).ToString(), Ct);
        var offer = read.Offer.ShouldNotBeNull();
        offer.OnlyReview.ShouldBeFalse();
        var importer = new ReceivedImporter(_h.Store, _h.Starter, _h.Editor, _h.Clock);

        var picked = await importer.OpenAsync(new ReceiveChoice(offer.Brief, offer.Checksum, ReceivedMode.Accepted, null, null, offer), Ct);

        picked.ImportedFrom.ShouldBe($"the page “{Title}” from Confluence, written with Kvasir by Dana Requester");
        picked.IsAcceptedAsReceived.ShouldBeTrue();
        picked.Materials.ShouldNotContain(m => m.Kind == MaterialKinds.Imported, "a page nobody changed by hand brings no text of its own");
        OwnPage.Of(picked).ShouldBe(new OwnPage("acme", PageId, 1, ConfluenceCalls.PageUrl(PageId).ToString(), Title));
        picked.Items.Single(i => i.Text == FirstLine).Id.ShouldBe(OnPage().Lines(BriefSection.Goals)[0].Key);

        _h.Editor.AddByRequester(picked, BriefSection.PlanApproach, null, "Read the carrier's feed every five minutes.");
        _h.Settings.Current.YourName = "Robin Developer";
        var result = await _h.Updater.UpdateAsync(picked, replace: false, Ct);

        result.Problem.ShouldBeNull();
        var sent = _updates.ShouldHaveSingleItem();
        sent.PageId.ShouldBe(PageId);
        sent.Version.ShouldBe(2);
        sent.Body.ShouldContain("<li>Read the carrier's feed every five minutes.</li>");
        OnPage().HasPlan.ShouldBeTrue();
        OwnPage.Of(picked)!.Version.ShouldBe(2);

        // Someone then changes the page by hand. Its data holds a plan, so none of its text is taken along.
        _page = _page! with { Version = 3 };
        var edited = (await new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection).ReadAsync(ConfluenceCalls.PageUrl(PageId).ToString(), Ct)).Offer.ShouldNotBeNull();
        edited.OnlyReview.ShouldBeTrue();
        edited.Texts.ShouldBeNull();
        edited.Note.ShouldBe(ConfluenceImport.EditedNote + ConfluenceImport.EditedWithPlan);
        await Should.ThrowAsync<Kvasir.Core.Brief.BriefRuleException>(() => importer.OpenAsync(new ReceiveChoice(edited.Brief, edited.Checksum, ReceivedMode.Accepted, null, null, edited), Ct));
    }

    [Fact]
    public async Task A_page_changed_by_hand_is_only_gone_through_again_and_its_text_above_the_history_comes_along_as_material()
    {
        await FeatureWithPageAsync();
        _page = _page! with { Version = 2, StorageBody = _page.StorageBody!.Replace(FirstLine, FirstLine + " Typed by hand.", StringComparison.Ordinal) };

        var offer = (await new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection).ReadAsync(ConfluenceCalls.PageUrl(PageId).ToString(), Ct)).Offer.ShouldNotBeNull();

        offer.OnlyReview.ShouldBeTrue();
        offer.Note.ShouldBe(ConfluenceImport.EditedNote + ConfluenceImport.EditedWithText);
        var text = offer.Texts.ShouldNotBeNull().ShouldHaveSingleItem().Text.ShouldNotBeNull();
        text.ShouldContain("Typed by hand.");
        text.ShouldNotContain("First version.");
        text.ShouldNotContain(KvasirFile.BeginMark);

        var picked = await new ReceivedImporter(_h.Store, _h.Starter, _h.Editor, _h.Clock)
            .OpenAsync(new ReceiveChoice(offer.Brief, offer.Checksum, ReceivedMode.Reviewed, PickedUpRole.Reviewer, [], offer), Ct);

        picked.Items.Where(i => i.Section == BriefSection.Goals).ShouldAllBe(i => i.Status == ItemStatus.Suggested);
        var material = picked.Materials.Where(m => m.Kind == MaterialKinds.Imported).ShouldHaveSingleItem();
        material.IsPlan.ShouldBeFalse();
        material.Text.ShouldContain("Typed by hand.");
        OwnPage.Of(picked)!.Version.ShouldBe(2);
    }

    [Fact]
    public async Task A_page_whose_data_is_damaged_is_refused_and_none_of_its_text_is_taken()
    {
        await FeatureWithPageAsync();
        var body = _page!.StorageBody!;
        var at = body.IndexOf(KvasirFile.BeginMark, StringComparison.Ordinal) + KvasirFile.BeginMark.Length + 12;
        _page = _page with { StorageBody = body[..at] + (body[at] == 'A' ? 'B' : 'A') + body[(at + 1)..] };

        var read = await new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection).ReadAsync(ConfluenceCalls.PageUrl(PageId).ToString(), Ct);

        read.Offer.ShouldBeNull();
        read.Idea.ShouldBeNull();
        read.Problem.ShouldBe(ConfluenceImport.DamagedData);
    }

    [Fact]
    public async Task A_page_Kvasir_wrote_that_lost_its_data_gives_the_brief_as_text_and_never_the_developers_part()
    {
        var session = await FeatureWithPageAsync();
        var offer = (await new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection).ReadAsync(ConfluenceCalls.PageUrl(PageId).ToString(), Ct)).Offer.ShouldNotBeNull();
        var picked = await new ReceivedImporter(_h.Store, _h.Starter, _h.Editor, _h.Clock)
            .OpenAsync(new ReceiveChoice(offer.Brief, offer.Checksum, ReceivedMode.Accepted, null, null, offer), Ct);
        _h.Editor.AddByRequester(picked, BriefSection.PlanApproach, null, "PLAN-LINE Read the carrier's feed every five minutes.");
        (await _h.Updater.UpdateAsync(picked, replace: false, Ct)).Problem.ShouldBeNull();
        _page!.StorageBody.ShouldNotBeNull().ShouldContain("PLAN-LINE");

        // Someone removes the folded data part by hand.
        var body = _page.StorageBody!;
        _page = _page with { Version = 3, StorageBody = body[..body.IndexOf(ConfluencePageRenderer.DataPart("QUJD")[..40], StringComparison.Ordinal)] };

        var read = await new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection).ReadAsync(ConfluenceCalls.PageUrl(PageId).ToString(), Ct);

        read.Offer.ShouldBeNull();
        var text = read.Idea.ShouldNotBeNull().Texts.ShouldHaveSingleItem().Text.ShouldNotBeNull();
        text.ShouldContain(FirstLine);
        text.ShouldNotContain("PLAN-LINE");
        text.ShouldNotContain("First version.");
        session.Slug.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_update_with_no_clear_answer_is_settled_even_when_the_page_is_gone_since()
    {
        var session = await FeatureWithPageAsync();
        _h.Confirm(session, BriefSection.Goals, SecondLine);
        _h.Confluence.UpdatePageCalls().Throws(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        (await _h.Updater.UpdateAsync(session, replace: false, Ct)).Pending.ShouldBeTrue();
        _page = null;

        (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull().Problem.ShouldBe(ConfluencePageUpdater.Gone);
        var settled = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        settled.Problem.ShouldBe(ConfluencePageUpdater.Gone);
        settled.Pending.ShouldBeFalse();
        ConfluencePublisher.HasOpenAttempt(session).ShouldBeFalse("the next press may create another page");
    }

    // ---- Drawings on the page

    private const string DrawingTitle = "What happens when a parcel is late";

    private readonly List<(string PageId, ConfluenceAttachment File)> _attached = [];

    private void RecordAttachments(Func<int, Exception?>? fail = null)
    {
        var calls = 0;
        A.CallTo(() => _h.Confluence.AttachAsync(A<ConfluenceCredential>._, A<string>._, A<ConfluenceAttachment>._, A<CancellationToken>._))
            .ReturnsLazily(call =>
            {
                if (fail?.Invoke(++calls) is { } error)
                {
                    return Task.FromException(error);
                }

                _attached.Add((call.GetArgument<string>(1)!, call.GetArgument<ConfluenceAttachment>(2)!));
                return Task.CompletedTask;
            });
    }

    private Drawing AddDrawing(FeatureSession session, string title = DrawingTitle)
    {
        var line = session.Items.First(i => i.Section == BriefSection.Goals && i.Status == ItemStatus.Confirmed);
        var drawing = _h.Editor.AddDrawingSuggestion(session, DrawingKind.Flow, title, BriefSection.Goals, Components.DrawingsTests.Flow(), [line.Id]);
        _h.Editor.ConfirmDrawing(session, drawing.Id);
        return drawing;
    }

    [Fact]
    public async Task A_new_page_gets_its_drawing_as_a_file_after_the_page_exists()
    {
        RecordAttachments();
        var session = await _h.NewFeatureAsync(Title, s =>
        {
            _h.Confirm(s, BriefSection.Goals, FirstLine);
            AddDrawing(s);
        });

        var result = await _h.Publisher.PublishAsync(session, Ct);

        result.Url.ShouldNotBeNull();
        result.Problem.ShouldBeNull();
        var (pageId, file) = _attached.ShouldHaveSingleItem();
        pageId.ShouldBe(PageId);
        file.MediaType.ShouldBe("image/svg+xml");
        file.FileName.ShouldBe(Kvasir.Core.Publish.Drawings.SvgDrawing.AttachmentName(session.Drawings![0]));
        System.Text.Encoding.UTF8.GetString(file.Content.Span).ShouldBe(Kvasir.Core.Publish.Drawings.SvgDrawing.Render(session.Drawings[0]));
        _page!.StorageBody.ShouldNotBeNull().ShouldContain($"<ri:attachment ri:filename=\"{file.FileName}\" />");
        OnPage().Drawings.ShouldNotBeNull().ShouldHaveSingleItem().Title.ShouldBe(DrawingTitle);
        ConfluencePictures.Missing(session).ShouldBeEmpty();
        ConfluencePictures.Missing(await _h.StoredAsync(session.Slug)).ShouldBeEmpty("what is on the page is kept with the feature");
        (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull().NothingToWrite.ShouldBeTrue();
    }

    [Fact]
    public async Task An_update_sends_a_new_drawing_before_the_page_and_never_one_the_page_has()
    {
        // How many times the page had been written when each file was sent.
        var pageWrites = new List<int>();
        RecordAttachments(_ => { pageWrites.Add(_updates.Count); return null; });
        var session = await _h.NewFeatureAsync(Title, s =>
        {
            _h.Confirm(s, BriefSection.Goals, FirstLine);
            AddDrawing(s);
        });
        (await _h.Publisher.PublishAsync(session, Ct)).Url.ShouldNotBeNull();
        pageWrites.Clear();
        AddDrawing(session, "Who is told");

        var look = (await _h.Updater.LookAsync(session, Ct)).ShouldNotBeNull();
        var result = await _h.Updater.UpdateAsync(session, replace: false, Ct);

        look.Changes.ShouldBe(["Added under “Drawings”: Who is told"]);
        result.Problem.ShouldBeNull();
        pageWrites.ShouldBe([0], "the file went first");
        _updates.Count.ShouldBe(1);
        _attached.Count.ShouldBe(2, "the first drawing is on the page already and is not sent again");
        _attached[1].File.FileName.ShouldStartWith("kvasir-D2-");
        _page!.StorageBody.ShouldNotBeNull().ShouldContain(_attached[0].File.FileName);
        _page.StorageBody.ShouldContain(_attached[1].File.FileName);
    }

    [Fact]
    public async Task A_drawing_that_does_not_land_leaves_the_page_and_is_sent_only_on_the_users_press()
    {
        RecordAttachments(n => n == 1 ? new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true } : null);
        var session = await _h.NewFeatureAsync(Title, s =>
        {
            _h.Confirm(s, BriefSection.Goals, FirstLine);
            AddDrawing(s);
            AddDrawing(s, "Who is told");
        });

        var created = await _h.Publisher.PublishAsync(session, Ct);

        created.Url.ShouldNotBeNull("the page stands");
        created.Problem.ShouldNotBeNull().ShouldStartWith("2 drawings are not on the page yet: Confluence took too long to answer.");
        _attached.ShouldBeEmpty("the first was not tried again, and the second was not tried");
        A.CallTo(() => _h.Confluence.AttachAsync(A<ConfluenceCredential>._, A<string>._, A<ConfluenceAttachment>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        ConfluencePictures.Missing(session).Select(m => m.Drawing.Title).ShouldBe([DrawingTitle, "Who is told"]);
        (await _h.Updater.UpdateAsync(session, replace: false, Ct)).Problem.ShouldBe(ConfluencePageUpdater.NothingChanged, "an update has nothing to write, and sends no file by itself");
        _attached.ShouldBeEmpty();

        var attached = await _h.Pictures.AttachAsync(session, Ct);

        attached.Url.ShouldNotBeNull();
        attached.Problem.ShouldBe(ConfluencePictures.Attached);
        _attached.Select(a => a.File.Comment).ShouldBe([DrawingTitle, "Who is told"]);
        ConfluencePictures.Missing(await _h.StoredAsync(session.Slug)).ShouldBeEmpty();
        _h.Confluence.UpdatePageCalls().MustNotHaveHappened();
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_file_goes_only_to_the_features_own_page_while_it_holds_Kvasirs_data()
    {
        RecordAttachments(n => n == 1 ? new IntegrationException(IntegrationFailure.Failed, "Confluence refused the file.") : null);
        var session = await _h.NewFeatureAsync(Title, s =>
        {
            _h.Confirm(s, BriefSection.Goals, FirstLine);
            AddDrawing(s);
        });
        (await _h.Pictures.AttachAsync(session, Ct)).Problem.ShouldNotBeNull().ShouldContain("no page of its own");
        (await _h.Publisher.PublishAsync(session, Ct)).Problem.ShouldNotBeNull().ShouldStartWith("1 drawing is not on the page yet: Confluence refused the file.");
        var whole = _page!;

        _page = whole with { StorageBody = "<p>Someone wrote something else here.</p>" };
        (await _h.Pictures.AttachAsync(session, Ct)).Problem.ShouldBe(ConfluencePageUpdater.NoData);
        _page = whole with { Status = "trashed" };
        (await _h.Pictures.AttachAsync(session, Ct)).Problem.ShouldBe(ConfluencePageUpdater.NotCurrent);
        _page = null;
        (await _h.Pictures.AttachAsync(session, Ct)).Problem.ShouldBe(ConfluencePageUpdater.Gone);
        _page = whole;
        _h.Settings.Current.Set(ConfluenceSettings.SiteKey, "other");
        (await _h.Pictures.AttachAsync(session, Ct)).Problem.ShouldNotBeNull().ShouldContain("“acme”");

        _attached.ShouldBeEmpty();
        A.CallTo(() => _h.Confluence.AttachAsync(A<ConfluenceCredential>._, A<string>._, A<ConfluenceAttachment>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_page_with_a_drawing_is_picked_up_with_it_and_the_receivers_page_update_keeps_it()
    {
        RecordAttachments();
        var session = await _h.NewFeatureAsync(Title, s =>
        {
            _h.Confirm(s, BriefSection.Goals, FirstLine);
            AddDrawing(s);
        });
        (await _h.Publisher.PublishAsync(session, Ct)).Url.ShouldNotBeNull();
        var offer = (await new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection).ReadAsync(ConfluenceCalls.PageUrl(PageId).ToString(), Ct)).Offer.ShouldNotBeNull();

        var picked = await new ReceivedImporter(_h.Store, _h.Starter, _h.Editor, _h.Clock)
            .OpenAsync(new ReceiveChoice(offer.Brief, offer.Checksum, ReceivedMode.Accepted, null, null, offer), Ct);

        var drawing = Kvasir.Core.Brief.ConfirmedBrief.From(picked).Drawings.ShouldHaveSingleItem();
        drawing.Drawing.Received.ShouldBeTrue();
        drawing.Caption.ShouldEndWith("It came with the brief.");

        _h.Editor.AddByRequester(picked, BriefSection.PlanApproach, null, "Read the carrier's feed every five minutes.");
        (await _h.Updater.UpdateAsync(picked, replace: false, Ct)).Problem.ShouldBeNull();

        _attached.Count.ShouldBe(2, "this feature has not sent the file itself, so it sends it once: the same name, so nothing changes");
        _attached[1].File.FileName.ShouldBe(_attached[0].File.FileName);
        _page!.StorageBody.ShouldNotBeNull().ShouldContain(_attached[0].File.FileName);
    }
}
