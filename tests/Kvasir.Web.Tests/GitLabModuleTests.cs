using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.GitLab;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// The GitLab module: its connection, picking up an issue or merge request by its link, and files,
/// folders and issues as context. It only reads, and it never requests the pasted link.
/// </summary>
public sealed class GitLabModuleTests : IDisposable
{
    private readonly KvasirHarness _h = new KvasirHarness().ConnectGitLab();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GitLabConnection Connection => new(_h.Secrets);

    private GitLabImport Import => new(_h.GitLab, Connection);

    private GitLabContextProvider Provider => new(_h.GitLab, Connection);

    private static readonly GitLabCredential Credential = new(KvasirHarness.GitLabToken);

    private static GitLabIssue Issue(bool merge = false, params string[] comments) =>
        new("acme/parcels", 42, merge, "Parcel reminders", "opened", "Recipients forget parcels.", comments,
            new Uri($"https://gitlab.com/acme/parcels/-/{(merge ? "merge_requests" : "issues")}/42"));

    private static SourceItem Item(string kind, string reference) =>
        new() { Id = "I1", Kind = kind, Reference = reference, Label = "x", AddedAt = DateTimeOffset.UnixEpoch };

    // ---- The connection

    [Fact]
    public async Task A_saved_token_is_the_whole_connection_and_checking_it_sends_nothing()
    {
        (await Connection.StatusAsync(Ct)).ShouldBe(new ConnectionStatus(true));
        (await Connection.CredentialAsync(Ct)).Credential.ShouldBe(Credential);
        (await Import.IsAvailableAsync(Ct)).ShouldBeTrue();
        (await Provider.IsAvailableAsync(Ct)).ShouldBeTrue();
        A.CallTo(_h.GitLab).MustNotHaveHappened();
    }

    [Fact]
    public async Task Without_a_token_it_is_not_connected_and_says_where_to_add_one()
    {
        TestSecrets.Set(_h.Secrets, GitLabSettings.TokenSecret, new SecretRead(null));

        (await Connection.StatusAsync(Ct)).Connected.ShouldBeFalse();
        (await Import.IsAvailableAsync(Ct)).ShouldBeFalse();
        (await Provider.IsAvailableAsync(Ct)).ShouldBeFalse();
        (await Connection.CredentialAsync(Ct)).Problem.ShouldBe("GitLab isn't connected yet. Open Settings and enter a GitLab token.");
    }

    [Fact]
    public async Task A_token_the_browser_can_no_longer_read_is_pointed_out()
    {
        TestSecrets.Set(_h.Secrets, GitLabSettings.TokenSecret, new SecretRead(null, Unreadable: true));

        (await Connection.StatusAsync(Ct)).Note.ShouldNotBeNull().ShouldStartWith("Your saved GitLab token can't be read any more.");
        (await Import.IsAvailableAsync(Ct)).ShouldBeFalse();
    }

    // ---- Picking up an issue or merge request

