using System.Net;
using Kvasir.Integrations.Web;
using Shouldly;

namespace Kvasir.Integrations.Tests;

/// <summary>
/// The address guard of the public web page reader: what a pasted link must look like, and which
/// addresses a connection may be made to.
/// </summary>
public sealed class WebAddressTests
{
    [Theory]
    [InlineData("https://example.org/guide", "https://example.org/guide")]
    [InlineData("  https://example.org/guide#part-2  ", "https://example.org/guide")]
    [InlineData("https://example.org:443/a?b=c", "https://example.org/a?b=c")]
    [InlineData("https://EXAMPLE.org", "https://example.org/")]
    [InlineData("https://93.184.215.14/", "https://93.184.215.14/")]
    [InlineData("https://[2606:2800:21f:cb07:6820:80da:af6b:8b2c]/", "https://[2606:2800:21f:cb07:6820:80da:af6b:8b2c]/")]
    public void A_public_https_link_is_kept_without_its_fragment(string link, string expected)
    {
        WebAddress.TryNormalize(link, out var address, out var problem).ShouldBeTrue(problem);
        address!.ToString().ShouldBe(expected);
    }

    [Theory]
    [InlineData(null, "Paste a link first.")]
    [InlineData("   ", "Paste a link first.")]
    [InlineData("example.org/guide", "That isn't a link Kvasir can read.")]
    [InlineData("http://example.org/guide", "Kvasir reads links that start with https://.")]
    [InlineData("ftp://example.org/guide", "Kvasir reads links that start with https://.")]
    [InlineData("file:///C:/notes/guide.html", "Kvasir reads links that start with https://.")]
    [InlineData("https://example.org:8443/guide", "Kvasir only reads ordinary https links")]
    [InlineData("https://user:secret@example.org/guide", "Kvasir only reads ordinary https links")]
    [InlineData("https://localhost/", WebAddress.PrivateAddress)]
    [InlineData("https://kvasir.localhost/", WebAddress.PrivateAddress)]
    [InlineData("https://127.0.0.1/", WebAddress.PrivateAddress)]
    [InlineData("https://2130706433/", WebAddress.PrivateAddress)]
    [InlineData("https://10.1.2.3/wiki", WebAddress.PrivateAddress)]
    [InlineData("https://192.168.0.1/", WebAddress.PrivateAddress)]
    [InlineData("https://169.254.169.254/latest/meta-data/", WebAddress.PrivateAddress)]
    [InlineData("https://[::1]/", WebAddress.PrivateAddress)]
    [InlineData("https://[::ffff:10.0.0.1]/", WebAddress.PrivateAddress)]
    [InlineData("https://[fd00::1]/", WebAddress.PrivateAddress)]
    public void Anything_else_is_refused_with_a_reason(string? link, string start)
    {
        WebAddress.TryNormalize(link, out var address, out var problem).ShouldBeFalse();
        address.ShouldBeNull();
        problem.ShouldNotBeNull().ShouldStartWith(start);
    }

    [Fact]
    public void A_very_long_link_is_refused()
    {
        WebAddress.TryNormalize("https://example.org/" + new string('a', 2100), out _, out var problem).ShouldBeFalse();
        problem!.ShouldStartWith("That isn't a link Kvasir can read.");
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("10.0.0.1")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.254")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.0.0.8")]
    [InlineData("192.0.2.1")]
    [InlineData("192.88.99.1")]
    [InlineData("192.168.1.1")]
    [InlineData("198.18.0.1")]
    [InlineData("198.19.255.255")]
    [InlineData("198.51.100.1")]
    [InlineData("203.0.113.1")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fec0::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("ff02::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:192.168.1.1")]
    [InlineData("2001:db8::1")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("2002:a00:1::1")]
    [InlineData("100::1")]
    public void An_address_that_is_not_on_the_public_internet_is_refused(string address) =>
        WebAddress.IsPublic(IPAddress.Parse(address)).ShouldBeFalse();

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    [InlineData("93.184.215.14")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.1")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.1")]
    [InlineData("223.255.255.254")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2a00:1450:4001::200e")]
    public void A_public_address_is_allowed(string address) =>
        WebAddress.IsPublic(IPAddress.Parse(address)).ShouldBeTrue();
}
