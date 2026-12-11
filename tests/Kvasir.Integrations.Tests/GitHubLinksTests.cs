using Shouldly;

namespace Kvasir.Integrations.Tests;

/// <summary>Reading a pasted github.com link into checked parts, and building the link back from them.</summary>
public sealed class GitHubLinksTests
{
    [Theory]
    [InlineData("https://github.com/acme/parcels", GitHubLinkKind.Repository, null, null, null)]
    [InlineData("https://github.com/acme/parcels/", GitHubLinkKind.Repository, null, null, null)]
    [InlineData("https://www.github.com/acme/parcels.git", GitHubLinkKind.Repository, null, null, null)]
    [InlineData("  https://GitHub.com/acme/parcels?tab=readme  ", GitHubLinkKind.Repository, null, null, null)]
    [InlineData("https://github.com/acme/parcels/issues/42", GitHubLinkKind.Issue, 42, null, null)]
    [InlineData("https://github.com/acme/parcels/issues/42#issuecomment-1", GitHubLinkKind.Issue, 42, null, null)]
    [InlineData("https://github.com/acme/parcels/pull/7", GitHubLinkKind.PullRequest, 7, null, null)]
    [InlineData("https://github.com/acme/parcels/pull/7/files", GitHubLinkKind.PullRequest, 7, null, null)]
    [InlineData("https://github.com/acme/parcels/blob/main/docs/lockers.md", GitHubLinkKind.File, null, "main", "docs/lockers.md")]
    [InlineData("https://github.com/acme/parcels/blob/v1.2.0/README.md#usage", GitHubLinkKind.File, null, "v1.2.0", "README.md")]
    [InlineData("https://github.com/acme/parcels/blob/main/docs/Locker%20sizes.md", GitHubLinkKind.File, null, "main", "docs/Locker sizes.md")]
    [InlineData("https://github.com/acme/parcels/tree/main/docs", GitHubLinkKind.Folder, null, "main", "docs")]
    [InlineData("https://github.com/acme/parcels/tree/main", GitHubLinkKind.Folder, null, "main", "")]
    public void A_link_to_something_Kvasir_reads_is_taken_apart(string input, GitHubLinkKind kind, int? number, string? gitRef, string? path)
    {
        GitHubLinks.TryParse(input, out var link).ShouldBeTrue();

        link!.Kind.ShouldBe(kind);
        link.Owner.ShouldBe("acme");
        link.Repository.ShouldBe("parcels");
        link.Number.ShouldBe(number);
        link.Ref.ShouldBe(gitRef);
        link.Path.ShouldBe(path);
        GitHubLinks.IsOnSite(input).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("acme/parcels")]
    [InlineData("http://github.com/acme/parcels")]
    [InlineData("https://github.com:8443/acme/parcels")]
    [InlineData("https://user:secret@github.com/acme/parcels")]
    [InlineData("https://gist.github.com/acme/abc")]
    [InlineData("https://github.com.evil.example/acme/parcels")]
    [InlineData("https://evil.example/github.com/acme/parcels")]
    [InlineData("https://raw.githubusercontent.com/acme/parcels/main/README.md")]
    public void A_link_that_is_not_on_github_com_is_not_GitHubs(string? input)
    {
        GitHubLinks.IsOnSite(input).ShouldBeFalse();
        GitHubLinks.TryParse(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("https://github.com/acme")]
    [InlineData("https://github.com/settings/tokens")]
    [InlineData("https://github.com/orgs/acme/projects")]
    [InlineData("https://github.com/-acme/parcels")]
    [InlineData("https://github.com/ac--me/parcels")]
    [InlineData("https://github.com/acme/..")]
    [InlineData("https://github.com/acme/parcels/issues")]
    [InlineData("https://github.com/acme/parcels/issues/0")]
    [InlineData("https://github.com/acme/parcels/issues/abc")]
    [InlineData("https://github.com/acme/parcels/issues/9999999999")]
    [InlineData("https://github.com/acme/parcels/blob/main")]
    [InlineData("https://github.com/acme/parcels/blob/main/a%2Fb.md")]
    [InlineData("https://github.com/acme/parcels/blob/main/a%5Cb.md")]
    [InlineData("https://github.com/acme/parcels/blob/ma..in/README.md")]
    [InlineData("https://github.com/acme/parcels/blob/ma%40in/README.md")]
    [InlineData("https://github.com/acme/parcels/actions")]
    [InlineData("https://github.com/acme/parcels/wiki/Home")]
    public void A_github_com_link_Kvasir_does_not_read_is_refused(string input)
    {
        GitHubLinks.IsOnSite(input).ShouldBeTrue();
        GitHubLinks.TryParse(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("https://github.com/acme/parcels/blob/main/docs/%2E%2E/secret.md", "secret.md")]
    [InlineData("https://github.com/acme/parcels/blob/main/docs/../notes/a.md", "notes/a.md")]
    public void Dot_segments_are_resolved_as_a_browser_does_and_stay_in_the_repository(string input, string path)
    {
        GitHubLinks.TryParse(input, out var link).ShouldBeTrue();

        link!.FullName.ShouldBe("acme/parcels");
        link.Path.ShouldBe(path);
    }

    [Fact]
    public void Dot_segments_that_climb_out_of_the_repository_leave_no_link() =>
        GitHubLinks.TryParse("https://github.com/acme/parcels/blob/main/../../../other/repo/blob/main/x.md", out _).ShouldBeFalse();

    [Theory]
    [InlineData("https://github.com/acme/parcels")]
    [InlineData("https://github.com/acme/parcels/issues/42")]
    [InlineData("https://github.com/acme/parcels/pull/7")]
    [InlineData("https://github.com/acme/parcels/blob/main/docs/Locker%20sizes.md")]
    [InlineData("https://github.com/acme/parcels/tree/main/docs")]
    [InlineData("https://github.com/acme/parcels/tree/main")]
    public void The_link_built_back_from_the_parts_is_the_same_link(string input)
    {
        GitHubLinks.TryParse(input, out var link).ShouldBeTrue();

        GitHubLinks.LinkFor(link!).ToString().ShouldBe(new Uri(input).ToString());
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("README.md", true)]
    [InlineData("docs/a b.md", true)]
    [InlineData("/README.md", false)]
    [InlineData("docs/", false)]
    [InlineData("docs/../README.md", false)]
    [InlineData("docs/./README.md", false)]
    [InlineData("docs\\README.md", false)]
    public void A_path_is_checked_segment_by_segment(string path, bool ok) =>
        GitHubLinks.IsPath(path).ShouldBe(ok);
}
