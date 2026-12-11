using FakeItEasy;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.AzureDevOps;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>The Azure DevOps module: its connection, reading a work item by its link, and what Kvasir starts a feature from.</summary>
public sealed class AdoImportTests : IDisposable
{
    private const string Link = "https://dev.azure.com/acme/Parcels/_workitems/edit/12";

    private readonly KvasirHarness _h = new KvasirHarness().ConnectAdo();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AdoWorkItem Item(string title = "Parcel reminders", params AdoWorkItem[] children) =>
        new(12, "Feature", "Active", title, "Couriers wait at the door.", "A text is sent a day before.", AdoClient.WorkItemLink("acme", 12), children);

    // ---- The connection

    [Fact]
    public async Task Reading_is_offered_once_an_organisation_and_a_token_are_saved_and_checking_sends_nothing()
    {
        (await _h.AdoImport.IsAvailableAsync(Ct)).ShouldBeTrue();
        (await _h.AdoConnection.StatusAsync(Ct)).ShouldBe(new ConnectionStatus(true));
        (await _h.AdoConnection.CredentialAsync(Ct)).Credential.ShouldBe(new AdoCredential("acme", KvasirHarness.AdoToken));
        A.CallTo(_h.Ado).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an organisation!")]
    [InlineData("https://evil.example/acme")]
    public async Task Without_a_usable_organisation_it_is_not_connected(string? organization)
    {
        _h.Settings.Current.Set(AdoSettings.OrganizationKey, organization);

        (await _h.AdoConnection.StatusAsync(Ct)).Connected.ShouldBeFalse();
        (await _h.AdoImport.IsAvailableAsync(Ct)).ShouldBeFalse();
        (await _h.AdoConnection.CredentialAsync(Ct)).Problem
            .ShouldBe("Azure DevOps isn't connected yet. Open Settings and enter your organisation and a personal access token.");
    }

    [Fact]
    public async Task An_organisation_saved_as_a_link_is_read_as_its_name()
    {
        _h.Settings.Current.Set(AdoSettings.OrganizationKey, "https://dev.azure.com/Acme/Parcels");

        (await _h.AdoConnection.CredentialAsync(Ct)).Credential!.Organization.ShouldBe("acme");
    }

    [Fact]
    public async Task Without_a_token_it_is_connected_but_says_reading_is_off()
    {
        using var noToken = new KvasirHarness().ConnectAdo(withToken: false);

        (await noToken.AdoConnection.StatusAsync(Ct)).Note.ShouldBe("No personal access token is saved, so Kvasir can't read work items.");
        (await noToken.AdoImport.IsAvailableAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_token_that_can_no_longer_be_read_is_asked_for_again()
    {
        TestSecrets.Set(_h.Secrets, AdoSettings.TokenSecret, new SecretRead(null, Unreadable: true));

        (await _h.AdoConnection.StatusAsync(Ct)).Note.ShouldStartWith("Your saved personal access token can't be read any more.");
        (await _h.AdoImport.IsAvailableAsync(Ct)).ShouldBeFalse();
    }

    // ---- Reading

    [Theory]
    [InlineData(Link, true)]
    [InlineData("https://acme.visualstudio.com/Parcels/_workitems/edit/12", true)]
    [InlineData("https://dev.azure.com/acme/Parcels/_boards/board/t/Team/Stories?workitem=12", true)]
    [InlineData("http://dev.azure.com/acme/Parcels/_workitems/edit/12", false)]
    [InlineData("https://acme.aha.io/features/APP-12", false)]
    [InlineData("12", false)]
    [InlineData("Parcel reminders", false)]
    public void Only_a_work_item_link_is_recognised(string input, bool recognised) =>
        _h.AdoImport.Recognises(input).ShouldBe(recognised);

    [Fact]
    public async Task A_link_is_read_from_the_connected_organisation_by_its_number()
    {
        A.CallTo(() => _h.Ado.GetWorkItemAsync(A<AdoCredential>._, 12, A<CancellationToken>._)).Returns(Item());

        var read = await _h.AdoImport.ReadAsync("https://ACME.visualstudio.com/Parcels/_workitems/edit/12", Ct);

        read.Idea.ShouldNotBeNull().Title.ShouldBe("Parcel reminders");
        A.CallTo(() => _h.Ado.GetWorkItemAsync(new AdoCredential("acme", KvasirHarness.AdoToken), 12, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_link_to_another_organisation_is_refused_and_nothing_is_read()
    {
        var read = await _h.AdoImport.ReadAsync("https://dev.azure.com/other/Parcels/_workitems/edit/12", Ct);

        read.Idea.ShouldBeNull();
        read.Problem.ShouldBe("That is in other, but you are connected to acme. Kvasir only reads work items from the organisation you connected.");
        A.CallTo(_h.Ado).MustNotHaveHappened();
    }

    [Fact]
    public async Task What_Azure_DevOps_says_when_it_fails_is_passed_on()
    {
        A.CallTo(() => _h.Ado.GetWorkItemAsync(A<AdoCredential>._, 12, A<CancellationToken>._))
            .ThrowsAsync(new IntegrationException(IntegrationFailure.NotFound, "Azure DevOps couldn't find work item 12."));

        var read = await _h.AdoImport.ReadAsync(Link, Ct);

        read.Idea.ShouldBeNull();
        read.Problem.ShouldBe("Azure DevOps couldn't find work item 12.");
    }

    [Fact]
    public async Task Something_that_is_not_a_work_item_link_is_refused_without_a_call()
    {
        var read = await _h.AdoImport.ReadAsync("https://dev.azure.com/acme/Parcels/_git/repo", Ct);

        read.Problem.ShouldNotBeNull().ShouldStartWith("That doesn't look like a link to a work item.");
        A.CallTo(_h.Ado).MustNotHaveHappened();
    }

    // ---- What a feature starts from

    [Fact]
    public void The_work_item_and_the_items_under_it_become_texts_to_cite()
    {
        var child = new AdoWorkItem(13, "User Story", "New", "Scan at the door", "The courier scans.", "", AdoClient.WorkItemLink("acme", 13), []);
        var untyped = new AdoWorkItem(14, "", "", "No type", "", "", AdoClient.WorkItemLink("acme", 14), []);

        var idea = AdoImport.ToIdea(Item(children: [child, untyped]));

        idea.What.ShouldBe("work item 12 from Azure DevOps");
        idea.Link.ShouldBe("https://dev.azure.com/acme/_workitems/edit/12");
        idea.ModuleData.ShouldNotBeNull()[AdoSettings.WorkItemExtra].ShouldBe("12");
        idea.PickedUpBy.ShouldBeNull("who checks it is chosen on the page");
        idea.Texts.Select(t => (t.Title, t.Origin)).ShouldBe(
        [
            ("Work item", "Azure DevOps 12"),
            ("Description", "Azure DevOps 12"),
            ("Acceptance criteria", "Azure DevOps 12"),
            ("User Story: Scan at the door", "Azure DevOps 13"),
            ("Child: No type", "Azure DevOps 14"),
        ]);
        idea.Texts[0].Text.ShouldBe("Feature 12: Parcel reminders\nState: Active");
        idea.Texts[3].Text.ShouldBe("User Story 13: Scan at the door\nState: New\nThe courier scans.");
        idea.Texts[4].Text.ShouldBe("Work item 14: No type");
    }

    [Fact]
    public void A_work_item_without_a_title_is_named_by_its_number()
    {
        AdoImport.ToIdea(Item(title: "  ")).Title.ShouldBe("Work item 12");
    }

    [Fact]
    public async Task A_feature_picked_up_from_a_work_item_holds_its_texts_only_as_material()
    {
        var session = await _h.Importer.CreateAsync(AdoImport.ToIdea(Item()) with { PickedUpBy = Core.Model.PickedUpRole.Author }, Ct);

        var stored = await _h.StoredAsync(session.Slug);
        stored.Materials.Count.ShouldBe(3);
        stored.Items.ShouldAllBe(i => i.Field == Core.Model.HeaderField.FeatureLink);
        _h.BriefOnDisk(session.Slug).ShouldNotContain("Couriers wait");
        A.CallTo(_h.Model).MustNotHaveHappened();
    }
}
