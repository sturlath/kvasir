using FakeItEasy;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// Picking up a feature from a Confluence page by its link. Only a page on the site the user
/// connected is read, with their own token; the pasted link itself is never requested.
/// </summary>
public sealed class ConfluenceImportTests : IDisposable
{
    private const string PageLink = "https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Parcel+reminders";

    private readonly KvasirHarness _h = new KvasirHarness().ConnectConfluence();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ConfluenceImport Import => new(_h.Confluence, _h.ConfluenceConnection);

    private void PageIs(string id, string title, string html) =>
        A.CallTo(() => _h.Confluence.GetPageAsync(A<ConfluenceCredential>._, id, A<CancellationToken>._))
            .Returns(new ConfluencePage(id, title, "55", null, 1, html, new Uri($"https://acme.atlassian.net/wiki/spaces/OPS/pages/{id}")));

    [Fact]
    public async Task A_page_on_the_connected_site_is_read_as_material_with_its_link()
    {
        PageIs("111", "Parcel reminders", "<h2>Problem</h2><p>Recipients forget their parcels.</p>");

        var read = await Import.ReadAsync(PageLink, Ct);

        var idea = read.Idea.ShouldNotBeNull();
        idea.Title.ShouldBe("Parcel reminders");
        idea.What.ShouldBe("the page “Parcel reminders” from Confluence");
        idea.Link.ShouldBe("https://acme.atlassian.net/wiki/spaces/OPS/pages/111");
        var text = idea.Texts.ShouldHaveSingleItem();
        text.Text.ShouldNotBeNull().ShouldContain("Recipients forget their parcels.");
        text.Text.ShouldNotContain("<p>");
        A.CallTo(() => _h.Confluence.GetPageAsync(new ConfluenceCredential("acme", "requester@example.com", KvasirHarness.ConfluenceToken), "111", A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_page_on_another_site_is_refused_and_never_read()
    {
        var other = "https://other.atlassian.net/wiki/spaces/OPS/pages/111";

        Import.Recognises(other).ShouldBeTrue();
        var read = await Import.ReadAsync(other, Ct);

        read.Idea.ShouldBeNull();
        read.Problem.ShouldNotBeNull().ShouldStartWith("That is on other.atlassian.net, but you are connected to acme.atlassian.net.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/overview")]
    [InlineData("https://acme.atlassian.net/jira/software/projects/OPS")]
    public async Task A_link_on_the_site_that_is_not_a_page_is_the_modules_to_explain_and_reads_nothing(string link)
    {
        Import.Recognises(link).ShouldBeFalse();
        Import.IsOnSite(link).ShouldBeTrue();

        var read = await Import.ReadAsync(link, Ct);

        read.Problem.ShouldNotBeNull().ShouldStartWith("That doesn't look like a link to a page.");
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_page_link_whose_title_has_letters_beyond_ascii_is_still_the_modules_and_never_a_web_page()
    {
        var link = "https://other.atlassian.net/wiki/spaces/OPS/pages/111/Ændringer";
        var web = A.Fake<IIdeaImport>();
        A.CallTo(() => web.Id).Returns(WebPageImport.ImportId);

        Import.IsOnSite(link).ShouldBeTrue();
        var read = await FeaturePickUp.ReadAsync(link, [Import, web], new HashSet<string> { WebPageImport.ImportId }, Ct);

        read.Problem.ShouldBe(FeaturePickUp.NotConnected("Confluence"));
        A.CallTo(() => web.ReadAsync(A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("111")]
    [InlineData("Parcel reminders")]
    [InlineData("https://example.org/wiki/pages/111")]
    public void A_bare_number_or_another_site_is_not_taken_for_a_page(string input)
    {
        Import.Recognises(input).ShouldBeFalse();
        Import.IsOnSite(input).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_a_token_it_is_not_available_and_a_page_link_says_how_to_connect()
    {
        TestSecrets.Set(_h.Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(null));

        (await Import.IsAvailableAsync(Ct)).ShouldBeFalse();
        var read = await FeaturePickUp.ReadAsync(PageLink, [Import], new HashSet<string>(), Ct);

        read.Problem.ShouldBe(FeaturePickUp.NotConnected("Confluence"));
        A.CallTo(_h.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_page_Confluence_does_not_return_says_so()
    {
        A.CallTo(() => _h.Confluence.GetPageAsync(A<ConfluenceCredential>._, "111", A<CancellationToken>._)).Returns((ConfluencePage?)null);

        var read = await Import.ReadAsync(PageLink, Ct);

        read.Problem.ShouldBe("Confluence has no page there that you can open.");
    }
}
