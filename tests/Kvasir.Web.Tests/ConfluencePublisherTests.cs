using FakeItEasy;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Storage;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Kvasir.Web.Tests;

public sealed class ConfluencePublisherTests : IDisposable
{
    private const string Title = "Piece data in registration";
    private const string ConfirmedText = "Operators see the weight from the scale on screen.";
    private const string SuggestedText = "SUGGESTED-ONLY the weight is also printed on the label.";
    private const string RejectedText = "REJECTED-LINE the scale is replaced.";

    private static readonly IReadOnlyList<ConfluencePageRef> Nothing = [];

    private readonly FlakyFeatureStore _store;
    private readonly KvasirHarness _h;

    public ConfluencePublisherTests()
    {
        FlakyFeatureStore? store = null;
        _h = new KvasirHarness(inner => store = new FlakyFeatureStore(inner));
        _store = store!;
        _h.ConnectConfluence();
        _h.Confluence.SearchCalls().Returns(Nothing);
        _h.Confluence.GetPageCalls().Returns((ConfluencePage?)null);
    }

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IntegrationException NoClearAnswer() =>
        new(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true };

    /// <summary>A feature with one accepted line, one line still suggested and one rejected.</summary>
    private Task<FeatureSession> FeatureAsync() => _h.NewFeatureAsync(Title, session =>
    {
        _h.Confirm(session, BriefSection.Goals, ConfirmedText);
        _h.Suggest(session, BriefSection.Goals, SuggestedText);
        var rejected = _h.Suggest(session, BriefSection.NonGoals, RejectedText);
        _h.Editor.Reject(session, rejected.Id);
    });

    private Task<PublishResult> PressAsync(FeatureSession session) => _h.Publisher.PublishAsync(session, Ct);

    /// <summary>Confluence creates every page it is asked for; the list holds what was sent.</summary>
    private List<(string SpaceId, string ParentId, string Title, string Body)> ConfluenceCreatesPages(Func<Task>? whenCalled = null)
    {
        var sent = new List<(string SpaceId, string ParentId, string Title, string Body)>();
        _h.Confluence.CreatePageCalls().ReturnsLazily(async call =>
        {
            var request = (call.GetArgument<string>(1)!, call.GetArgument<string>(2)!, call.GetArgument<string>(3)!, call.GetArgument<string>(4)!);
            sent.Add(request);
            if (whenCalled is not null)
            {
                await whenCalled();
            }

            return ConfluenceCalls.Page($"70{sent.Count}", request.Item3, request.Item4);
        });
        return sent;
    }

    private void SearchFinds(string pageId, string storageBody)
    {
        _h.Confluence.SearchCalls().Returns([new ConfluencePageRef(pageId, Title)]);
        A.CallTo(() => _h.Confluence.GetPageAsync(A<ConfluenceCredential>._, pageId, A<CancellationToken>._))
            .Returns(ConfluenceCalls.Page(pageId, Title, storageBody));
    }

    // ---- The happy path

    [Fact]
    public async Task The_attempt_is_saved_before_anything_is_sent_to_Confluence()
    {
        var session = await FeatureAsync();
        FeatureSession? onDiskWhenSent = null;
        var sent = ConfluenceCreatesPages(async () => onDiskWhenSent = await _h.StoredAsync(session.Slug));

        await PressAsync(session);

        var saved = onDiskWhenSent.ShouldNotBeNull().PublishAttempts.Single();
        saved.State.ShouldBe(PublishState.Started);
        saved.PageId.ShouldBeNull();
        saved.Body.ShouldContain(ConfluencePageRenderer.Marker(saved.Id));
        saved.Body.ShouldBe(sent.Single().Body, "the page text that was saved is the page text that was sent");
        saved.Title.ShouldBe(Title);
        saved.ParentId.ShouldBe(KvasirHarness.ParentId);
        saved.SpaceId.ShouldBe(KvasirHarness.SpaceId);
        saved.StartedAt.ShouldBe(KvasirHarness.Start);
    }

