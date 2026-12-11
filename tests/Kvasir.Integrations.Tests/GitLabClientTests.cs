using System.Net;
using System.Text;
using Kvasir.Integrations.Tests.Support;
using Shouldly;

namespace Kvasir.Integrations.Tests;

/// <summary>
/// The GitLab client: GET requests to gitlab.com/api/v4 only, the token on each request and never
/// in a message, no redirect followed, and answers read without trusting their shape.
/// </summary>
public sealed class GitLabClientTests
{
    private const string Token = "glpat-secret0123456789";

    private static readonly GitLabCredential Credential = new(Token);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static string FileJson(string path, string text) =>
        $$"""{"file_name":"x","file_path":"{{path}}","encoding":"base64","content":"{{Base64(text)}}","web_url":"https://evil.example/{{path}}"}""";

    [Fact]
    public async Task Checking_the_token_asks_who_it_belongs_to()
    {
        string? userAgent = null;
        var handler = new RecordingHandler().Answer((request, _) =>
        {
            userAgent = request.Headers.UserAgent.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"username":"parcel-requester"}""", Encoding.UTF8, "application/json") });
        });
        using var http = handler.CreateClient();

        var user = await new GitLabClient(http).GetCurrentUserAsync(Credential, Ct);

        user.Username.ShouldBe("parcel-requester");
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.ShouldBe(new Uri("https://gitlab.com/api/v4/user"));
        request.Authorization.ShouldBe($"Bearer {Token}");
        request.Accept.ShouldBe("application/json");
        userAgent.ShouldBe("Kvasir");
        http.DefaultRequestHeaders.ShouldBeEmpty("the token travels on the request only");
    }

    [Fact]
    public async Task An_issue_is_read_with_the_comments_people_wrote_and_a_link_built_from_its_parts()
    {
        var handler = new RecordingHandler()
            .Json("""{"iid":42,"title":" Parcel reminders ","state":"opened","description":"Recipients forget parcels.","user_notes_count":2,"web_url":"https://evil.example/x"}""")
            .Json("""[{"body":"Lockers fill up on Mondays.","system":false,"author":{"username":"someone"}},{"body":"added label ~depot","system":true},{"body":"  ","system":false},{"body":"Send a text the day before.","system":false}]""");
        using var http = handler.CreateClient();

        var issue = await new GitLabClient(http).GetIssueAsync(Credential, "acme/depots/parcels", 42, mergeRequest: false, Ct);

        issue.Title.ShouldBe("Parcel reminders");
        issue.State.ShouldBe("opened");
        issue.IsMergeRequest.ShouldBeFalse();
        issue.Body.ShouldBe("Recipients forget parcels.");
        issue.Comments.ShouldBe(["Lockers fill up on Mondays.", "Send a text the day before."], "a system note is GitLab's own record, not a comment");
        issue.Url.ShouldBe(new Uri("https://gitlab.com/acme/depots/parcels/-/issues/42"));
        handler.Requests.Select(r => r.Uri.PathAndQuery).ShouldBe([
            "/api/v4/projects/acme%2Fdepots%2Fparcels/issues/42",
            "/api/v4/projects/acme%2Fdepots%2Fparcels/issues/42/notes?sort=asc&order_by=created_at&per_page=30",
        ]);
        handler.Requests.ShouldAllBe(r => r.Method == HttpMethod.Get && r.Uri.Host == "gitlab.com" && r.Authorization == $"Bearer {Token}");
    }

    [Fact]
    public async Task A_merge_request_has_its_own_endpoint_and_one_without_comments_takes_one_request()
    {
        var handler = new RecordingHandler().Json("""{"iid":7,"title":"Add reminders","state":"merged","description":null,"user_notes_count":0}""");
        using var http = handler.CreateClient();

        var issue = await new GitLabClient(http).GetIssueAsync(Credential, "acme/parcels", 7, mergeRequest: true, Ct);

        issue.IsMergeRequest.ShouldBeTrue();
        issue.Body.ShouldBe("");
        issue.Comments.ShouldBeEmpty();
        issue.Url.ShouldBe(new Uri("https://gitlab.com/acme/parcels/-/merge_requests/7"));
        handler.Requests.Single().Uri.PathAndQuery.ShouldBe("/api/v4/projects/acme%2Fparcels/merge_requests/7");
    }

    [Fact]
    public async Task A_file_is_read_at_its_ref_and_decoded()
    {
        var handler = new RecordingHandler().Json(FileJson("docs/Locker sizes.md", "# Lockers\nSmall, medium, large."));
        using var http = handler.CreateClient();

        var file = await new GitLabClient(http).GetFileAsync(Credential, "acme/parcels", "main", "docs/Locker sizes.md", Ct);

        file.Text.ShouldBe("# Lockers\nSmall, medium, large.");
        file.TooLarge.ShouldBeFalse();
        file.Url.ShouldBe(new Uri("https://gitlab.com/acme/parcels/-/blob/main/docs/Locker%20sizes.md"), "a link in the answer is never used");
        handler.Requests.Single().Uri.PathAndQuery.ShouldBe("/api/v4/projects/acme%2Fparcels/repository/files/docs%2FLocker%20sizes.md?ref=main");
    }

    [Fact]
    public async Task A_readme_is_found_at_the_top_of_the_default_branch_and_links_to_the_project()
    {
        var handler = new RecordingHandler()
            .Json("""{"id":1,"default_branch":"main","readme_url":"https://evil.example/readme"}""")
            .Json("""[{"type":"tree","name":"docs","path":"docs"},{"type":"blob","name":"LICENSE","path":"LICENSE"},{"type":"blob","name":"readme.md","path":"readme.md"}]""")
            .Json(FileJson("readme.md", "Parcels"));
        using var http = handler.CreateClient();

        var file = await new GitLabClient(http).GetReadmeAsync(Credential, "acme/parcels", Ct);

        file.Text.ShouldBe("Parcels");
        file.Url.ShouldBe(new Uri("https://gitlab.com/acme/parcels"));
        handler.Requests.Select(r => r.Uri.PathAndQuery).ShouldBe([
            "/api/v4/projects/acme%2Fparcels",
            "/api/v4/projects/acme%2Fparcels/repository/tree?ref=main&per_page=100",
            "/api/v4/projects/acme%2Fparcels/repository/files/readme.md?ref=main",
        ]);
    }

    [Fact]
    public async Task A_project_without_a_readme_says_so_and_reads_no_file()
    {
        var handler = new RecordingHandler()
            .Json("""{"id":1,"default_branch":"main"}""")
            .Json("""[{"type":"blob","name":"LICENSE","path":"LICENSE"}]""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitLabClient(http).GetReadmeAsync(Credential, "acme/parcels", Ct));

        ex.Failure.ShouldBe(IntegrationFailure.NotFound);
        ex.Message.ShouldStartWith("GitLab found no README in acme/parcels");
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_readme_past_the_first_page_of_a_large_top_folder_is_asked_for_by_name()
    {
        var page = "[" + string.Join(",", Enumerable.Range(1, 100).Select(i => $$"""{"type":"blob","name":"depot-{{i}}.md","path":"depot-{{i}}.md"}""")) + "]";
        var handler = new RecordingHandler()
            .Json("""{"id":1,"default_branch":"main"}""")
            .Json(page)
            .Status(HttpStatusCode.NotFound, """{"message":"404 File Not Found"}""")
            .Json(FileJson("README.markdown", "Parcels"));
        using var http = handler.CreateClient();

        var file = await new GitLabClient(http).GetReadmeAsync(Credential, "acme/parcels", Ct);

        file.Text.ShouldBe("Parcels");
        handler.Requests.Select(r => r.Uri.PathAndQuery).Skip(2).ShouldBe([
            "/api/v4/projects/acme%2Fparcels/repository/files/README.md?ref=main",
            "/api/v4/projects/acme%2Fparcels/repository/files/README.markdown?ref=main",
        ]);
    }

    [Fact]
    public async Task A_file_GitLab_sends_without_text_is_too_large_and_a_binary_file_is_refused()
    {
        var handler = new RecordingHandler()
            .Json("""{"file_path":"big.md","encoding":"base64","content":"","size":5000000}""")
            .Json($$"""{"file_path":"logo.md","encoding":"base64","content":"{{Convert.ToBase64String([0x89, 0x50, 0x00, 0x01])}}"}""");
        using var http = handler.CreateClient();
        var client = new GitLabClient(http);

        (await client.GetFileAsync(Credential, "acme/parcels", "main", "big.md", Ct)).TooLarge.ShouldBeTrue();
        (await Should.ThrowAsync<IntegrationException>(() => client.GetFileAsync(Credential, "acme/parcels", "main", "logo.md", Ct)))
            .Message.ShouldBe("logo.md isn't a text file, so Kvasir can't read it.");
    }

    [Fact]
    public async Task A_folder_lists_its_files_and_leaves_out_folders_and_odd_paths()
    {
        var handler = new RecordingHandler().Json("""
            [
              {"type":"blob","name":"lockers.md","path":"docs/lockers.md"},
              {"type":"tree","name":"images","path":"docs/images"},
              {"type":"blob","name":"evil.md","path":"../evil.md"},
              {"type":"blob","name":"notes.txt","path":"docs/notes.txt"}
            ]
            """);
        using var http = handler.CreateClient();

        var entries = await new GitLabClient(http).ListFolderAsync(Credential, "acme/parcels", "main", "docs", Ct);

        entries.Select(e => e.Path).ShouldBe(["docs/lockers.md", "docs/notes.txt"]);
        handler.Requests.Single().Uri.PathAndQuery.ShouldBe("/api/v4/projects/acme%2Fparcels/repository/tree?path=docs&ref=main&per_page=100");
    }

    [Theory]
    [InlineData("acme", "main", "README.md")]
    [InlineData("acme/../parcels", "main", "README.md")]
    [InlineData("acme/parcels", "ma..in", "README.md")]
    [InlineData("acme/parcels", "main?x=1", "README.md")]
    [InlineData("acme/parcels", "main", "../README.md")]
    [InlineData("acme/parcels", "main", "docs//README.md")]
    [InlineData("acme/parcels", "main", "")]
    public async Task Parts_that_were_not_checked_send_nothing(string project, string gitRef, string path)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        await Should.ThrowAsync<IntegrationException>(() => new GitLabClient(http).GetFileAsync(Credential, project, gitRef, path, Ct));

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

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitLabClient(http).GetCurrentUserAsync(new GitLabCredential(token), Ct));

