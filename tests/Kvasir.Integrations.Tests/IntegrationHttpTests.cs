using System.Net;
using Shouldly;

namespace Kvasir.Integrations.Tests;

public class IntegrationHttpTests
{
    [Fact]
    public void The_handler_never_follows_redirects_keeps_no_cookies_and_sends_no_ambient_credentials()
    {
        using var handler = IntegrationHttp.CreateHandler();

        handler.AllowAutoRedirect.ShouldBeFalse();
        handler.UseCookies.ShouldBeFalse();
        handler.Credentials.ShouldBeNull();
        handler.DefaultProxyCredentials.ShouldBeNull();
        handler.PreAuthenticate.ShouldBeFalse();
    }

    [Fact]
    public void The_handler_limits_connect_time_and_header_size_and_unpacks_compressed_answers()
    {
        using var handler = IntegrationHttp.CreateHandler();

        handler.ConnectTimeout.ShouldBe(TimeSpan.FromSeconds(10));
        handler.AutomaticDecompression.ShouldBe(DecompressionMethods.All);
        handler.MaxResponseHeadersLength.ShouldBeLessThanOrEqualTo(64);
    }

    [Fact]
    public void Each_call_gets_its_own_handler()
    {
        using var first = IntegrationHttp.CreateHandler();
        using var second = IntegrationHttp.CreateHandler();

        first.ShouldNotBeSameAs(second);
    }

    [Theory]
    [InlineData("/api/v1/me", true)]
    [InlineData("/wiki/api/v2/pages/1?body-format=storage", true)]
    [InlineData("", false)]
    [InlineData("api/v1/me", false)]
    [InlineData("//evil.example/x", false)]
    [InlineData("@evil.example/x", false)]
    [InlineData(".evil.example/x", false)]
    [InlineData(":8443/x", false)]
    [InlineData("/x\\y", false)]
    [InlineData("/x y", false)]
    [InlineData("/x\r\nHost: evil.example", false)]
    public void A_request_address_is_only_built_from_a_path_and_always_stays_on_the_host(string pathAndQuery, bool expected)
    {
        var built = ProviderHttp.TryBuildUri("acme.aha.io", pathAndQuery, out var uri);

        built.ShouldBe(expected);
        if (built)
        {
            uri.ShouldNotBeNull();
            uri.Scheme.ShouldBe("https");
            uri.Host.ShouldBe("acme.aha.io");
            uri.PathAndQuery.ShouldBe(pathAndQuery);
        }
    }

    [Theory]
    [InlineData("https://acme.aha.io/x", true)]
    [InlineData("https://ACME.aha.io/x", true)]
    [InlineData("http://acme.aha.io/x", false)]
    [InlineData("https://acme.aha.io:8443/x", false)]
    [InlineData("https://user@acme.aha.io/x", false)]
    [InlineData("https://acme.aha.io.evil.example/x", false)]
    [InlineData("https://evil.example/acme.aha.io", false)]
    public void Only_https_on_exactly_the_host_counts_as_on_the_host(string address, bool expected) =>
        ProviderHttp.IsOnHost(new Uri(address), "acme.aha.io").ShouldBe(expected);
}
