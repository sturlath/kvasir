using Shouldly;

namespace Kvasir.Integrations.Tests;

public class ConfluenceLinksTests
{
    [Theory]
    [InlineData("123456", "123456")]
    [InlineData("  123456  ", "123456")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456/Planning+page", "123456")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456", "123456")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456/Title?focusedCommentId=99#comment-99", "123456")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/folder/987654", "987654")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/folder/987654?atlOrigin=abc", "987654")]
    [InlineData("https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=555", "555")]
    [InlineData("https://acme.atlassian.net/wiki/pages/viewpage.action?spaceKey=OPS&pageId=555&x=1", "555")]
    [InlineData("acme.atlassian.net/wiki/spaces/OPS/pages/42/T", "42")]
    [InlineData("HTTPS://Acme.Atlassian.Net/wiki/spaces/OPS/pages/42/T", "42")]
    public void Finds_the_id_in_an_id_or_a_confluence_link(string input, string expected)
    {
        ConfluenceLinks.TryParseContentId(input, out var id).ShouldBeTrue();
        id.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("12a")]
    [InlineData("-12")]
    [InlineData("12.5")]
    [InlineData("123456789012345678901")]
    // Other hosts, however much they look like the real one.
    [InlineData("https://evil.example/wiki/spaces/OPS/pages/123456/T")]
    [InlineData("https://acme.atlassian.net.evil.example/wiki/spaces/OPS/pages/123456")]
    [InlineData("https://acme.atlassian.net@evil.example/wiki/spaces/OPS/pages/123456")]
    [InlineData("https://evil.example/?u=https://acme.atlassian.net/wiki/spaces/OPS/pages/123456")]
    [InlineData("http://acme.atlassian.net/wiki/spaces/OPS/pages/123456")]
    [InlineData("https://acme.atlassian.net:8443/wiki/spaces/OPS/pages/123456")]
    [InlineData("https://acme.aha.io/wiki/spaces/OPS/pages/123456")]
    // On the right host but with no id to find.
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/overview")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/abc/T")]
    [InlineData("https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=abc")]
    [InlineData("https://acme.atlassian.net/wiki/pages/viewpage.action?notPageId=5")]
    [InlineData("acme")]
    public void Refuses_everything_else(string? input)
    {
        ConfluenceLinks.TryParseContentId(input, out var id).ShouldBeFalse();
        id.ShouldBeEmpty();
        ConfluenceLinks.TryParse(input, out var link).ShouldBeFalse();
        link.ShouldBeNull();
    }

    [Theory]
    // The title, the query and the fragment are left out; the site is in lower case.
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456/Planning+page", "acme", "123456", "https://acme.atlassian.net/wiki/spaces/OPS/pages/123456")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456/Title?focusedCommentId=99#comment-99", "acme", "123456", "https://acme.atlassian.net/wiki/spaces/OPS/pages/123456")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/folder/987654?atlOrigin=abc", "acme", "987654", "https://acme.atlassian.net/wiki/spaces/OPS/folder/987654")]
    [InlineData("HTTPS://Acme.Atlassian.Net/wiki/spaces/OPS/pages/42/T", "acme", "42", "https://acme.atlassian.net/wiki/spaces/OPS/pages/42")]
    [InlineData("other-team.atlassian.net/wiki/spaces/OPS/pages/42/T", "other-team", "42", "https://other-team.atlassian.net/wiki/spaces/OPS/pages/42")]
    [InlineData("https://acme.atlassian.net/wiki/pages/viewpage.action?spaceKey=OPS&pageId=555&x=1", "acme", "555", "https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=555")]
    // A personal space has a "~" in its key, which needs no escaping.
    [InlineData("https://acme.atlassian.net/wiki/spaces/~7120abc/pages/77/Notes", "acme", "77", "https://acme.atlassian.net/wiki/spaces/~7120abc/pages/77")]
    // A path that would need escaping is not copied; the link is rebuilt from the site and the id.
    [InlineData("https://acme.atlassian.net/wiki/spaces/O%20PS/pages/77/Notes", "acme", "77", "https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=77")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/O'PS/pages/77", "acme", "77", "https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=77")]
    public void A_link_says_which_site_it_is_on_and_is_kept_without_its_title(string input, string site, string id, string cleaned)
    {
        ConfluenceLinks.TryParse(input, out var link).ShouldBeTrue();

        link.ShouldBe(new ConfluenceLink(site, id, cleaned));
    }

    [Fact]
    public void A_bare_id_has_no_site_and_no_link()
    {
        ConfluenceLinks.TryParse(" 123456 ", out var link).ShouldBeTrue();

        link.ShouldBe(new ConfluenceLink(null, "123456", null));
    }

    [Theory]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456")]
    [InlineData("https://acme.atlassian.net/wiki/spaces/OPS/folder/987654")]
    [InlineData("https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=555")]
    public void A_cleaned_link_reads_back_as_itself(string cleaned)
    {
        ConfluenceLinks.TryParse(cleaned, out var link).ShouldBeTrue();

        link.Link.ShouldBe(cleaned);
    }

    [Fact]
    public void A_link_made_from_a_site_and_an_id_reads_back_as_both()
    {
        var made = ConfluenceLinks.LinkFor("Acme", "555");

        made.ShouldBe("https://acme.atlassian.net/wiki/pages/viewpage.action?pageId=555");
        ConfluenceLinks.TryParse(made, out var link).ShouldBeTrue();
        link.ShouldBe(new ConfluenceLink("acme", "555", made));
    }

    [Theory]
    [InlineData("acme", "12a")]
    [InlineData("acme", "")]
    [InlineData("acme", "5/../6")]
    [InlineData("evil.example", "5")]
    [InlineData("acme.atlassian.net.evil.example", "5")]
    [InlineData("", "5")]
    public void No_link_is_made_from_a_site_or_an_id_that_is_not_one(string site, string id) =>
        Should.Throw<ArgumentException>(() => ConfluenceLinks.LinkFor(site, id));
}
