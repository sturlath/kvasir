using Shouldly;

namespace Kvasir.Integrations.Tests;

/// <summary>Reading the organisation and the work item number out of what a user typed or pasted. Nothing is requested.</summary>
public sealed class AdoLinksTests
{
    [Theory]
    [InlineData("acme", "acme")]
    [InlineData(" Acme ", "acme")]
    [InlineData("acme-parcels-2", "acme-parcels-2")]
    [InlineData("dev.azure.com/acme", "acme")]
    [InlineData("https://dev.azure.com/Acme/Parcels/_boards", "acme")]
    [InlineData("https://dev.azure.com:443/acme", "acme")]
    [InlineData("acme.visualstudio.com", "acme")]
    [InlineData("https://acme.visualstudio.com/Parcels", "acme")]
    public void An_organisation_is_read_from_its_name_or_a_link(string input, string expected)
    {
        AdoOrganization.TryNormalize(input, out var organization).ShouldBeTrue();
        organization.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-acme")]
    [InlineData("acme-")]
    [InlineData("ac me")]
    [InlineData("acme_parcels")]
    [InlineData("äcme")]
    [InlineData("acme\\x")]
    [InlineData("http://dev.azure.com/acme")]
    [InlineData("ftp://dev.azure.com/acme")]
    [InlineData("https://dev.azure.com")]
    [InlineData("https://dev.azure.com/")]
    [InlineData("https://dev.azure.com:8443/acme")]
    [InlineData("https://user@dev.azure.com/acme")]
    [InlineData("https://dev.azure.com.evil.example/acme")]
    [InlineData("https://evil.example/dev.azure.com/acme")]
    [InlineData("https://acme.visualstudio.com.evil.example")]
    [InlineData("https://a.b.visualstudio.com")]
    [InlineData("https://visualstudio.com")]
    [InlineData("https://dev.azure.com/acme%2F..")]
    [InlineData("https://acme.aha.io")]
    public void Anything_else_is_refused_as_an_organisation(string? input) =>
        AdoOrganization.TryNormalize(input, out _).ShouldBeFalse();

    [Fact]
    public void An_organisation_name_is_at_most_fifty_characters()
    {
        AdoOrganization.TryNormalize(new string('a', 50), out _).ShouldBeTrue();
        AdoOrganization.TryNormalize(new string('a', 51), out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/12", "acme", 12)]
    [InlineData("  https://dev.azure.com/acme/Parcels/_workitems/edit/12/  ", "acme", 12)]
    [InlineData("https://dev.azure.com/ACME/My%20Project/_workitems/edit/4567?src=WorkItemMention", "acme", 4567)]
    [InlineData("https://acme.visualstudio.com/Parcels/_workitems/edit/12", "acme", 12)]
    [InlineData("https://dev.azure.com/acme/Parcels/_boards/board/t/Team/Stories?workitem=99", "acme", 99)]
    [InlineData("https://dev.azure.com/acme/Parcels/_backlogs/backlog/Team/Features?view=x&workItem=7", "acme", 7)]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/2147483647", "acme", 2147483647)]
    public void A_work_item_link_gives_its_organisation_and_number(string input, string organization, int id)
    {
        AdoLinks.TryParse(input, out var link).ShouldBeTrue();
        link.ShouldBe(new AdoLink(organization, id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("#12")]
    [InlineData("dev.azure.com/acme/Parcels/_workitems/edit/12")]
    [InlineData("http://dev.azure.com/acme/Parcels/_workitems/edit/12")]
    [InlineData("https://evil.example/acme/Parcels/_workitems/edit/12")]
    [InlineData("https://dev.azure.com.evil.example/acme/Parcels/_workitems/edit/12")]
    [InlineData("https://user@dev.azure.com/acme/Parcels/_workitems/edit/12")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/0")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/-3")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/12a")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/１２")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/2147483648")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/12345678901")]
    [InlineData("https://dev.azure.com/acme/Parcels/_workitems/edit/12%2F..")]
    [InlineData("https://dev.azure.com/acme/Parcels/_git/repo?workitem=x")]
    [InlineData("https://dev.azure.com/acme/Parcels/_git/repo")]
    [InlineData("https://acme.aha.io/features/APP-12")]
    public void Anything_else_is_not_a_work_item_link(string? input) =>
        AdoLinks.TryParse(input, out _).ShouldBeFalse();
}
