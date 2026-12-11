using FakeItEasy;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.GitHub;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// The GitHub module: its connection, picking up an issue or pull request by its link, and files,
/// folders and issues as context. It only reads, and it never requests the pasted link.
/// </summary>
public sealed class GitHubModuleTests : IDisposable
{
    private readonly KvasirHarness _h = new KvasirHarness().ConnectGitHub();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GitHubConnection Connection => new(_h.Secrets);

    private GitHubImport Import => new(_h.GitHub, Connection);

    private GitHubContextProvider Provider => new(_h.GitHub, Connection);

    private static readonly GitHubCredential Credential = new(KvasirHarness.GitHubToken);

    private static GitHubIssue Issue(bool pull = false, params string[] comments) =>
        new("acme", "parcels", 42, pull, "Parcel reminders", "open", "Recipients forget parcels.", comments,
            new Uri($"https://github.com/acme/parcels/{(pull ? "pull" : "issues")}/42"));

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
        A.CallTo(_h.GitHub).MustNotHaveHappened();
    }

    [Fact]
    public async Task Without_a_token_it_is_not_connected_and_says_where_to_add_one()
    {
        TestSecrets.Set(_h.Secrets, GitHubSettings.TokenSecret, new SecretRead(null));

        (await Connection.StatusAsync(Ct)).Connected.ShouldBeFalse();
        (await Import.IsAvailableAsync(Ct)).ShouldBeFalse();
        (await Provider.IsAvailableAsync(Ct)).ShouldBeFalse();
        (await Connection.CredentialAsync(Ct)).Problem.ShouldBe("GitHub isn't connected yet. Open Settings and enter a GitHub token.");
    }

    [Fact]
    public async Task A_token_the_browser_can_no_longer_read_is_pointed_out()
    {
        TestSecrets.Set(_h.Secrets, GitHubSettings.TokenSecret, new SecretRead(null, Unreadable: true));

        (await Connection.StatusAsync(Ct)).Note.ShouldNotBeNull().ShouldStartWith("Your saved GitHub token can't be read any more.");
        (await Import.IsAvailableAsync(Ct)).ShouldBeFalse();
    }

    // ---- Picking up an issue or pull request

    [Theory]
    [InlineData("https://github.com/acme/parcels/issues/42", false)]
    [InlineData("https://github.com/acme/parcels/pull/42", true)]
    public async Task An_issue_or_pull_request_becomes_material_never_brief_lines(string link, bool pull)
    {
        A.CallTo(() => _h.GitHub.GetIssueAsync(Credential, "acme", "parcels", 42, A<CancellationToken>._))
            .Returns(Issue(pull, "Lockers fill up on Mondays."));

        Import.Recognises(link).ShouldBeTrue();
        var read = await Import.ReadAsync(link, Ct);

        read.Problem.ShouldBeNull();
        var idea = read.Idea.ShouldNotBeNull();
        idea.Title.ShouldBe("Parcel reminders");
        idea.What.ShouldBe(pull ? "pull request acme/parcels#42 from GitHub" : "issue acme/parcels#42 from GitHub");
        idea.Texts.Select(t => t.Title).ShouldBe([pull ? "Pull request" : "Issue", "Description", "Comment 1"]);
        idea.Texts[0].Text.ShouldBe($"{(pull ? "Pull request" : "Issue")} #42: Parcel reminders\nState: open");
        idea.Texts.ShouldAllBe(t => t.Origin == "GitHub acme/parcels#42");
        idea.Link.ShouldBe(link);
        idea.ModuleData.ShouldNotBeNull()[GitHubSettings.IssueExtra].ShouldBe("acme/parcels#42");
    }

    [Theory]
    [InlineData("https://github.com/acme/parcels")]
    [InlineData("https://github.com/acme/parcels/blob/main/README.md")]
    [InlineData("https://github.com/settings/tokens")]
    public async Task Another_github_com_link_is_recognised_but_explained_and_nothing_is_read(string link)
    {
        Import.Recognises(link).ShouldBeTrue();

        (await Import.ReadAsync(link, Ct)).Problem.ShouldNotBeNull().ShouldStartWith("That doesn't look like a link to an issue or a pull request.");
        A.CallTo(_h.GitHub).MustNotHaveHappened();
    }

    [Fact]
    public void A_link_elsewhere_is_not_GitHubs() =>
        Import.Recognises("https://example.org/acme/parcels/issues/42").ShouldBeFalse();

    [Fact]
    public async Task A_refusal_from_GitHub_is_passed_on_in_its_words()
    {
        A.CallTo(() => _h.GitHub.GetIssueAsync(A<GitHubCredential>._, A<string>._, A<string>._, A<int>._, A<CancellationToken>._))
            .Throws(new IntegrationException(IntegrationFailure.NotFound, "GitHub couldn't find #42 in acme/parcels."));

        (await Import.ReadAsync("https://github.com/acme/parcels/issues/42", Ct)).Problem.ShouldBe("GitHub couldn't find #42 in acme/parcels.");
    }

    // ---- Context

    [Theory]
    [InlineData("https://github.com/acme/parcels", GitHubContextProvider.ReadmeKind, "acme/parcels", "https://github.com/acme/parcels")]
    [InlineData("https://github.com/acme/parcels/issues/42#top", GitHubContextProvider.IssueKind, "acme/parcels#42", "https://github.com/acme/parcels/issues/42")]
    [InlineData("https://github.com/acme/parcels/pull/7", GitHubContextProvider.PullKind, "acme/parcels#7", "https://github.com/acme/parcels/pull/7")]
    [InlineData("https://github.com/acme/parcels/blob/main/docs/a.md", GitHubContextProvider.FileKind, "acme/parcels@main:docs/a.md", "https://github.com/acme/parcels/blob/main/docs/a.md")]
    [InlineData("https://github.com/acme/parcels/tree/v2/docs", GitHubContextProvider.FolderKind, "acme/parcels@v2:docs", "https://github.com/acme/parcels/tree/v2/docs")]
    [InlineData("https://github.com/acme/parcels/tree/main", GitHubContextProvider.FolderKind, "acme/parcels@main:", "https://github.com/acme/parcels/tree/main")]
    public async Task A_link_is_kept_as_its_checked_parts_and_can_be_shared_again(string link, string kind, string reference, string share)
    {
        var reading = await Provider.ReadLinkAsync(link, withChildren: false, Ct);

        var target = reading.Target.ShouldNotBeNull();
        target.Kind.ShouldBe(kind);
        target.Reference.ShouldBe(reference);
        target.Site.ShouldBe("github.com");
        target.Link.ShouldBe(share);
        Provider.ShareLink(Item(kind, reference), []).ShouldBe(share);
        A.CallTo(_h.GitHub).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_link_elsewhere_is_left_to_others_and_an_unreadable_github_link_is_explained()
    {
        (await Provider.ReadLinkAsync("https://example.org/acme/parcels", false, Ct)).IsMine.ShouldBeFalse();
        (await Provider.ReadLinkAsync("https://github.com/acme/parcels/actions", false, Ct)).Problem
            .ShouldBe("Kvasir can't read that GitHub link. Paste a link to a repository, a file, a folder, an issue or a pull request.");
    }

    [Fact]
    public async Task A_github_link_without_a_token_asks_for_one_and_is_not_read_as_a_web_page()
    {
        TestSecrets.Set(_h.Secrets, GitHubSettings.TokenSecret, new SecretRead(null));

        (await Provider.ReadLinkAsync("https://github.com/acme/parcels", false, Ct)).Problem
            .ShouldBe("GitHub isn't connected yet. Open Settings and enter a GitHub token.");
    }

    [Fact]
    public async Task An_issue_is_read_as_one_document_with_its_comments()
    {
        A.CallTo(() => _h.GitHub.GetIssueAsync(Credential, "acme", "parcels", 42, A<CancellationToken>._))
            .Returns(Issue(false, "Lockers fill up on Mondays."));

        var outcome = await Provider.FetchAsync(Item(GitHubContextProvider.IssueKind, "acme/parcels#42"), [], 60, 10_000, Ct);

        outcome.Problem.ShouldBeNull();
        outcome.Label.ShouldBe("#42 Parcel reminders");
        var document = outcome.Documents.ShouldHaveSingleItem();
        document.Origin.ShouldBe("https://github.com/acme/parcels/issues/42");
        document.Text.ShouldBe("Issue #42: Parcel reminders\nState: open\n\nRecipients forget parcels.\n\nComment 1:\nLockers fill up on Mondays.");
    }

    [Fact]
    public async Task A_folder_reads_its_markdown_and_text_files_up_to_the_limit()
    {
        A.CallTo(() => _h.GitHub.ListFolderAsync(Credential, "acme", "parcels", "main", "docs", A<CancellationToken>._)).Returns(
        [
            new GitHubFolderEntry("a.md", "docs/a.md", 10),
            new GitHubFolderEntry("logo.png", "docs/logo.png", 10),
            new GitHubFolderEntry("b.txt", "docs/b.txt", 10),
            new GitHubFolderEntry("c.md", "docs/c.md", 10),
        ]);
        A.CallTo(() => _h.GitHub.GetFileAsync(Credential, "acme", "parcels", "main", A<string>._, A<CancellationToken>._))
            .ReturnsLazily((GitHubCredential _, string _, string _, string _, string path, CancellationToken _) =>
                new GitHubFile(path, $"Text of {path}", false, new Uri($"https://github.com/acme/parcels/blob/main/{path}")));

        var outcome = await Provider.FetchAsync(Item(GitHubContextProvider.FolderKind, "acme/parcels@main:docs"), [], 2, 10_000, Ct);

        outcome.Documents.Select(d => d.Title).ShouldBe(["docs/a.md", "docs/b.txt"]);
        outcome.Capped.ShouldBeTrue();
        outcome.Label.ShouldBe("acme/parcels/docs (main)");
        A.CallTo(() => _h.GitHub.GetFileAsync(A<GitHubCredential>._, A<string>._, A<string>._, A<string>._, "docs/logo.png", A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_file_too_large_to_read_says_so()
    {
        A.CallTo(() => _h.GitHub.GetFileAsync(Credential, "acme", "parcels", "main", "big.md", A<CancellationToken>._))
            .Returns(new GitHubFile("big.md", "", true, new Uri("https://github.com/acme/parcels/blob/main/big.md")));

        (await Provider.FetchAsync(Item(GitHubContextProvider.FileKind, "acme/parcels@main:big.md"), [], 60, 10_000, Ct)).Problem
            .ShouldBe("big.md is too large to read from GitHub. Download it and upload it as a file instead.");
    }

    [Theory]
    [InlineData(GitHubContextProvider.ReadmeKind, "acme")]
    [InlineData(GitHubContextProvider.ReadmeKind, "ac me/parcels")]
    [InlineData(GitHubContextProvider.IssueKind, "acme/parcels#x")]
    [InlineData(GitHubContextProvider.IssueKind, "acme/parcels")]
    [InlineData(GitHubContextProvider.FileKind, "acme/parcels@main:")]
    [InlineData(GitHubContextProvider.FileKind, "acme/parcels@main:../secret")]
    [InlineData(GitHubContextProvider.FileKind, "acme/parcels@ma..in:README.md")]
    [InlineData(GitHubContextProvider.FileKind, "https://evil.example/x")]
    [InlineData("confluence-page", "acme/parcels")]
    public async Task A_stored_item_that_does_not_hold_up_is_not_read(string kind, string reference)
    {
        var outcome = await Provider.FetchAsync(Item(kind, reference), [], 60, 10_000, Ct);

        outcome.Problem.ShouldNotBeNull();
        A.CallTo(_h.GitHub).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_connected_github_link_is_added_to_a_source_as_GitHub_not_as_a_web_page()
    {
        A.CallTo(() => _h.GitHub.GetReadmeAsync(Credential, "acme", "parcels", A<CancellationToken>._))
            .Returns(new GitHubFile("README.md", "Parcels: reminders for recipients.", false, new Uri("https://github.com/acme/parcels")));
        var service = new ContextSourceService(_h.Sources, [Provider, new WebContextProvider(_h.Web)], new FileContextProvider(), _h.Clock);
        var (source, _) = await service.CreateAsync("Parcels", null, Ct);

        (await service.AddLinkAsync(source!.Id, "https://github.com/acme/parcels", withChildren: false, Ct)).ShouldBeNull();

        var item = (await _h.Sources.GetAsync(source.Id, Ct))!.Items.ShouldHaveSingleItem();
        item.Kind.ShouldBe(GitHubContextProvider.ReadmeKind);
        item.Label.ShouldBe("acme/parcels README");
        A.CallTo(_h.Web).MustNotHaveHappened();
    }
}
