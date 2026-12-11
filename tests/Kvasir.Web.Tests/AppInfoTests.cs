using Kvasir.Web.Hosting;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>What About shows comes from the build: the version, the commit, and where the source is.</summary>
public sealed class AppInfoTests
{
    [Fact]
    public void The_version_and_a_short_commit_are_read_from_what_the_build_writes()
    {
        var info = AppInfo.From("0.1.0+1812DB3F2A9C4E5B6D7A8F9E0C1B2A3D4E5F6071", "https://example.org/someone/kvasir");

        info.Version.ShouldBe("0.1.0");
        info.Commit.ShouldBe("1812db3");
        info.RepositoryUrl.ShouldBe("https://example.org/someone/kvasir");
    }

    [Theory]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("0.2.0-beta.1", "0.2.0-beta.1")]
    [InlineData("0.1.0+local", "0.1.0")]
    [InlineData("0.1.0+12ab", "0.1.0")]
    [InlineData("0.1.0+1812db3.dirty", "0.1.0")]
    public void A_build_that_knows_no_commit_shows_the_version_alone(string written, string version)
    {
        var info = AppInfo.From(written, null);

        info.Version.ShouldBe(version);
        info.Commit.ShouldBeNull();
        info.RepositoryUrl.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_build_with_no_version_says_so(string? written) =>
        AppInfo.From(written, null).Version.ShouldBe("unknown");

    [Theory]
    [InlineData("http://example.org/someone/kvasir")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:secret@example.org/kvasir")]
    [InlineData("example.org/kvasir")]
    public void An_address_that_is_not_plain_https_is_never_a_link(string address) =>
        AppInfo.From("0.1.0", address).RepositoryUrl.ShouldBeNull();

    [Fact]
    public void This_build_has_a_version_and_an_https_address_for_its_source()
    {
        var info = AppInfo.From(typeof(AppInfo).Assembly);

        info.Version.ShouldMatch(@"^\d+\.\d+\.\d+");
        info.RepositoryUrl.ShouldNotBeNull().ShouldStartWith("https://");
    }
}