    [Fact]
    public async Task One_press_creates_one_page_under_the_Planning_folder_and_records_it()
    {
        var session = await FeatureAsync();
        var sent = ConfluenceCreatesPages();

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeTrue();
        result.Url.ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        result.Problem.ShouldBeNull();
        result.Pending.ShouldBeFalse();
        result.HoldsEarlierText.ShouldBeFalse();

        var request = sent.Single();
        request.SpaceId.ShouldBe(KvasirHarness.SpaceId);
        request.ParentId.ShouldBe(KvasirHarness.ParentId);
        request.Title.ShouldBe(Title);
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        A.CallTo(() => _h.Confluence.CreatePageAsync(
                new ConfluenceCredential("acme", "requester@example.com", KvasirHarness.ConfluenceToken),
                A<string>._, A<string>._, A<string>._, A<string>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();

        var stored = await _h.StoredAsync(session.Slug);
        stored.Stage.ShouldBe(Stage.Ready);
        var attempt = stored.PublishAttempts.Single();
        attempt.State.ShouldBe(PublishState.Succeeded);
        attempt.PageId.ShouldBe("701");
        attempt.PageUrl.ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        attempt.Error.ShouldBeNull();
        stored.Published.ShouldNotBeNull().Id.ShouldBe(attempt.Id);
    }

    [Fact]
    public async Task The_page_gets_the_attempts_label()
    {
        var session = await FeatureAsync();
        ConfluenceCreatesPages();

        await PressAsync(session);

        var attempt = session.PublishAttempts.Single();
        A.CallTo(() => _h.Confluence.AddLabelAsync(A<ConfluenceCredential>._, "701", ConfluencePublisher.Label(attempt.Id), A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_label_that_cannot_be_added_does_not_fail_the_publish()
    {
        var session = await FeatureAsync();
        ConfluenceCreatesPages();
        _h.Confluence.AddLabelCalls().ThrowsAsync(new IntegrationException(IntegrationFailure.Forbidden, "You are not allowed to label pages."));

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeTrue();
        result.Problem.ShouldBeNull();
        (await _h.StoredAsync(session.Slug)).PublishAttempts.Single().State.ShouldBe(PublishState.Succeeded);
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task The_page_holds_accepted_lines_only()
    {
        var session = await FeatureAsync();
        var sent = ConfluenceCreatesPages();

        await PressAsync(session);

        var body = sent.Single().Body;
        body.ShouldContain(ConfirmedText);
        body.ShouldNotContain("SUGGESTED-ONLY");
        body.ShouldNotContain("REJECTED-LINE");
        sent.Single().Title.ShouldNotContain("SUGGESTED-ONLY");
        (await _h.StoredAsync(session.Slug)).PublishAttempts.Single().Body.ShouldNotContain("SUGGESTED-ONLY");
    }

    [Fact]
    public async Task Looking_at_where_the_page_would_go_creates_and_saves_nothing()
    {
        var session = await FeatureAsync();
        var revision = session.Revision;

        var (plan, problem) = await _h.Publisher.PlanAsync(session, Ct);

        problem.ShouldBeNull();
        plan.ShouldNotBeNull().Title.ShouldBe(Title);
        plan.Parent.ShouldBe(new ConfluenceContainer(KvasirHarness.ParentId, "Plans 2027", KvasirHarness.SpaceId, IsFolder: true));
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
        _h.Confluence.AddLabelCalls().MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
        (await _h.StoredAsync(session.Slug)).Revision.ShouldBe(revision);
    }

    // ---- No clear answer from Confluence

    [Fact]
    public async Task No_clear_answer_from_Confluence_leaves_the_attempt_open()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());

        var result = await PressAsync(session);

        result.Pending.ShouldBeTrue();
        result.Succeeded.ShouldBeFalse();
        result.Problem.ShouldNotBeNull().ShouldContain("won't create a second one");
        var stored = await _h.StoredAsync(session.Slug);
        stored.PublishAttempts.Single().State.ShouldBe(PublishState.Started);
        stored.Stage.ShouldNotBe(Stage.Ready);
        _h.Confluence.AddLabelCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task Pressing_again_soon_after_only_looks_for_the_page_and_creates_no_second_one()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        await PressAsync(session);
        var attempt = session.PublishAttempts.Single();

        _h.Clock.Advance(TimeSpan.FromSeconds(30));
        var again = await PressAsync(session);
        _h.Clock.Advance(ConfluencePublisher.SearchLag - TimeSpan.FromSeconds(31));
        var andAgain = await PressAsync(session);

        again.Pending.ShouldBeTrue();
        andAgain.Pending.ShouldBeTrue();
        andAgain.Url.ShouldBeNull();
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        var stored = await _h.StoredAsync(session.Slug);
        stored.PublishAttempts.Single().State.ShouldBe(PublishState.Started);

        // The page is looked for by what only this attempt's page can carry, never by its title.
        A.CallTo(() => _h.Confluence.SearchAsync(
                A<ConfluenceCredential>._,
                A<string>.That.Matches(cql =>
                    cql.Contains(ConfluencePageRenderer.Marker(attempt.Id), StringComparison.Ordinal)
                    && cql.Contains(ConfluencePublisher.Label(attempt.Id), StringComparison.Ordinal)
                    && !cql.Contains(Title, StringComparison.OrdinalIgnoreCase)),
                A<int>._,
                A<CancellationToken>._))
            .MustHaveHappenedTwiceExactly();
    }

    [Fact]
    public async Task A_page_that_carries_the_attempts_marker_is_adopted_instead_of_creating_another()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        await PressAsync(session);
        var attempt = session.PublishAttempts.Single();
        SearchFinds("888", attempt.Body);

        _h.Clock.Advance(TimeSpan.FromSeconds(30));
        var result = await PressAsync(session);

        result.Succeeded.ShouldBeTrue();
        result.Url.ShouldBe(ConfluenceCalls.PageUrl("888").ToString());
        result.Pending.ShouldBeFalse();
        result.HoldsEarlierText.ShouldBeFalse();
        result.Problem.ShouldBeNull();
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();

        var stored = await _h.StoredAsync(session.Slug);
        stored.Stage.ShouldBe(Stage.Ready);
        var saved = stored.PublishAttempts.Single();
        saved.Id.ShouldBe(attempt.Id);
        saved.State.ShouldBe(PublishState.Succeeded);
        saved.PageId.ShouldBe("888");
        saved.PageUrl.ShouldBe(ConfluenceCalls.PageUrl("888").ToString());
        A.CallTo(() => _h.Confluence.AddLabelAsync(A<ConfluenceCredential>._, "888", ConfluencePublisher.Label(attempt.Id), A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_page_is_still_adopted_long_after_the_search_lag()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        await PressAsync(session);
        SearchFinds("888", session.PublishAttempts.Single().Body);

        _h.Clock.Advance(TimeSpan.FromDays(3));
        var result = await PressAsync(session);

        result.Url.ShouldBe(ConfluenceCalls.PageUrl("888").ToString());
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        session.PublishAttempts.Single().State.ShouldBe(PublishState.Succeeded);
    }

    [Fact]
    public async Task An_adopted_page_says_so_when_the_brief_changed_since()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        await PressAsync(session);
        var attempt = session.PublishAttempts.Single();
        SearchFinds("888", attempt.Body);

        _h.Confirm(session, BriefSection.NonGoals, "No change to the scales themselves.");
        await _h.Store.SaveAsync(session, Ct);
        var result = await PressAsync(session);

        result.Succeeded.ShouldBeTrue();
        result.HoldsEarlierText.ShouldBeTrue();
        result.Problem.ShouldNotBeNull().ShouldContain("earlier text");
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        var saved = (await _h.StoredAsync(session.Slug)).PublishAttempts.Single();
        saved.State.ShouldBe(PublishState.Succeeded);
        saved.Body.ShouldNotContain("No change to the scales themselves.", Case.Sensitive, "the saved text is what the page holds");
    }

    [Fact]
    public async Task A_search_hit_without_the_marker_is_not_adopted()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        await PressAsync(session);
        SearchFinds("999", $"<p>{ConfirmedText}</p><p>Someone else's page with the same title.</p>");

        _h.Clock.Advance(TimeSpan.FromSeconds(30));
        var result = await PressAsync(session);

        result.Pending.ShouldBeTrue();
        result.Url.ShouldBeNull();
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        var saved = (await _h.StoredAsync(session.Slug)).PublishAttempts.Single();
        saved.State.ShouldBe(PublishState.Started);
        saved.PageId.ShouldBeNull();
        _h.Confluence.AddLabelCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task A_search_hit_whose_page_cannot_be_opened_is_not_adopted()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        await PressAsync(session);
        _h.Confluence.SearchCalls().Returns([new ConfluencePageRef("999", Title)]);

        var result = await PressAsync(session);

        result.Pending.ShouldBeTrue();
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        session.PublishAttempts.Single().State.ShouldBe(PublishState.Started);
    }

    [Fact]
    public async Task After_the_search_lag_with_no_page_found_the_attempt_fails_and_one_new_page_is_created()
    {
        var session = await FeatureAsync();
        var sent = new List<string>();
        _h.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            sent.Add(call.GetArgument<string>(4)!);
            return sent.Count == 1
                ? Task.FromException<ConfluencePage>(NoClearAnswer())
                : Task.FromResult(ConfluenceCalls.Page("702", Title, sent[^1]));
        });
        await PressAsync(session);

        _h.Clock.Advance(ConfluencePublisher.SearchLag + TimeSpan.FromSeconds(1));
        var result = await PressAsync(session);

        result.Succeeded.ShouldBeTrue();
        result.Url.ShouldBe(ConfluenceCalls.PageUrl("702").ToString());
        _h.Confluence.CreatePageCalls().MustHaveHappenedTwiceExactly();

        var stored = await _h.StoredAsync(session.Slug);
        stored.PublishAttempts.Count.ShouldBe(2);
        var first = stored.PublishAttempts[0];
        var second = stored.PublishAttempts[1];
        first.State.ShouldBe(PublishState.Failed);
        first.Error.ShouldBe("Confluence never showed the page.");
        first.PageId.ShouldBeNull();
        second.State.ShouldBe(PublishState.Succeeded);
        second.PageId.ShouldBe("702");
        second.Id.ShouldNotBe(first.Id);
        sent[1].ShouldContain(ConfluencePageRenderer.Marker(second.Id));
        sent[1].ShouldNotContain(ConfluencePageRenderer.Marker(first.Id));
        stored.Stage.ShouldBe(Stage.Ready);
    }

    [Fact]
    public async Task After_the_search_lag_a_page_that_only_shares_the_title_is_still_not_adopted()
    {
        var session = await FeatureAsync();
        var calls = 0;
        _h.Confluence.CreatePageCalls().ReturnsLazily(call => ++calls == 1
            ? Task.FromException<ConfluencePage>(NoClearAnswer())
            : Task.FromResult(ConfluenceCalls.Page("702", Title, call.GetArgument<string>(4))));
        await PressAsync(session);
        SearchFinds("999", "<p>Someone else's page with the same title.</p>");

        _h.Clock.Advance(ConfluencePublisher.SearchLag + TimeSpan.FromSeconds(1));
        var result = await PressAsync(session);

        result.Url.ShouldBe(ConfluenceCalls.PageUrl("702").ToString());
        session.PublishAttempts.Select(a => a.PageId).ShouldBe([null, "702"]);
        _h.Confluence.CreatePageCalls().MustHaveHappenedTwiceExactly();
    }

    // ---- The page exists but Kvasir couldn't write that down

    [Fact]
    public async Task When_the_page_was_created_but_the_result_could_not_be_saved_reopening_the_feature_adopts_the_page()
    {
        var session = await FeatureAsync();
        var sent = ConfluenceCreatesPages();
        _store.FailOnce(s => s.PublishAttempts.Exists(a => a.State == PublishState.Succeeded), new IOException("The disk is full."));

        var first = await PressAsync(session);

        // The page exists, so this is not a failure to report as "nothing happened": the next press must look for it.
        first.Succeeded.ShouldBeFalse();
        first.Pending.ShouldBeTrue();
        first.Problem.ShouldNotBeNull().ShouldContain("The disk is full.");
        session.PublishAttempts.Single().State.ShouldBe(PublishState.Started, "what is in memory must not say more than what is stored");
        _store.Failures.ShouldBe(1);
        var reopened = await _h.StoredAsync(session.Slug);
        var open = reopened.PublishAttempts.Single();
        open.State.ShouldBe(PublishState.Started, "the attempt was saved before the page was sent");
        SearchFinds("701", sent.Single().Body);

        var result = await PressAsync(reopened);

        result.Succeeded.ShouldBeTrue();
        result.Url.ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        result.HoldsEarlierText.ShouldBeFalse();
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        var stored = await _h.StoredAsync(session.Slug);
        var adopted = stored.PublishAttempts.Single();
        adopted.Id.ShouldBe(open.Id);
        adopted.State.ShouldBe(PublishState.Succeeded);
        adopted.PageId.ShouldBe("701");
        stored.Stage.ShouldBe(Stage.Ready);
    }

    [Fact]
    public async Task When_the_page_was_created_but_the_result_could_not_be_saved_pressing_again_in_the_same_tab_creates_no_second_page()
    {
        using var workspace = new FeatureWorkspace(
            _h.Store, _h.Engine, _h.Gaps, _h.Challenge, _h.Contexts, _h.Editor, NullLogger<FeatureWorkspace>.Instance);
        var feature = await FeatureAsync();
        (await workspace.LoadAsync(feature.Slug)).ShouldBeTrue();
        var sent = ConfluenceCreatesPages();
        _store.FailOnce(s => s.PublishAttempts.Exists(a => a.State == PublishState.Succeeded), new IOException("The disk is full."));

        await workspace.PublishAsync(_h.Publisher);

        workspace.LastPublish().ShouldNotBeNull().Pending.ShouldBeTrue();
        workspace.LastPublish()!.Problem.ShouldNotBeNull().ShouldContain("The disk is full.");
        SearchFinds("701", sent.Single().Body);

        await workspace.PublishAsync(_h.Publisher);

        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        workspace.Error.ShouldBeNull();
        workspace.LastPublish().ShouldNotBeNull().Url.ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        var stored = await _h.StoredAsync(feature.Slug);
        stored.PublishAttempts.Single().State.ShouldBe(PublishState.Succeeded);
        stored.PublishAttempts.Single().PageId.ShouldBe("701");
    }


    [Fact]
    public async Task When_an_earlier_page_is_found_but_that_could_not_be_saved_pressing_again_creates_no_second_page()
    {
        var session = await FeatureAsync();
        string? sentBody = null;
        _h.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            sentBody = call.GetArgument<string>(4);
            return Task.FromException<ConfluencePage>(NoClearAnswer());
        });
        (await PressAsync(session)).Pending.ShouldBeTrue();
        SearchFinds("701", sentBody.ShouldNotBeNull());
        _store.FailOnce(s => s.PublishAttempts.Exists(a => a.State == PublishState.Succeeded), new IOException("The disk is full."));

