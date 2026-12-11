using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Integrations;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// The developers' design can go on a Confluence page of its own, under the feature's page, on the
/// user's press. The page says whose text it is, shows the design as text, is written again only
/// while nobody changed it, and is never read back into Kvasir.
/// </summary>
public sealed class ConfluenceDesignPageTests : IDisposable
{
    private const string Title = "Longer pickup";
    private const string BriefPageId = "701";
    private const string DesignText = "# Pickup design\n\nRecipients pay **€7** for <script>alert(1)</script> two more days.\n\n- Locker banks only\n";

    private readonly KvasirHarness _h = new();
    private readonly Dictionary<string, ConfluencePage> _pages = [];
    private readonly List<(string SpaceId, string ParentId, string Title, string Body)> _creates = [];
    private readonly List<(string PageId, string Title, string Body, int Version)> _updates = [];
    private int _nextId = 701;

    public ConfluenceDesignPageTests()
    {
        _h.ConnectConfluence();
        _h.Settings.Current.YourName = "Dana Requester";
        _h.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            var id = (_nextId++).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var title = call.GetArgument<string>(3)!;
            var body = call.GetArgument<string>(4)!;
            _creates.Add((call.GetArgument<string>(1)!, call.GetArgument<string>(2)!, title, body));
            return Task.FromResult(_pages[id] = ConfluenceCalls.Page(id, title, body));
        });
        _h.Confluence.GetPageCalls().ReturnsLazily(call => Task.FromResult(_pages.GetValueOrDefault(call.GetArgument<string>(1)!)));
        _h.Confluence.UpdatePageCalls().ReturnsLazily(call =>
        {
            var sent = (call.GetArgument<string>(1)!, call.GetArgument<string>(2)!, call.GetArgument<string>(3)!, call.GetArgument<int>(4));
            _updates.Add(sent);
            return Task.FromResult(_pages[sent.Item1] = ConfluenceCalls.Page(sent.Item1, sent.Item2, sent.Item3, sent.Item4));
        });
    }

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ConfluenceDesignPublisher Designs => new(_h.Confluence, _h.ConfluenceConnection, _h.Settings, _h.User, _h.Store, _h.Clock);

    private ConfluencePage DesignPage => _pages.Values.Single(p => p.Id != BriefPageId);

    /// <summary>A feature with one accepted line, the brief's own page, and a design the developers gave back.</summary>
    private async Task<FeatureSession> FeatureWithDesignAsync(bool withBriefPage = true)
    {
        var session = await _h.NewFeatureAsync(Title, s => _h.Confirm(s, BriefSection.Goals, "Recipients can keep a parcel two more days."));
        if (withBriefPage)
        {
            (await _h.Publisher.PublishAsync(session, Ct)).Url.ShouldNotBeNull();
        }

        session.Design = new ReturnedDesign { Name = "pickup.md", Text = DesignText, AddedAt = _h.Clock.GetUtcNow() };
        await _h.Store.SaveAsync(session, Ct);
        _creates.Clear();
        return session;
    }

    [Fact]
    public async Task The_design_goes_under_the_features_page_saying_whose_it_is_and_as_text()
    {
        var session = await FeatureWithDesignAsync();
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.Create);
        _creates.ShouldBeEmpty();

        var result = await Designs.PublishAsync(session, replace: false, Ct);

        result.Problem.ShouldBeNull();
        var create = _creates.ShouldHaveSingleItem();
        create.ParentId.ShouldBe(BriefPageId);
        create.SpaceId.ShouldBe(KvasirHarness.SpaceId);
        create.Title.ShouldBe($"{Title}: the developers' design");
        create.Body.ShouldStartWith("<ac:structured-macro ac:name=\"info\">");
        create.Body.ShouldContain("The developers wrote it. Nobody checked it in Kvasir, and it is not part of the brief");
        create.Body.ShouldContain("Dana Requester put it here from Kvasir on");
        create.Body.ShouldContain("<h1>Pickup design</h1>");
        create.Body.ShouldContain("<strong>€7</strong>");
        create.Body.ShouldContain("&lt;script&gt;alert(1)&lt;/script&gt;");
        create.Body.ShouldNotContain("<script>");
        ConfluenceDesignPage.IsDesignPage(create.Body).ShouldBeTrue();
        result.Url.ShouldBe(DesignPage.Url.ToString());
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.None);

        // The brief's own page was never written to.
        _updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_the_briefs_own_page_nothing_is_sent()
    {
        var session = await FeatureWithDesignAsync(withBriefPage: false);

        var look = await Designs.LookAsync(session, Ct);
        var result = await Designs.PublishAsync(session, replace: false, Ct);

        look.Problem.ShouldBe(ConfluenceDesignPublisher.NoBriefPage);
        result.Problem.ShouldBe(ConfluenceDesignPublisher.NoBriefPage);
        _h.Confluence.CreatePageCalls().MustNotHaveHappened();
    }

    [Fact]
    public async Task A_page_that_holds_the_design_already_is_not_written_again()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);

        var again = await Designs.PublishAsync(session, replace: false, Ct);

        again.Problem.ShouldBe(ConfluenceDesignPublisher.NothingChanged);
        _creates.Count.ShouldBe(1);
        _updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_changed_design_updates_the_same_page_once_and_keeps_its_title()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);
        _pages[DesignPage.Id] = DesignPage with { Title = "Renamed by the team" };
        session.Design = new ReturnedDesign { Name = "pickup.md", Text = "# Pickup design\n\nFree for two more days.", AddedAt = _h.Clock.GetUtcNow() };

        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.Update);
        var result = await Designs.PublishAsync(session, replace: false, Ct);

        result.Problem.ShouldBeNull();
        var update = _updates.ShouldHaveSingleItem();
        update.Title.ShouldBe("Renamed by the team");
        update.Version.ShouldBe(2);
        update.Body.ShouldContain("Free for two more days.");
        _creates.Count.ShouldBe(1);
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.None);
    }

    [Fact]
    public async Task A_page_someone_changed_is_replaced_only_on_Replace()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);
        var page = DesignPage;
        _pages[page.Id] = page with { Version = 2, StorageBody = page.StorageBody + "<p>A note from the team.</p>" };
        session.Design = new ReturnedDesign { Name = "pickup.md", Text = "# Pickup design\n\nFree for two more days.", AddedAt = _h.Clock.GetUtcNow() };

        var look = await Designs.LookAsync(session, Ct);
        look.Action.ShouldBe(DesignPageAction.Replace);
        look.Note.ShouldBe(ConfluenceDesignPublisher.Edited);

        var refused = await Designs.PublishAsync(session, replace: false, Ct);
        refused.Url.ShouldBeNull();
        refused.Problem.ShouldNotBeNull().ShouldContain("Nothing was written.");
        _updates.ShouldBeEmpty();

        var replaced = await Designs.PublishAsync(session, replace: true, Ct);
        replaced.Problem.ShouldBeNull();
        _updates.ShouldHaveSingleItem().Version.ShouldBe(3);
    }

    [Fact]
    public async Task A_page_that_lost_Kvasirs_mark_is_never_written_to()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);
        var page = DesignPage;
        _pages[page.Id] = page with { Version = 2, StorageBody = "<p>Our own notes now.</p>" };
        session.Design = new ReturnedDesign { Name = "pickup.md", Text = "Changed.", AddedAt = _h.Clock.GetUtcNow() };

        (await Designs.LookAsync(session, Ct)).Note.ShouldBe(ConfluenceDesignPublisher.NotOurs);
        await Designs.PublishAsync(session, replace: true, Ct);

        _updates.ShouldBeEmpty();
        _creates.Count.ShouldBe(2);
        _pages[page.Id].StorageBody.ShouldBe("<p>Our own notes now.</p>");
    }

    [Fact]
    public async Task A_create_with_no_known_result_is_found_again_and_never_sent_twice()
    {
        var session = await FeatureWithDesignAsync();
        string? sentBody = null;
        _h.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            // The page lands, but the answer is lost on the way back.
            sentBody = call.GetArgument<string>(4)!;
            _pages["750"] = ConfluenceCalls.Page("750", call.GetArgument<string>(3)!, sentBody);
            return Task.FromException<ConfluencePage>(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        });

        var first = await Designs.PublishAsync(session, replace: false, Ct);
        first.Pending.ShouldBeTrue();
        first.Problem.ShouldBe(ConfluenceDesignPublisher.StillOpen);
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.Check);

        _h.Confluence.SearchCalls().Returns([new ConfluencePageRef("750", "found")]);
        var second = await Designs.PublishAsync(session, replace: false, Ct);

        second.Url.ShouldBe(ConfluenceCalls.PageUrl("750").ToString());
        DesignCreates().MustHaveHappenedOnceExactly();
        A.CallTo(() => _h.Confluence.SearchAsync(A<ConfluenceCredential>._, A<string>.That.Contains("kvasirdesign"), A<int>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.None);
    }

    [Fact]
    public async Task A_page_found_again_after_someone_changed_it_is_replaced_only_on_Replace()
    {
        var session = await FeatureWithDesignAsync();
        _h.Confluence.CreatePageCalls().ReturnsLazily(call =>
        {
            // The page lands, the answer is lost, and someone edits the page before the next press,
            // even taking out the design's sum but leaving Kvasir's mark.
            var body = call.GetArgument<string>(4)!;
            var sum = System.Text.RegularExpressions.Regex.Match(body, "kvasirdesign[0-9a-f]{32} ([0-9a-f]{16})").Groups[1].Value;
            _pages["750"] = ConfluenceCalls.Page("750", call.GetArgument<string>(3)!, body.Replace(sum, "", StringComparison.Ordinal) + "<p>Team notes.</p>", version: 2);
            return Task.FromException<ConfluencePage>(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        });
        _h.Confluence.SearchCalls().Returns([new ConfluencePageRef("750", "found")]);
        await Designs.PublishAsync(session, replace: false, Ct);
        _h.Clock.Advance(ConfluencePublisher.SearchLag + TimeSpan.FromSeconds(1));

        var found = await Designs.PublishAsync(session, replace: false, Ct);

        found.Url.ShouldBe(ConfluenceCalls.PageUrl("750").ToString());
        found.Problem.ShouldNotBeNull().ShouldContain("someone changed it since");
        DesignCreates().MustHaveHappenedOnceExactly();
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.Replace);
        (await Designs.PublishAsync(session, replace: false, Ct)).Problem.ShouldNotBeNull().ShouldContain("Nothing was written.");
        _updates.ShouldBeEmpty();
        DesignCreates().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task An_update_found_later_at_a_higher_version_asks_for_Replace()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);
        var id = DesignPage.Id;
        session.Design = new ReturnedDesign { Name = "pickup.md", Text = "Free for two more days.", AddedAt = _h.Clock.GetUtcNow() };
        _h.Confluence.UpdatePageCalls().ReturnsLazily(call =>
        {
            // The update lands at version 2, the answer is lost, and someone edits it to version 3.
            _pages[id] = ConfluenceCalls.Page(id, call.GetArgument<string>(2)!, call.GetArgument<string>(3)! + "<p>Team notes.</p>", version: 3);
            return Task.FromException<ConfluencePage>(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true });
        });

        (await Designs.PublishAsync(session, replace: false, Ct)).Pending.ShouldBeTrue();
        var found = await Designs.PublishAsync(session, replace: false, Ct);

        found.Problem.ShouldNotBeNull().ShouldContain("someone changed it since");
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.Replace);
        _h.Confluence.UpdatePageCalls().MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_create_that_search_cant_find_waits_and_only_then_may_be_sent_again()
    {
        var session = await FeatureWithDesignAsync();
        _h.Confluence.CreatePageCalls()
            .ThrowsAsync(new IntegrationException(IntegrationFailure.Timeout, "Confluence took too long to answer.") { OutcomeUnknown = true }).Once();
        _h.Confluence.SearchCalls().Returns([]);

        await Designs.PublishAsync(session, replace: false, Ct);
        var soon = await Designs.PublishAsync(session, replace: false, Ct);

        soon.Problem.ShouldBe(ConfluenceDesignPublisher.NotFoundYet);
        DesignCreates().MustHaveHappenedOnceExactly();

        _h.Clock.Advance(ConfluencePublisher.SearchLag + TimeSpan.FromSeconds(1));
        var later = await Designs.PublishAsync(session, replace: false, Ct);

        // Long after, the press only says the page most likely didn't land; the next press creates it.
        later.Problem.ShouldBe(ConfluenceDesignPublisher.NeverFound);
        DesignCreates().MustHaveHappenedOnceExactly();
        (await Designs.LookAsync(session, Ct)).Action.ShouldBe(DesignPageAction.Create);

        var again = await Designs.PublishAsync(session, replace: false, Ct);
        again.Problem.ShouldBeNull();
        DesignCreates().MustHaveHappenedTwiceExactly();
    }

    [Fact]
    public async Task The_record_of_the_page_stays_with_the_feature()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);

        var reloaded = (await _h.Store.LoadAsync(session.Slug, Ct)).ShouldNotBeNull();

        var record = DesignPageRecord.Of(reloaded).ShouldNotBeNull();
        record.PageId.ShouldBe(DesignPage.Id);
        record.Open.ShouldBeFalse();
        record.Sent.ShouldBe(ConfluenceDesignPage.Fingerprint(session.Design!));
        (await Designs.LookAsync(reloaded, Ct)).Action.ShouldBe(DesignPageAction.None);
    }

    [Fact]
    public async Task A_design_page_is_never_read_back_as_an_idea()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);
        var import = new ConfluenceImport(_h.Confluence, _h.ConfluenceConnection);

        var read = await import.ReadAsync($"https://acme.atlassian.net/wiki/spaces/PLAN/pages/{DesignPage.Id}", Ct);

        read.Idea.ShouldBeNull();
        read.Offer.ShouldBeNull();
        read.Problem.ShouldBe(ConfluenceImport.DesignPage);
    }

    [Fact]
    public async Task A_design_page_is_never_read_as_context_alone_or_in_a_tree()
    {
        var session = await FeatureWithDesignAsync();
        await Designs.PublishAsync(session, replace: false, Ct);
        var provider = new ConfluenceContextProvider(_h.Confluence, _h.ConfluenceConnection, _h.Settings);
        A.CallTo(() => _h.Confluence.GetContainerAsync(A<ConfluenceCredential>._, BriefPageId, A<CancellationToken>._))
            .Returns(new ConfluenceContainer(BriefPageId, Title, KvasirHarness.SpaceId, IsFolder: false));
        A.CallTo(() => _h.Confluence.GetDescendantPagesAsync(A<ConfluenceCredential>._, BriefPageId, A<int>._, A<CancellationToken>._))
            .Returns([new ConfluencePageRef(DesignPage.Id, DesignPage.Title)]);

        var alone = await provider.FetchAsync(Item(ConfluenceContextProvider.PageKind, DesignPage.Id), [], 10, 10_000, Ct);
        var tree = await provider.FetchAsync(Item(ConfluenceContextProvider.TreeKind, BriefPageId), [], 10, 10_000, Ct);

        alone.Documents.ShouldBeEmpty();
        alone.Problem.ShouldNotBeNull().ShouldContain("developers' design");
        tree.Documents.ShouldHaveSingleItem().Title.ShouldBe(Title);
        tree.Documents.ShouldAllBe(d => !d.Text.Contains("Pickup design"));
    }

    /// <summary>Creates of a page under the brief's page: the design page, never the brief's own.</summary>
    private FakeItEasy.Configuration.IReturnValueArgumentValidationConfiguration<Task<ConfluencePage>> DesignCreates() =>
        A.CallTo(() => _h.Confluence.CreatePageAsync(A<ConfluenceCredential>._, A<string>._, BriefPageId, A<string>._, A<string>._, A<CancellationToken>._));

    private static SourceItem Item(string kind, string id) =>
        new() { Id = "i1", Kind = kind, Reference = id, Label = "page", Site = "acme" };
}
