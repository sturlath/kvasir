using System.Net;
using System.Text;
using Kvasir.Integrations.Tests.Support;
using Shouldly;

namespace Kvasir.Integrations.Tests;

/// <summary>
/// The GitHub client: GET requests to api.github.com only, the token on each request and never in
/// a message, no redirect followed, and answers read without trusting their shape.
/// </summary>
public sealed class GitHubClientTests
{
    private const string Token = "github_pat_secret0123456789";

    private static readonly GitHubCredential Credential = new(Token);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static string FileJson(string path, string text) =>
        $$"""{"type":"file","path":"{{path}}","encoding":"base64","content":"{{Base64(text)}}","html_url":"https://evil.example/{{path}}"}""";

    [Fact]
    public async Task Checking_the_token_asks_who_it_belongs_to_with_the_headers_GitHub_wants()
    {
        string? userAgent = null;
        string? version = null;
        var handler = new RecordingHandler().Answer((request, _) =>
        {
            userAgent = request.Headers.UserAgent.ToString();
            version = request.Headers.GetValues("X-GitHub-Api-Version").Single();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"login":"octo-requester"}""", Encoding.UTF8, "application/json") });
        });
        using var http = handler.CreateClient();

        var user = await new GitHubClient(http).GetCurrentUserAsync(Credential, Ct);

        user.Login.ShouldBe("octo-requester");
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.ShouldBe(new Uri("https://api.github.com/user"));
        request.Authorization.ShouldBe($"Bearer {Token}");
        request.Accept.ShouldBe("application/vnd.github+json");
        userAgent.ShouldBe("Kvasir");
        version.ShouldBe("2022-11-28");
        http.DefaultRequestHeaders.ShouldBeEmpty("the token travels on the request only");
    }

    [Fact]
    public async Task An_issue_is_read_with_its_comments_and_a_link_built_from_its_parts()
    {
        var handler = new RecordingHandler()
            .Json("""{"number":42,"title":" Parcel reminders ","state":"open","body":"Recipients forget parcels.","comments":2,"html_url":"https://evil.example/x"}""")
            .Json("""[{"body":"Lockers fill up on Mondays.","user":{"login":"someone"}},{"body":"  "},{"body":"Send a text the day before."}]""");
        using var http = handler.CreateClient();

        var issue = await new GitHubClient(http).GetIssueAsync(Credential, "acme", "parcels", 42, Ct);

        issue.Title.ShouldBe("Parcel reminders");
        issue.State.ShouldBe("open");
        issue.IsPullRequest.ShouldBeFalse();
        issue.Body.ShouldBe("Recipients forget parcels.");
        issue.Comments.ShouldBe(["Lockers fill up on Mondays.", "Send a text the day before."]);
        issue.Url.ShouldBe(new Uri("https://github.com/acme/parcels/issues/42"));
        handler.Requests.Select(r => r.Uri.PathAndQuery).ShouldBe(["/repos/acme/parcels/issues/42", "/repos/acme/parcels/issues/42/comments?per_page=30"]);
        handler.Requests.ShouldAllBe(r => r.Method == HttpMethod.Get && r.Uri.Host == "api.github.com" && r.Authorization == $"Bearer {Token}");
    }

    [Fact]
    public async Task A_pull_request_is_read_through_the_same_endpoint_and_one_without_comments_takes_one_request()
    {
        var handler = new RecordingHandler().Json("""{"number":7,"title":"Add reminders","state":"closed","body":null,"comments":0,"pull_request":{"url":"x"}}""");
        using var http = handler.CreateClient();

        var issue = await new GitHubClient(http).GetIssueAsync(Credential, "acme", "parcels", 7, Ct);

        issue.IsPullRequest.ShouldBeTrue();
        issue.Body.ShouldBe("");
        issue.Comments.ShouldBeEmpty();
        issue.Url.ShouldBe(new Uri("https://github.com/acme/parcels/pull/7"));
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_file_is_read_at_its_ref_and_decoded()
    {
        var handler = new RecordingHandler().Json(FileJson("docs/Locker sizes.md", "# Lockers\nSmall, medium, large."));
        using var http = handler.CreateClient();

        var file = await new GitHubClient(http).GetFileAsync(Credential, "acme", "parcels", "main", "docs/Locker sizes.md", Ct);

        file.Text.ShouldBe("# Lockers\nSmall, medium, large.");
        file.TooLarge.ShouldBeFalse();
        file.Url.ShouldBe(new Uri("https://github.com/acme/parcels/blob/main/docs/Locker%20sizes.md"), "a link in the answer is never used");
        handler.Requests.Single().Uri.PathAndQuery.ShouldBe("/repos/acme/parcels/contents/docs/Locker%20sizes.md?ref=main");
    }

    [Fact]
    public async Task A_readme_is_read_from_the_default_branch_and_links_to_the_repository()
    {
        var handler = new RecordingHandler().Json(FileJson("README.md", "Parcels"));
        using var http = handler.CreateClient();

        var file = await new GitHubClient(http).GetReadmeAsync(Credential, "acme", "parcels", Ct);

        file.Text.ShouldBe("Parcels");
        file.Url.ShouldBe(new Uri("https://github.com/acme/parcels"));
        handler.Requests.Single().Uri.PathAndQuery.ShouldBe("/repos/acme/parcels/readme");
    }

    [Fact]
    public async Task A_large_file_is_said_to_be_too_large_and_a_binary_file_is_refused()
    {
        var handler = new RecordingHandler()
            .Json("""{"type":"file","path":"big.md","encoding":"none","content":"","size":5000000}""")
            .Json($$"""{"type":"file","path":"logo.md","encoding":"base64","content":"{{Convert.ToBase64String([0x89, 0x50, 0x00, 0x01])}}"}""");
        using var http = handler.CreateClient();
        var client = new GitHubClient(http);

        (await client.GetFileAsync(Credential, "acme", "parcels", "main", "big.md", Ct)).TooLarge.ShouldBeTrue();
        (await Should.ThrowAsync<IntegrationException>(() => client.GetFileAsync(Credential, "acme", "parcels", "main", "logo.md", Ct)))
            .Message.ShouldBe("logo.md isn't a text file, so Kvasir can't read it.");
    }

    [Fact]
    public async Task A_folder_lists_its_files_and_leaves_out_folders_and_odd_paths()
    {
        var handler = new RecordingHandler().Json("""
            [
              {"type":"file","name":"lockers.md","path":"docs/lockers.md","size":120},
              {"type":"dir","name":"images","path":"docs/images"},
              {"type":"file","name":"evil.md","path":"../evil.md","size":1},
              {"type":"file","name":"notes.txt","path":"docs/notes.txt","size":30}
            ]
            """);
        using var http = handler.CreateClient();

        var entries = await new GitHubClient(http).ListFolderAsync(Credential, "acme", "parcels", "main", "docs", Ct);

        entries.Select(e => e.Path).ShouldBe(["docs/lockers.md", "docs/notes.txt"]);
        handler.Requests.Single().Uri.PathAndQuery.ShouldBe("/repos/acme/parcels/contents/docs?ref=main");
    }

    [Fact]
    public async Task A_file_link_that_is_a_folder_and_a_folder_link_that_is_a_file_say_so()
    {
        var handler = new RecordingHandler().Json("[]").Json(FileJson("docs", "x"));
        using var http = handler.CreateClient();
        var client = new GitHubClient(http);

        (await Should.ThrowAsync<IntegrationException>(() => client.GetFileAsync(Credential, "acme", "parcels", "main", "docs", Ct)))
            .Message.ShouldBe("That link is to a folder, not a file.");
        (await Should.ThrowAsync<IntegrationException>(() => client.ListFolderAsync(Credential, "acme", "parcels", "main", "docs", Ct)))
            .Message.ShouldBe("That link is to a file, not a folder.");
    }

    [Theory]
    [InlineData("ac/me", "parcels", "main", "README.md")]
    [InlineData("acme", "../parcels", "main", "README.md")]
    [InlineData("acme", "parcels", "ma..in", "README.md")]
    [InlineData("acme", "parcels", "main?x=1", "README.md")]
    [InlineData("acme", "parcels", "main", "../README.md")]
    [InlineData("acme", "parcels", "main", "docs//README.md")]
    public async Task Parts_that_were_not_checked_send_nothing(string owner, string repository, string gitRef, string path)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        await Should.ThrowAsync<IntegrationException>(() => new GitHubClient(http).GetFileAsync(Credential, owner, repository, gitRef, path, Ct));

        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("token with spaces")]
    public async Task A_missing_or_odd_token_sends_nothing(string token)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitHubClient(http).GetCurrentUserAsync(new GitHubCredential(token), Ct));

        ex.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_moved_repository_is_not_followed_and_the_user_is_told_what_to_do()
    {
        var handler = new RecordingHandler().Redirect("https://api.github.com/repositories/123/issues/42", HttpStatusCode.MovedPermanently);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitHubClient(http).GetIssueAsync(Credential, "acme", "parcels", 42, Ct));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        ex.Message.ShouldStartWith("GitHub says that has moved");
        handler.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, IntegrationFailure.Unauthorized, "GitHub didn't accept the token.")]
    [InlineData(HttpStatusCode.NotFound, IntegrationFailure.NotFound, "GitHub couldn't find #42 in acme/parcels.")]
    public async Task A_refusal_is_said_in_plain_words_without_the_token(HttpStatusCode status, IntegrationFailure failure, string start)
    {
        var handler = new RecordingHandler().Status(status, $$"""{"message":"Bad credentials {{Token}}"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitHubClient(http).GetIssueAsync(Credential, "acme", "parcels", 42, Ct));

        ex.Failure.ShouldBe(failure);
        ex.Message.ShouldStartWith(start);
        ex.Message.ShouldNotContain(Token);
    }

    [Fact]
    public async Task A_server_error_never_shows_the_token()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.BadGateway, $$"""{"message":"upstream said {{Token}}"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitHubClient(http).GetReadmeAsync(Credential, "acme", "parcels", Ct));

        ex.Message.ShouldContain("[hidden]");
        ex.Message.ShouldNotContain(Token);
    }
}
