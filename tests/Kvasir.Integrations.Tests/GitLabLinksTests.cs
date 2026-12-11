using Shouldly;

namespace Kvasir.Integrations.Tests;

/// <summary>Reading a pasted gitlab.com link into checked parts, and building the link back from them.</summary>
public sealed class GitLabLinksTests
{
    [Theory]
    [InlineData("https://gitlab.com/acme/parcels", GitLabLinkKind.Project, null, null, null)]
    [InlineData("https://gitlab.com/acme/parcels/", GitLabLinkKind.Project, null, null, null)]
    [InlineData("https://www.gitlab.com/acme/parcels.git", GitLabLinkKind.Project, null, null, null)]
    [InlineData("  https://GitLab.com/acme/parcels?tab=readme  ", GitLabLinkKind.Project, null, null, null)]
    [InlineData("https://gitlab.com/acme/parcels/-/issues/42", GitLabLinkKind.Issue, 42, null, null)]
    [InlineData("https://gitlab.com/acme/parcels/-/issues/42#note_1", GitLabLinkKind.Issue, 42, null, null)]
    [InlineData("https://gitlab.com/acme/parcels/-/work_items/42", GitLabLinkKind.Issue, 42, null, null)]
    [InlineData("https://gitlab.com/acme/parcels/-/merge_requests/7", GitLabLinkKind.MergeRequest, 7, null, null)]
    [InlineData("https://gitlab.com/acme/parcels/-/merge_requests/7/diffs", GitLabLinkKind.MergeRequest, 7, null, null)]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/docs/lockers.md", GitLabLinkKind.File, null, "main", "docs/lockers.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/v1.2.0/README.md#usage", GitLabLinkKind.File, null, "v1.2.0", "README.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/docs/Locker%20sizes.md", GitLabLinkKind.File, null, "main", "docs/Locker sizes.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/tree/main/docs", GitLabLinkKind.Folder, null, "main", "docs")]
    [InlineData("https://gitlab.com/acme/parcels/-/tree/main", GitLabLinkKind.Folder, null, "main", "")]
    public void A_link_to_something_Kvasir_reads_is_taken_apart(string input, GitLabLinkKind kind, int? number, string? gitRef, string? path)
    {
        GitLabLinks.TryParse(input, out var link).ShouldBeTrue();

        link!.Kind.ShouldBe(kind);
        link.Project.ShouldBe("acme/parcels");
        link.Number.ShouldBe(number);
        link.Ref.ShouldBe(gitRef);
        link.Path.ShouldBe(path);
        GitLabLinks.IsOnSite(input).ShouldBeTrue();
    }

    [Theory]
    [InlineData("https://gitlab.com/acme/depots/north/parcels/-/issues/3", "acme/depots/north/parcels", "acme/depots/north/parcels#3")]
    [InlineData("https://gitlab.com/acme/depots/parcels/-/merge_requests/5", "acme/depots/parcels", "acme/depots/parcels!5")]
    [InlineData("https://gitlab.com/acme/depots/parcels", "acme/depots/parcels", "acme/depots/parcels")]
    public void A_project_in_subgroups_keeps_its_whole_path(string input, string project, string reference)
    {
        GitLabLinks.TryParse(input, out var link).ShouldBeTrue();

        link!.Project.ShouldBe(project);
        link.Reference.ShouldBe(reference);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("acme/parcels")]
    [InlineData("http://gitlab.com/acme/parcels")]
    [InlineData("https://gitlab.com:8443/acme/parcels")]
    [InlineData("https://user:secret@gitlab.com/acme/parcels")]
    [InlineData("https://gitlab.example.com/acme/parcels")]
    [InlineData("https://gitlab.com.evil.example/acme/parcels")]
    [InlineData("https://evil.example/gitlab.com/acme/parcels")]
    [InlineData("https://acme.gitlab.io/parcels")]
    public void A_link_that_is_not_on_gitlab_com_is_not_GitLabs(string? input)
    {
        GitLabLinks.IsOnSite(input).ShouldBeFalse();
        GitLabLinks.TryParse(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("https://gitlab.com/acme")]
    [InlineData("https://gitlab.com/-/profile/personal_access_tokens")]
    [InlineData("https://gitlab.com/explore/projects")]
    [InlineData("https://gitlab.com/dashboard/issues")]
    [InlineData("https://gitlab.com/-acme/parcels")]
    [InlineData("https://gitlab.com/acme/parcels./-/issues/1")]
    [InlineData("https://gitlab.com/acme/parcels/-/issues")]
    [InlineData("https://gitlab.com/acme/parcels/-/issues/0")]
    [InlineData("https://gitlab.com/acme/parcels/-/issues/abc")]
    [InlineData("https://gitlab.com/acme/parcels/-/issues/9999999999")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/a%2Fb.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/a%5Cb.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/ma..in/README.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/ma%40in/README.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/pipelines")]
    [InlineData("https://gitlab.com/acme/parcels/-/wikis/home")]
    public void A_gitlab_com_link_Kvasir_does_not_read_is_refused(string input)
    {
        GitLabLinks.IsOnSite(input).ShouldBeTrue();
        GitLabLinks.TryParse(input, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/docs/%2E%2E/secret.md", "secret.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/docs/../notes/a.md", "notes/a.md")]
    public void Dot_segments_are_resolved_as_a_browser_does_and_stay_in_the_project(string input, string path)
    {
        GitLabLinks.TryParse(input, out var link).ShouldBeTrue();

        link!.Project.ShouldBe("acme/parcels");
        link.Path.ShouldBe(path);
    }

    [Fact]
    public void Dot_segments_that_climb_out_of_the_place_in_the_project_leave_no_file_link()
    {
        // A browser resolves this to /acme/parcels/other/x.md, which can only be read as a project path.
        if (GitLabLinks.TryParse("https://gitlab.com/acme/parcels/-/blob/main/../../../other/x.md", out var link))
        {
            link.Kind.ShouldBe(GitLabLinkKind.Project);
            link.Path.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("https://gitlab.com/acme/parcels")]
    [InlineData("https://gitlab.com/acme/depots/parcels/-/issues/42")]
    [InlineData("https://gitlab.com/acme/parcels/-/merge_requests/7")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/docs/Locker%20sizes.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/tree/main/docs")]
    [InlineData("https://gitlab.com/acme/parcels/-/tree/main")]
    public void The_link_built_back_from_the_parts_is_the_same_link(string input)
    {
        GitLabLinks.TryParse(input, out var link).ShouldBeTrue();

        GitLabLinks.LinkFor(link!).ToString().ShouldBe(new Uri(input).ToString());
    }

    [Theory]
    [InlineData("acme/parcels", true)]
    [InlineData("acme/depots/parcels", true)]
    [InlineData("acme_co/parcels.web", true)]
    [InlineData("acme", false)]
    [InlineData("acme//parcels", false)]
    [InlineData("acme/../parcels", false)]
    [InlineData("acme/.parcels", false)]
    [InlineData("acme/parcels#1", false)]
    [InlineData("explore/parcels", false)]
    public void A_project_path_is_checked_name_by_name(string project, bool ok) =>
        GitLabLinks.IsProject(project).ShouldBe(ok);
}
