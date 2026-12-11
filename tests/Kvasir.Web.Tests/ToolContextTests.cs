using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.AzureDevOps;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// An Aha feature and an Azure DevOps work item as context: read with the user's own access, from
/// the site they connected, and never tried as a public web page.
/// </summary>
public sealed class ToolContextTests : IDisposable
{
    private const string AhaLink = "https://acme.aha.io/features/APP-123";
    private const string AdoLink = "https://dev.azure.com/acme/Parcels/_workitems/edit/12";

    private readonly KvasirHarness _h = new KvasirHarness().ConnectAha().ConnectAdo();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AhaContextProvider Aha => new(_h.Aha, _h.AhaConnection);

    private AdoContextProvider Ado => new(_h.Ado, _h.AdoConnection);

    private static readonly AhaCredential AhaCredential = new("acme", KvasirHarness.AhaKey);

    private static readonly AdoCredential AdoCredential = new("acme", KvasirHarness.AdoToken);

    private static AhaFeature Feature() => new(
        "APP-123",
        "Delivery day",
        "Recipients want to move the day.",
        new Uri(AhaLink),
        [new AhaRequirement("APP-123-1", "Pick a day", "Any of the next five days.")]);

    private static AdoWorkItem WorkItem(params AdoWorkItem[] children) =>
        new(12, "Feature", "Active", "Delivery day", "Recipients want to move the day.", "A new day is confirmed by text.", AdoClient.WorkItemLink("acme", 12), children);

    private static SourceItem Item(string kind, string reference, string? site = "acme") =>
        new() { Id = "i1", Kind = kind, Reference = reference, Label = reference, Site = site };

    private ContextSourceService Service() =>
        new(_h.Sources, [Aha, Ado, new WebContextProvider(_h.Web)], new FileContextProvider(), _h.Clock);

    // ---- Aha

    [Fact]
    public async Task An_Aha_feature_link_on_the_connected_site_is_read_by_its_key_not_by_the_link()
    {
        var reading = await Aha.ReadLinkAsync(AhaLink + "?tab=details", false, Ct);

        reading.Problem.ShouldBeNull();
        reading.Target.ShouldBe(new LinkTarget(AhaContextProvider.FeatureKind, "APP-123", "acme", AhaLink));
        A.CallTo(_h.Aha).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("https://example.com/features/APP-123")]
    [InlineData("APP-123")]
    [InlineData("https://github.com/acme/parcels")]
    [InlineData(null)]
    public async Task What_is_not_a_link_on_an_Aha_site_is_left_to_the_others(string? link)
    {
        (await Aha.ReadLinkAsync(link, false, Ct)).IsMine.ShouldBeFalse();
    }

    [Fact]
    public async Task An_Aha_link_with_no_feature_in_it_is_explained_not_read_as_a_web_page()
    {
        var reading = await Aha.ReadLinkAsync("https://acme.aha.io/products/APP/roadmap", false, Ct);

        reading.IsMine.ShouldBeTrue();
        reading.Problem.ShouldStartWith("Kvasir can't find a feature in that Aha link.");
    }

    [Fact]
    public async Task An_Aha_link_on_another_site_is_refused()
    {
        var reading = await Aha.ReadLinkAsync("https://other.aha.io/features/APP-123", false, Ct);

        reading.Target.ShouldBeNull();
        reading.Problem.ShouldBe("That is on other.aha.io, but you are connected to acme.aha.io. Kvasir only reads features from the account you connected.");
    }