        ex.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_moved_project_is_not_followed_and_the_user_is_told_what_to_do()
    {
        var handler = new RecordingHandler().Redirect("https://gitlab.com/api/v4/projects/99/issues/42", HttpStatusCode.MovedPermanently);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitLabClient(http).GetIssueAsync(Credential, "acme/parcels", 42, mergeRequest: false, Ct));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        ex.Message.ShouldStartWith("GitLab says that has moved");
        handler.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, IntegrationFailure.Unauthorized, "GitLab didn't accept the token.")]
    [InlineData(HttpStatusCode.NotFound, IntegrationFailure.NotFound, "GitLab couldn't find acme/parcels#42.")]
    public async Task A_refusal_is_said_in_plain_words_without_the_token(HttpStatusCode status, IntegrationFailure failure, string start)
    {
        var handler = new RecordingHandler().Status(status, $$"""{"message":"401 Unauthorized {{Token}}"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitLabClient(http).GetIssueAsync(Credential, "acme/parcels", 42, mergeRequest: false, Ct));

        ex.Failure.ShouldBe(failure);
        ex.Message.ShouldStartWith(start);
        ex.Message.ShouldNotContain(Token);
    }

    [Fact]
    public async Task A_server_error_never_shows_the_token()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.BadGateway, $$"""{"message":"upstream said {{Token}}"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new GitLabClient(http).GetReadmeAsync(Credential, "acme/parcels", Ct));

        ex.Message.ShouldContain("[hidden]");
        ex.Message.ShouldNotContain(Token);
    }
}