    [Theory]
    [InlineData("https://gitlab.com/acme/parcels/-/issues/42", false)]
    [InlineData("https://gitlab.com/acme/parcels/-/merge_requests/42", true)]
    public async Task An_issue_or_merge_request_becomes_material_never_brief_lines(string link, bool merge)
    {
        A.CallTo(() => _h.GitLab.GetIssueAsync(Credential, "acme/parcels", 42, merge, A<CancellationToken>._))
            .Returns(Issue(merge, "Lockers fill up on Mondays."));

        Import.Recognises(link).ShouldBeTrue();
        var read = await Import.ReadAsync(link, Ct);

        read.Problem.ShouldBeNull();
        var idea = read.Idea.ShouldNotBeNull();
        var reference = merge ? "acme/parcels!42" : "acme/parcels#42";
        idea.Title.ShouldBe("Parcel reminders");
        idea.What.ShouldBe(merge ? $"merge request {reference} from GitLab" : $"issue {reference} from GitLab");
        idea.Texts.Select(t => t.Title).ShouldBe([merge ? "Merge request" : "Issue", "Description", "Comment 1"]);
        idea.Texts[0].Text.ShouldBe($"{(merge ? "Merge request !42" : "Issue #42")}: Parcel reminders\nState: opened");
        idea.Texts.ShouldAllBe(t => t.Origin == $"GitLab {reference}");
        idea.Link.ShouldBe(link);
        idea.ModuleData.ShouldNotBeNull()[GitLabSettings.IssueExtra].ShouldBe(reference);
    }

    [Theory]
    [InlineData("https://gitlab.com/acme/parcels")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/README.md")]
    [InlineData("https://gitlab.com/-/profile/personal_access_tokens")]
    public async Task Another_gitlab_com_link_is_recognised_but_explained_and_nothing_is_read(string link)
    {
        Import.Recognises(link).ShouldBeTrue();

        (await Import.ReadAsync(link, Ct)).Problem.ShouldNotBeNull().ShouldStartWith("That doesn't look like a link to an issue or a merge request.");
        A.CallTo(_h.GitLab).MustNotHaveHappened();
    }

    [Fact]
    public void A_link_elsewhere_is_not_GitLabs() =>
        Import.Recognises("https://example.org/acme/parcels/-/issues/42").ShouldBeFalse();

    [Fact]
    public async Task A_refusal_from_GitLab_is_passed_on_in_its_words()
    {
        A.CallTo(() => _h.GitLab.GetIssueAsync(A<GitLabCredential>._, A<string>._, A<int>._, A<bool>._, A<CancellationToken>._))
            .Throws(new IntegrationException(IntegrationFailure.NotFound, "GitLab couldn't find acme/parcels#42."));

        (await Import.ReadAsync("https://gitlab.com/acme/parcels/-/issues/42", Ct)).Problem.ShouldBe("GitLab couldn't find acme/parcels#42.");
    }

    [Fact]
    public async Task A_pasted_gitlab_link_is_read_by_GitLab_and_never_as_a_web_page()
    {
        A.CallTo(() => _h.GitLab.GetIssueAsync(Credential, "acme/parcels", 42, false, A<CancellationToken>._)).Returns(Issue());
        var web = A.Fake<IIdeaImport>();
        A.CallTo(() => web.Id).Returns(WebPageImport.ImportId);
        const string Link = "https://gitlab.com/acme/parcels/-/issues/42";

        var read = await FeaturePickUp.ReadAsync(Link, [Import, web], new HashSet<string> { Import.Id, WebPageImport.ImportId }, Ct);
        var notConnected = await FeaturePickUp.ReadAsync(Link, [Import, web], new HashSet<string> { WebPageImport.ImportId }, Ct);

        read.Idea.ShouldNotBeNull().What.ShouldBe("issue acme/parcels#42 from GitLab");
        notConnected.Problem.ShouldBe(FeaturePickUp.NotConnected("GitLab"));
        A.CallTo(() => web.ReadAsync(A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    // ---- Context

    [Theory]
    [InlineData("https://gitlab.com/acme/parcels", GitLabContextProvider.ReadmeKind, "acme/parcels", "https://gitlab.com/acme/parcels")]
    [InlineData("https://gitlab.com/acme/depots/parcels/-/issues/42#top", GitLabContextProvider.IssueKind, "acme/depots/parcels#42", "https://gitlab.com/acme/depots/parcels/-/issues/42")]
    [InlineData("https://gitlab.com/acme/parcels/-/merge_requests/7", GitLabContextProvider.MergeKind, "acme/parcels#7", "https://gitlab.com/acme/parcels/-/merge_requests/7")]
    [InlineData("https://gitlab.com/acme/parcels/-/blob/main/docs/a.md", GitLabContextProvider.FileKind, "acme/parcels@main:docs/a.md", "https://gitlab.com/acme/parcels/-/blob/main/docs/a.md")]
    [InlineData("https://gitlab.com/acme/parcels/-/tree/v2/docs", GitLabContextProvider.FolderKind, "acme/parcels@v2:docs", "https://gitlab.com/acme/parcels/-/tree/v2/docs")]
    [InlineData("https://gitlab.com/acme/parcels/-/tree/main", GitLabContextProvider.FolderKind, "acme/parcels@main:", "https://gitlab.com/acme/parcels/-/tree/main")]
    public async Task A_link_is_kept_as_its_checked_parts_and_can_be_shared_again(string link, string kind, string reference, string share)
    {
        var reading = await Provider.ReadLinkAsync(link, withChildren: false, Ct);

        var target = reading.Target.ShouldNotBeNull();
        target.Kind.ShouldBe(kind);
        target.Reference.ShouldBe(reference);
        target.Site.ShouldBe("gitlab.com");
        target.Link.ShouldBe(share);
        Provider.ShareLink(Item(kind, reference), []).ShouldBe(share);
        A.CallTo(_h.GitLab).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_link_elsewhere_is_left_to_others_and_an_unreadable_gitlab_link_is_explained()
    {
        (await Provider.ReadLinkAsync("https://example.org/acme/parcels", false, Ct)).IsMine.ShouldBeFalse();
        (await Provider.ReadLinkAsync("https://gitlab.com/acme/parcels/-/pipelines", false, Ct)).Problem
            .ShouldBe("Kvasir can't read that GitLab link. Paste a link to a project, a file, a folder, an issue or a merge request.");
    }

    [Fact]
    public async Task A_gitlab_link_without_a_token_asks_for_one_and_is_not_read_as_a_web_page()
    {
        TestSecrets.Set(_h.Secrets, GitLabSettings.TokenSecret, new SecretRead(null));

        (await Provider.ReadLinkAsync("https://gitlab.com/acme/parcels", false, Ct)).Problem
            .ShouldBe("GitLab isn't connected yet. Open Settings and enter a GitLab token.");
    }

    [Fact]
    public async Task A_merge_request_is_read_as_one_document_with_its_comments()
    {
        A.CallTo(() => _h.GitLab.GetIssueAsync(Credential, "acme/parcels", 42, true, A<CancellationToken>._))
            .Returns(Issue(true, "Lockers fill up on Mondays."));

        var outcome = await Provider.FetchAsync(Item(GitLabContextProvider.MergeKind, "acme/parcels#42"), [], 60, 10_000, Ct);

        outcome.Problem.ShouldBeNull();
        outcome.Label.ShouldBe("!42 Parcel reminders");
        var document = outcome.Documents.ShouldHaveSingleItem();
        document.Origin.ShouldBe("https://gitlab.com/acme/parcels/-/merge_requests/42");
        document.Text.ShouldBe("Merge request !42: Parcel reminders\nState: opened\n\nRecipients forget parcels.\n\nComment 1:\nLockers fill up on Mondays.");
    }

    [Fact]
    public async Task A_folder_reads_its_markdown_and_text_files_up_to_the_limit()
    {
        A.CallTo(() => _h.GitLab.ListFolderAsync(Credential, "acme/parcels", "main", "docs", A<CancellationToken>._)).Returns(
        [
            new GitLabFolderEntry("a.md", "docs/a.md"),
            new GitLabFolderEntry("logo.png", "docs/logo.png"),
            new GitLabFolderEntry("b.txt", "docs/b.txt"),
            new GitLabFolderEntry("c.md", "docs/c.md"),
        ]);
        A.CallTo(() => _h.GitLab.GetFileAsync(Credential, "acme/parcels", "main", A<string>._, A<CancellationToken>._))
            .ReturnsLazily((GitLabCredential _, string _, string _, string path, CancellationToken _) =>
                new GitLabFile(path, $"Text of {path}", false, new Uri($"https://gitlab.com/acme/parcels/-/blob/main/{path}")));

        var outcome = await Provider.FetchAsync(Item(GitLabContextProvider.FolderKind, "acme/parcels@main:docs"), [], 2, 10_000, Ct);

        outcome.Documents.Select(d => d.Title).ShouldBe(["docs/a.md", "docs/b.txt"]);
        outcome.Capped.ShouldBeTrue();
        outcome.Label.ShouldBe("acme/parcels/docs (main)");
        A.CallTo(() => _h.GitLab.GetFileAsync(A<GitLabCredential>._, A<string>._, A<string>._, "docs/logo.png", A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_file_too_large_to_read_says_so()
    {
        A.CallTo(() => _h.GitLab.GetFileAsync(Credential, "acme/parcels", "main", "big.md", A<CancellationToken>._))
            .Returns(new GitLabFile("big.md", "", true, new Uri("https://gitlab.com/acme/parcels/-/blob/main/big.md")));

        (await Provider.FetchAsync(Item(GitLabContextProvider.FileKind, "acme/parcels@main:big.md"), [], 60, 10_000, Ct)).Problem
            .ShouldBe("big.md is too large to read from GitLab. Download it and upload it as a file instead.");
    }

    [Theory]
    [InlineData(GitLabContextProvider.ReadmeKind, "acme")]
    [InlineData(GitLabContextProvider.ReadmeKind, "ac me/parcels")]
    [InlineData(GitLabContextProvider.ReadmeKind, "explore/parcels")]
    [InlineData(GitLabContextProvider.IssueKind, "acme/parcels#x")]
    [InlineData(GitLabContextProvider.IssueKind, "acme/parcels")]
    [InlineData(GitLabContextProvider.FileKind, "acme/parcels@main:")]
    [InlineData(GitLabContextProvider.FileKind, "acme/parcels@main:../secret")]
    [InlineData(GitLabContextProvider.FileKind, "acme/parcels@ma..in:README.md")]
    [InlineData(GitLabContextProvider.FileKind, "https://evil.example/x")]
    [InlineData("github-readme", "acme/parcels")]
    public async Task A_stored_item_that_does_not_hold_up_is_not_read(string kind, string reference)
    {
        var outcome = await Provider.FetchAsync(Item(kind, reference), [], 60, 10_000, Ct);

        outcome.Problem.ShouldNotBeNull();
        A.CallTo(_h.GitLab).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_connected_gitlab_link_is_added_to_a_source_as_GitLab_not_as_a_web_page()
    {
        A.CallTo(() => _h.GitLab.GetReadmeAsync(Credential, "acme/parcels", A<CancellationToken>._))
            .Returns(new GitLabFile("README.md", "Parcels: reminders for recipients.", false, new Uri("https://gitlab.com/acme/parcels")));
        var service = new ContextSourceService(_h.Sources, [Provider, new WebContextProvider(_h.Web)], new FileContextProvider(), _h.Clock);
        var (source, _) = await service.CreateAsync("Parcels", null, Ct);

        (await service.AddLinkAsync(source!.Id, "https://gitlab.com/acme/parcels", withChildren: false, Ct)).ShouldBeNull();

        var item = (await _h.Sources.GetAsync(source.Id, Ct))!.Items.ShouldHaveSingleItem();
        item.Kind.ShouldBe(GitLabContextProvider.ReadmeKind);
        item.Label.ShouldBe("acme/parcels README");
        A.CallTo(_h.Web).MustNotHaveHappened();
    }
}