    [Fact]
    public async Task Without_an_API_key_an_Aha_link_says_to_connect_first()
    {
        using var noKey = new KvasirHarness().ConnectAha(withKey: false);
        var provider = new AhaContextProvider(noKey.Aha, noKey.AhaConnection);

        var reading = await provider.ReadLinkAsync(AhaLink, false, Ct);

        reading.Target.ShouldBeNull();
        reading.Problem.ShouldNotBeNullOrWhiteSpace();
        (await provider.IsAvailableAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task An_Aha_feature_is_read_with_its_requirements_as_one_document()
    {
        A.CallTo(() => _h.Aha.GetFeatureAsync(AhaCredential, "APP-123", A<CancellationToken>._)).Returns(Feature());

        var outcome = await Aha.FetchAsync(Item(AhaContextProvider.FeatureKind, "APP-123"), [], 60, 10_000, Ct);

        outcome.Problem.ShouldBeNull();
        var document = outcome.Documents.ShouldHaveSingleItem();
        document.Title.ShouldBe("APP-123 Delivery day");
        document.Text.ShouldBe("Feature APP-123: Delivery day\n\nRecipients want to move the day.\n\nRequirement APP-123-1: Pick a day\nAny of the next five days.");
        outcome.Link.ShouldBe(AhaLink);
    }

    [Theory]
    [InlineData("APP-123", "other")]
    [InlineData("../features", "acme")]
    [InlineData("https://evil.example/x", "acme")]
    public async Task A_stored_Aha_item_that_is_not_a_key_on_the_connected_site_is_not_requested(string reference, string site)
    {
        var outcome = await Aha.FetchAsync(Item(AhaContextProvider.FeatureKind, reference, site), [], 60, 10_000, Ct);

        outcome.Problem.ShouldNotBeNull();
        A.CallTo(_h.Aha).MustNotHaveHappened();
    }

    // ---- Azure DevOps

    [Fact]
    public async Task A_work_item_link_in_the_connected_organisation_is_read_by_its_number()
    {
        var reading = await Ado.ReadLinkAsync(AdoLink, false, Ct);

        reading.Problem.ShouldBeNull();
        reading.Target.ShouldBe(new LinkTarget(AdoContextProvider.WorkItemKind, "12", "acme", "https://dev.azure.com/acme/_workitems/edit/12"));
        A.CallTo(_h.Ado).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_work_item_in_another_organisation_is_refused()
    {
        var reading = await Ado.ReadLinkAsync("https://dev.azure.com/other/Parcels/_workitems/edit/12", false, Ct);

        reading.Target.ShouldBeNull();
        reading.Problem.ShouldBe("That is in other, but you are connected to acme. Kvasir only reads work items from the organisation you connected.");
    }

    [Fact]
    public async Task An_Azure_DevOps_link_that_is_not_a_work_item_is_explained_not_read_as_a_web_page()
    {
        var reading = await Ado.ReadLinkAsync("https://dev.azure.com/acme/Parcels/_wiki/wikis/Parcels.wiki/1/Home", false, Ct);

        reading.IsMine.ShouldBeTrue();
        reading.Problem.ShouldStartWith("Kvasir reads work items from Azure DevOps.");
    }

    [Theory]
    [InlineData("https://example.com/_workitems/edit/12")]
    [InlineData("https://acme.aha.io/features/APP-123")]
    [InlineData("12")]
    public async Task What_is_not_on_Azure_DevOps_is_left_to_the_others(string link)
    {
        (await Ado.ReadLinkAsync(link, false, Ct)).IsMine.ShouldBeFalse();
    }

    [Fact]
    public async Task A_work_item_is_read_with_the_items_under_it_one_document_each()
    {
        var child = new AdoWorkItem(13, "User Story", "New", "Pick a day", "", "", AdoClient.WorkItemLink("acme", 13), []);
        A.CallTo(() => _h.Ado.GetWorkItemAsync(AdoCredential, 12, A<CancellationToken>._)).Returns(WorkItem(child));

        var outcome = await Ado.FetchAsync(Item(AdoContextProvider.WorkItemKind, "12"), [], 60, 10_000, Ct);

        outcome.Problem.ShouldBeNull();
        outcome.Documents.Select(d => d.Title).ShouldBe(["12 Delivery day", "13 Pick a day"]);
        outcome.Documents[0].Text.ShouldBe("Feature 12: Delivery day\nState: Active\n\nRecipients want to move the day.\n\nAcceptance criteria:\nA new day is confirmed by text.");
        outcome.Documents[1].Text.ShouldBe("User Story 13: Pick a day\nState: New");
    }

    [Fact]
    public async Task A_work_item_is_cut_to_the_room_the_source_has_left()
    {
        var children = Enumerable.Range(13, 3).Select(i => new AdoWorkItem(i, "Task", "", $"Step {i}", "", "", AdoClient.WorkItemLink("acme", i), [])).ToArray();
        A.CallTo(() => _h.Ado.GetWorkItemAsync(AdoCredential, 12, A<CancellationToken>._)).Returns(WorkItem(children));

        var outcome = await Ado.FetchAsync(Item(AdoContextProvider.WorkItemKind, "12"), [], 2, 10_000, Ct);

        outcome.Documents.Count.ShouldBe(2);
        outcome.Capped.ShouldBeTrue();
    }

    [Theory]
    [InlineData("12", "other")]
    [InlineData("0", "acme")]
    [InlineData("12/../13", "acme")]
    [InlineData("https://evil.example/x", "acme")]
    public async Task A_stored_work_item_that_is_not_a_number_in_the_connected_organisation_is_not_requested(string reference, string site)
    {
        var outcome = await Ado.FetchAsync(Item(AdoContextProvider.WorkItemKind, reference, site), [], 60, 10_000, Ct);

        outcome.Problem.ShouldNotBeNull();
        A.CallTo(_h.Ado).MustNotHaveHappened();
    }

    // ---- In a source

    [Fact]
    public async Task Connected_Aha_and_Azure_DevOps_links_go_into_a_source_as_their_tool_not_as_web_pages()
    {
        A.CallTo(() => _h.Aha.GetFeatureAsync(AhaCredential, "APP-123", A<CancellationToken>._)).Returns(Feature());
        A.CallTo(() => _h.Ado.GetWorkItemAsync(AdoCredential, 12, A<CancellationToken>._)).Returns(WorkItem());
        var service = Service();
        var (source, _) = await service.CreateAsync("Parcels", null, Ct);

        (await service.AddLinkAsync(source!.Id, AhaLink, withChildren: false, Ct)).ShouldBeNull();
        (await service.AddLinkAsync(source.Id, AdoLink, withChildren: false, Ct)).ShouldBeNull();

        var items = (await _h.Sources.GetAsync(source.Id, Ct))!.Items;
        items.Select(i => i.Kind).ShouldBe([AhaContextProvider.FeatureKind, AdoContextProvider.WorkItemKind]);
        items.Select(i => service.KindName(i)).ShouldBe(["Aha feature", "Azure DevOps work item"]);
        A.CallTo(_h.Web).MustNotHaveHappened();
    }
}
