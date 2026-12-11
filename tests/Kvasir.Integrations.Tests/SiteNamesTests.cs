using Shouldly;

namespace Kvasir.Integrations.Tests;

public class SiteNamesTests
{
    [Theory]
    [InlineData("acme")]
    [InlineData("ACME")]
    [InlineData("  acme  ")]
    [InlineData("acme.aha.io")]
    [InlineData("Acme.Aha.IO")]
    [InlineData("https://acme.aha.io")]
    [InlineData("https://acme.aha.io/")]
    [InlineData("https://acme.aha.io/features/APP-123")]
    [InlineData("HTTPS://ACME.AHA.IO/anything?x=1#top")]
    [InlineData("acme.aha.io/products/APP")]
    [InlineData("https://acme.aha.io:443/features")]
    [InlineData("acme.aha.io/redirect?to=https://elsewhere.example")]
    public void Accepts_the_ways_people_write_an_aha_site(string input)
    {
        SiteNames.TryNormalize(input, AhaSite.Suffix, out var site).ShouldBeTrue();
        site.ShouldBe("acme");
    }

    [Theory]
    [InlineData("my-team", "my-team")]
    [InlineData("team42.atlassian.net", "team42")]
    [InlineData("https://my-team.atlassian.net/wiki/spaces/ABC/pages/123/Title", "my-team")]
    [InlineData("a", "a")]
    public void Accepts_atlassian_sites(string input, string expected)
    {
        SiteNames.TryNormalize(input, ConfluenceSite.Suffix, out var site).ShouldBeTrue();
        site.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    // Another host that only mentions the real one.
    [InlineData("evil.com/acme.aha.io")]
    [InlineData("https://evil.com/acme.aha.io")]
    [InlineData("acme.aha.io.evil.com")]
    [InlineData("https://acme.aha.io.evil.com/")]
    [InlineData("evilaha.io")]
    [InlineData("https://acmeaha.io")]
    [InlineData("aha.io")]
    [InlineData("https://aha.io")]
    [InlineData(".aha.io")]
    // User-info tricks.
    [InlineData("acme.aha.io@evil.com")]
    [InlineData("https://acme.aha.io@evil.com/")]
    [InlineData("https://evil.com@acme.aha.io/")]
    [InlineData("https://user:pass@acme.aha.io/")]
    [InlineData("acme@evil.com")]
    // Ports and schemes.
    [InlineData("https://acme.aha.io:8443/")]
    [InlineData("acme.aha.io:80")]
    [InlineData("http://acme.aha.io")]
    [InlineData("ftp://acme.aha.io")]
    [InlineData("javascript://acme.aha.io")]
    [InlineData("file://acme.aha.io/c$/x")]
    [InlineData("//acme.aha.io")]
    [InlineData("https:/acme.aha.io")]
    // Addresses and local names.
    [InlineData("localhost")]
    [InlineData("https://localhost")]
    [InlineData("localhost.aha.io")]
    [InlineData("127.0.0.1")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("169.254.169.254")]
    [InlineData("[::1]")]
    [InlineData("https://[::1]/")]
    // More than one label, or a label that is not a plain name.
    [InlineData("a.b.aha.io")]
    [InlineData("a.b")]
    [InlineData("-acme")]
    [InlineData("acme-")]
    [InlineData("ac me")]
    [InlineData("ac_me")]
    [InlineData("acme.aha.io.")]
    [InlineData("acme/")]
    [InlineData("acme/path")]
    [InlineData("https://acme")]
    [InlineData("acme\\.aha.io")]
    [InlineData("acme%2eaha.io")]
    [InlineData("acme\n.aha.io")]
    [InlineData("acme.aha.io\r\nHost: evil.com")]
    [InlineData("ácme")]
    [InlineData("аcme")] // Cyrillic "а"
    [InlineData("acme。aha.io")] // ideographic full stop
    public void Rejects_anything_that_is_not_exactly_one_site_on_the_suffix(string? input)
    {
        SiteNames.TryNormalize(input, AhaSite.Suffix, out var site).ShouldBeFalse();
        site.ShouldBeEmpty();
    }

    [Fact]
    public void Rejects_a_label_longer_than_dns_allows()
    {
        SiteNames.TryNormalize(new string('a', 63), AhaSite.Suffix, out _).ShouldBeTrue();
        SiteNames.TryNormalize(new string('a', 64), AhaSite.Suffix, out _).ShouldBeFalse();
    }

    [Fact]
    public void A_site_on_one_suffix_is_not_a_site_on_the_other()
    {
        SiteNames.TryNormalize("acme.atlassian.net", AhaSite.Suffix, out _).ShouldBeFalse();
        SiteNames.TryNormalize("https://acme.aha.io", ConfluenceSite.Suffix, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("io")]
    [InlineData("localhost")]
    [InlineData(".example.com")]
    [InlineData("example.com.")]
    [InlineData("example..com")]
    [InlineData("Example.com")]
    [InlineData("example.com/path")]
    [InlineData("example.com:443")]
    [InlineData("https://example.com")]
    [InlineData("user@example.com")]
    [InlineData("*.example.com")]
    [InlineData("-example.com")]
    [InlineData("exämple.com")]
    public void A_suffix_must_be_two_or_more_plain_lower_case_labels(string value) =>
        Should.Throw<ArgumentException>(() => new SiteSuffix(value));

    [Fact]
    public void A_suffix_keeps_requests_on_its_own_hosts()
    {
        var suffix = new SiteSuffix("tools.example.com");

        suffix.Value.ShouldBe("tools.example.com");
        suffix.ToString().ShouldBe("tools.example.com");
        SiteNames.TryNormalize("https://acme.tools.example.com/x", suffix, out var site).ShouldBeTrue();
        site.ShouldBe("acme");
        SiteNames.TryNormalize("acme.example.com", suffix, out _).ShouldBeFalse();
        SiteNames.TryNormalize("acme.tools.example.com.evil.com", suffix, out _).ShouldBeFalse();
        SiteNames.TryNormalize("acme", null!, out _).ShouldBeFalse();
    }

    /// <summary>
    /// Only this project can make a suffix. If that changed, a host could be built from a suffix
    /// that a user, a page or a file supplied.
    /// </summary>
    [Fact]
    public void Only_this_project_can_make_a_suffix()
    {
        typeof(SiteSuffix).GetConstructors().ShouldBeEmpty("SiteSuffix has no public constructor");
        typeof(SiteSuffix).IsSealed.ShouldBeTrue();
        typeof(SiteSuffix).GetProperties().ShouldAllBe(p => p.SetMethod == null);
    }
}