        var second = await PressAsync(session);

        second.Pending.ShouldBeTrue();
        second.Problem.ShouldNotBeNull().ShouldContain("The disk is full.");
        session.PublishAttempts.Single().State.ShouldBe(PublishState.Started, "what is in memory must not say more than what is stored");

        var third = await PressAsync(session);

        third.Succeeded.ShouldBeTrue();
        third.Url.ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        (await _h.StoredAsync(session.Slug)).PublishAttempts.Single().State.ShouldBe(PublishState.Succeeded);
    }

    // ---- Definite answers

    [Fact]
    public async Task A_taken_title_is_sent_once_more_with_the_date_and_time()
    {
        var session = await FeatureAsync();
        var titles = new List<string>();
        _h.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            titles.Add(call.GetArgument<string>(3)!);
            return titles.Count == 1
                ? Task.FromException<ConfluencePage>(new IntegrationException(IntegrationFailure.Conflict, "A page with this title already exists in the space."))
                : Task.FromResult(ConfluenceCalls.Page("703", titles[^1], call.GetArgument<string>(4)));
        });

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeTrue();
        titles.ShouldBe([Title, $"{Title} (2026-11-10 09:00)"]);
        var attempt = (await _h.StoredAsync(session.Slug)).PublishAttempts.Single();
        attempt.State.ShouldBe(PublishState.Succeeded);
        attempt.Title.ShouldBe($"{Title} (2026-11-10 09:00)");
        attempt.PageId.ShouldBe("703");
    }

    [Fact]
    public async Task A_title_that_is_taken_twice_fails_the_attempt_without_a_third_try()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls()
            .ThrowsAsync(new IntegrationException(IntegrationFailure.Conflict, "A page with this title already exists in the space."));

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeFalse();
        result.Pending.ShouldBeFalse();
        result.Problem.ShouldBe("A page with this title already exists in the space.");
        _h.Confluence.CreatePageCalls().MustHaveHappenedTwiceExactly();
        (await _h.StoredAsync(session.Slug)).PublishAttempts.Single().State.ShouldBe(PublishState.Failed);
    }

    [Theory]
    [InlineData(IntegrationFailure.Forbidden)]
    [InlineData(IntegrationFailure.Unauthorized)]
    [InlineData(IntegrationFailure.NotFound)]
    [InlineData(IntegrationFailure.Failed)]
    public async Task A_definite_refusal_fails_the_attempt_with_its_message_and_is_not_retried(IntegrationFailure failure)
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(new IntegrationException(failure, "Confluence said no, in plain words."));

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeFalse();
        result.Pending.ShouldBeFalse();
        result.Problem.ShouldBe("Confluence said no, in plain words.");
        _h.Confluence.CreatePageCalls().MustHaveHappenedOnceExactly();
        _h.Confluence.AddLabelCalls().MustNotHaveHappened();
        var stored = await _h.StoredAsync(session.Slug);
        var attempt = stored.PublishAttempts.Single();
        attempt.State.ShouldBe(PublishState.Failed);
        attempt.Error.ShouldBe("Confluence said no, in plain words.");
        attempt.PageId.ShouldBeNull();
        stored.Stage.ShouldNotBe(Stage.Ready);
        stored.Published.ShouldBeNull();
    }

    [Fact]
    public async Task After_a_definite_refusal_the_next_press_creates_without_searching()
    {
        var session = await FeatureAsync();
        var calls = 0;
        _h.Confluence.CreatePageCalls().ReturnsLazily(call => ++calls == 1
            ? Task.FromException<ConfluencePage>(new IntegrationException(IntegrationFailure.Failed, "Confluence had a problem."))
            : Task.FromResult(ConfluenceCalls.Page("704", Title, call.GetArgument<string>(4))));
        await PressAsync(session);

        var result = await PressAsync(session);

        result.Url.ShouldBe(ConfluenceCalls.PageUrl("704").ToString());
        _h.Confluence.SearchCalls().MustNotHaveHappened();
        session.PublishAttempts.Select(a => a.State).ShouldBe([PublishState.Failed, PublishState.Succeeded]);
    }

    // ---- Not set up

    [Fact]
    public async Task Without_a_Confluence_token_nothing_is_sent_and_the_problem_points_to_Settings()
    {
        var session = await FeatureAsync();
        TestSecrets.Set(_h.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null));

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeFalse();
        result.Pending.ShouldBeFalse();
        result.Problem.ShouldNotBeNull().ShouldContain("Settings");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_a_token_that_can_no_longer_be_read_nothing_is_sent()
    {
        var session = await FeatureAsync();
        TestSecrets.Set(_h.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null, Unreadable: true));

        var result = await PressAsync(session);

        result.Problem.ShouldNotBeNull().ShouldContain("Settings");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("the Planning folder")]
    [InlineData("https://example.com/wiki/spaces/PLAN/folder/4242")]
    public async Task Without_a_usable_Planning_link_nothing_is_created_and_the_problem_points_to_Settings(string? planningParent)
    {
        var session = await FeatureAsync();
        _h.Settings.Current.Set(ConfluenceSettings.ParentKey, planningParent);

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeFalse();
        result.Problem.ShouldNotBeNull().ShouldContain("Settings");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
        (await _h.StoredAsync(session.Slug)).PublishAttempts.ShouldBeEmpty();
    }

    [Fact]
    public async Task When_the_Planning_folder_cannot_be_found_nothing_is_created_and_the_problem_points_to_Settings()
    {
        var session = await FeatureAsync();
        A.CallTo(() => _h.Confluence.GetContainerAsync(A<ConfluenceCredential>._, A<string>._, A<CancellationToken>._))
            .Returns((ConfluenceContainer?)null);

        var result = await PressAsync(session);
        var (plan, planProblem) = await _h.Publisher.PlanAsync(session, Ct);

        result.Succeeded.ShouldBeFalse();
        result.Problem.ShouldNotBeNull().ShouldContain("Settings");
        plan.ShouldBeNull();
        planProblem.ShouldBe(result.Problem);
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
    }

    [Fact]
    public async Task When_Confluence_refuses_the_look_at_the_Planning_folder_its_message_is_the_problem()
    {
        var session = await FeatureAsync();
        A.CallTo(() => _h.Confluence.GetContainerAsync(A<ConfluenceCredential>._, A<string>._, A<CancellationToken>._))
            .ThrowsAsync(new IntegrationException(IntegrationFailure.Unauthorized, "Confluence didn't accept the API token."));

        var result = await PressAsync(session);

        result.Problem.ShouldBe("Confluence didn't accept the API token.");
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
    }

    // ---- Where pages go, changed from the Export step

    private const string NewPlace = "https://acme.atlassian.net/wiki/spaces/PLAN/folder/5151";

    [Fact]
    public async Task Changing_where_pages_go_saves_the_link_once_and_sends_nothing()
    {
        var session = await FeatureAsync();
        var revision = (await _h.StoredAsync(session.Slug)).Revision;

        var problem = await _h.Publisher.SetParentAsync(session, $"  {NewPlace}  ", Ct);

        problem.ShouldBeNull();
        _h.Settings.Saves.ShouldBe(1);
        ConfluenceSettings.Parent(_h.Settings.Current).ShouldBe(NewPlace);
        ConfluenceSettings.Site(_h.Settings.Current).ShouldBe("acme", "the other settings are kept");
        ConfluenceSettings.Email(_h.Settings.Current).ShouldBe("requester@example.com");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
        (await _h.StoredAsync(session.Slug)).Revision.ShouldBe(revision, "the feature itself does not change");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("the Planning folder")]
    [InlineData("https://example.com/wiki/spaces/PLAN/folder/4242")]
    public async Task A_link_with_no_page_or_folder_in_it_is_refused_and_nothing_is_saved(string? link)
    {
        var session = await FeatureAsync();
        var before = ConfluenceSettings.Parent(_h.Settings.Current);

        var problem = await _h.Publisher.SetParentAsync(session, link, Ct);

        problem.ShouldNotBeNull().ShouldContain("Settings");
        _h.Settings.Saves.ShouldBe(0);
        ConfluenceSettings.Parent(_h.Settings.Current).ShouldBe(before);
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Where_pages_go_cannot_be_changed_while_an_earlier_page_is_still_being_looked_for()
    {
        var session = await FeatureAsync();
        var before = ConfluenceSettings.Parent(_h.Settings.Current);
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        (await PressAsync(session)).Pending.ShouldBeTrue();
        ConfluencePublisher.HasOpenAttempt(session).ShouldBeTrue();

        var problem = await _h.Publisher.SetParentAsync(session, NewPlace, Ct);

        problem.ShouldNotBeNull().ShouldContain("still looking for a page");
        _h.Settings.Saves.ShouldBe(0);
        ConfluenceSettings.Parent(_h.Settings.Current).ShouldBe(before, "the page that was sent went to the earlier place");
    }

    [Fact]
    public async Task A_feature_with_no_page_on_its_way_has_no_open_attempt()
    {
        var session = await FeatureAsync();
        ConfluencePublisher.HasOpenAttempt(session).ShouldBeFalse();

        ConfluenceCreatesPages();
        (await PressAsync(session)).Succeeded.ShouldBeTrue();

        ConfluencePublisher.HasOpenAttempt(session).ShouldBeFalse("a page that was created is not being looked for");
    }

    [Fact]
    public async Task After_the_change_the_next_page_goes_to_the_new_place()
    {
        var session = await FeatureAsync();
        A.CallTo(() => _h.Confluence.GetContainerAsync(A<ConfluenceCredential>._, "5151", A<CancellationToken>._))
            .Returns(new ConfluenceContainer("5151", "Plans 2028", KvasirHarness.SpaceId, IsFolder: true));
        var sent = ConfluenceCreatesPages();

        (await _h.Publisher.SetParentAsync(session, NewPlace, Ct)).ShouldBeNull();
        var (plan, planProblem) = await _h.Publisher.PlanAsync(session, Ct);
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
        var result = await PressAsync(session);

        planProblem.ShouldBeNull();
        plan.ShouldNotBeNull().Parent.Id.ShouldBe("5151");
        result.Succeeded.ShouldBeTrue();
        sent.Single().ParentId.ShouldBe("5151");
    }

    [Fact]
    public async Task Changing_and_checking_where_pages_go_reports_the_new_place_or_the_reason()
    {
        var session = await FeatureAsync();
        A.CallTo(() => _h.Confluence.GetContainerAsync(A<ConfluenceCredential>._, "5151", A<CancellationToken>._))
            .Returns(new ConfluenceContainer("5151", "Plans 2028", KvasirHarness.SpaceId, IsFolder: true));

        var (plan, problem) = await _h.Publisher.SetParentAndPlanAsync(session, NewPlace, Ct);
        var (noPlan, refused) = await _h.Publisher.SetParentAndPlanAsync(session, "not a link", Ct);

        problem.ShouldBeNull();
        plan.ShouldNotBeNull().Parent.Title.ShouldBe("Plans 2028");
        noPlan.ShouldBeNull();
        refused.ShouldNotBeNull().ShouldContain("can't find a page or folder");
        ConfluenceSettings.Parent(_h.Settings.Current).ShouldBe(NewPlace);
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task When_where_pages_go_cannot_be_saved_the_user_is_told_and_nothing_else_changes()
    {
        var session = await FeatureAsync();
        var before = ConfluenceSettings.Parent(_h.Settings.Current);
        _h.Settings.FailNextSaveWith = new IOException("The disk is full.");

        var (plan, problem) = await _h.Publisher.SetParentAndPlanAsync(session, NewPlace, Ct);

        plan.ShouldBeNull();
        problem.ShouldBe("Kvasir couldn't save where pages go: The disk is full.");
        _h.Settings.Saves.ShouldBe(0);
        A.CallTo(_h.Confluence).MustNotHaveHappened();
        before.ShouldNotBeNull();
    }

    // ---- Which place and which site an attempt belongs to

    [Fact]
    public async Task An_attempt_remembers_that_it_went_to_Confluence_and_to_which_site()
    {
        var session = await FeatureAsync();
        ConfluenceCreatesPages();

        (await PressAsync(session)).Succeeded.ShouldBeTrue();

        var attempt = (await _h.StoredAsync(session.Slug)).PublishAttempts.Single();
        attempt.Destination.ShouldBe(ConfluenceConnection.ModuleId);
        attempt.Site.ShouldBe("acme");
        attempt.IsFor("confluence").ShouldBeTrue();
        attempt.IsFor("download").ShouldBeFalse();
    }

    [Fact]
    public async Task A_page_sent_to_one_site_is_never_looked_for_or_made_again_on_another_site()
    {
        var session = await FeatureAsync();
        _h.Confluence.CreatePageCalls().ThrowsAsync(NoClearAnswer());
        (await PressAsync(session)).Pending.ShouldBeTrue();
        var body = session.PublishAttempts.Single().Body;

        // The user connects to another site. Long after, "not found" there would prove nothing.
        _h.Settings.Current.Set(ConfluenceSettings.SiteKey, "other");
        _h.Clock.Advance(ConfluencePublisher.SearchLag + TimeSpan.FromHours(1));
        Fake.ClearRecordedCalls(_h.Confluence);
        ConfluenceCreatesPages();

        var onOtherSite = await PressAsync(session);

        onOtherSite.Pending.ShouldBeTrue();
        onOtherSite.Succeeded.ShouldBeFalse();
        onOtherSite.Problem.ShouldNotBeNull().ShouldContain("“acme”");
        onOtherSite.Problem.ShouldContain("“other”");
        _h.Confluence.SearchCalls().MustNotHaveHappened();
        _h.Confluence.GetPageCalls().MustNotHaveHappened();
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
        (await _h.StoredAsync(session.Slug)).PublishAttempts.Single().State.ShouldBe(PublishState.Started);
        ConfluencePublisher.HasOpenAttempt(session).ShouldBeTrue();

        // Back on the site the page went to, the attempt is finished the usual way.
        _h.Settings.Current.Set(ConfluenceSettings.SiteKey, "acme");
        SearchFinds("701", body);

        var backHome = await PressAsync(session);

        backHome.Succeeded.ShouldBeTrue();
        backHome.Url.ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task An_open_attempt_stored_before_sites_were_recorded_is_still_finished_on_the_connected_site()
    {
        var session = await _h.NewFeatureAsync(Title, s =>
        {
            _h.Confirm(s, BriefSection.Goals, ConfirmedText);
            s.PublishAttempts.Add(new PublishAttempt
            {
                Id = "0123abcd", Title = Title, ParentId = KvasirHarness.ParentId, SpaceId = KvasirHarness.SpaceId,
                Body = $"<p>{ConfluencePageRenderer.Marker("0123abcd")}</p>", StartedAt = KvasirHarness.Start,
            });
        });
        SearchFinds("701", session.PublishAttempts.Single().Body);

        var result = await PressAsync(session);

        result.Url.ShouldBe(ConfluenceCalls.PageUrl("701").ToString());
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
        var stored = (await _h.StoredAsync(session.Slug)).PublishAttempts.Single();
        stored.State.ShouldBe(PublishState.Succeeded);
        stored.Destination.ShouldBeNull("an old attempt is written back as it was");
    }

    [Fact]
    public async Task An_attempt_that_belongs_to_another_place_is_left_alone()
    {
        var session = await _h.NewFeatureAsync(Title, s =>
        {
            _h.Confirm(s, BriefSection.Goals, ConfirmedText);
            s.PublishAttempts.Add(new PublishAttempt
            {
                Id = "feedbeef", Destination = "some-other-tool", Title = Title, ParentId = "p", SpaceId = "s",
                Body = "<p>Other</p>", StartedAt = KvasirHarness.Start,
            });
        });
        ConfluencePublisher.HasOpenAttempt(session).ShouldBeFalse();
        var sent = ConfluenceCreatesPages();

        var result = await PressAsync(session);

        result.Succeeded.ShouldBeTrue();
        sent.ShouldHaveSingleItem();
        _h.Confluence.SearchCalls().MustNotHaveHappened();
        var stored = await _h.StoredAsync(session.Slug);
        stored.PublishAttempts.Select(a => (a.Destination, a.State)).ShouldBe(
        [
            ("some-other-tool", PublishState.Started),
            (ConfluenceConnection.ModuleId, PublishState.Succeeded),
        ]);
    }

    // ---- Whether the user is connected

    [Fact]
    public async Task Confluence_counts_as_set_up_with_a_site_an_email_and_a_token_and_asking_sends_nothing()
    {
        (await _h.Publisher.IsSetUpAsync(Ct)).ShouldBeTrue();

        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Confluence_is_not_set_up_without_a_site_or_without_a_token(bool noSite, bool noToken)
    {
        if (noSite)
        {
            _h.Settings.Current.Set(ConfluenceSettings.SiteKey, null);
        }

        if (noToken)
        {
            TestSecrets.Set(_h.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null));
        }

        (await _h.Publisher.IsSetUpAsync(Ct)).ShouldBeFalse();

        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task Someone_who_never_connected_Confluence_is_told_to_and_nothing_is_sent()
    {
        using var nobody = new KvasirHarness();
        var session = await nobody.NewFeatureAsync(Title);

        var result = await nobody.Publisher.PublishAsync(session, Ct);
        var (plan, problem) = await nobody.Publisher.PlanAsync(session, Ct);

        result.Succeeded.ShouldBeFalse();
        result.Problem.ShouldBe("Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token.");
        plan.ShouldBeNull();
        problem.ShouldBe(result.Problem);
        A.CallTo(nobody.Confluence).MustNotHaveHappened();
        session.PublishAttempts.ShouldBeEmpty();
    }
}
