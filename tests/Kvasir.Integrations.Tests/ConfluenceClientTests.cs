using System.Net;
using System.Text;
using System.Text.Json;
using Kvasir.Integrations.Tests.Support;
using Shouldly;

namespace Kvasir.Integrations.Tests;

public class ConfluenceClientTests
{
    private const string Email = "sigrun@example.com";
    private const string ApiToken = "ATATT-secret-token-0123456789";

    private const string PageJson = """
        {
          "id": "123456",
          "status": "current",
          "title": "Planning: Export invoices",
          "spaceId": "9001",
          "parentId": "777",
          "parentType": "page",
          "version": { "number": 4, "createdAt": "2026-01-01T00:00:00.000Z" },
          "body": { "storage": { "representation": "storage", "value": "<p>Hello <strong>team</strong></p>" } },
          "_links": {
            "webui": "/spaces/OPS/pages/123456/Planning+Export+invoices",
            "editui": "/pages/resumedraft.action?draftId=123456",
            "base": "https://acme.atlassian.net/wiki"
          }
        }
        """;

    private static readonly ConfluenceCredential Credential = new("acme", Email, ApiToken);

    private static readonly string BasicValue = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{ApiToken}"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string SearchJson(string? next, params (string Id, string Type, string Title)[] results)
    {
        var items = string.Join(
            ",",
            results.Select(r => $$"""{"content":{"id":"{{r.Id}}","type":"{{r.Type}}","title":"{{r.Title}}"},"title":"{{r.Title}}"}"""));
        var links = next is null ? """{"base":"https://acme.atlassian.net/wiki","context":"/wiki"}""" : $$"""{"base":"https://acme.atlassian.net/wiki","context":"/wiki","next":"{{next}}"}""";
        return $$"""{"results":[{{items}}],"start":0,"limit":100,"size":{{results.Length}},"_links":{{links}}}""";
    }

    // ---- reading

    [Fact]
    public async Task Get_page_reads_the_storage_body_and_builds_the_web_link()
    {
        var handler = new RecordingHandler().Json(PageJson);
        using var http = handler.CreateClient();

        var page = await new ConfluenceClient(http).GetPageAsync(Credential, "123456", Cancel);

        page.ShouldNotBeNull();
        page.Id.ShouldBe("123456");
        page.Title.ShouldBe("Planning: Export invoices");
        page.SpaceId.ShouldBe("9001");
        page.ParentId.ShouldBe("777");
        page.Version.ShouldBe(4);
        page.StorageBody.ShouldBe("<p>Hello <strong>team</strong></p>");
        page.Url.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456/Planning+Export+invoices");

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/api/v2/pages/123456?body-format=storage");
        request.Authorization.ShouldBe($"Basic {BasicValue}");
        http.DefaultRequestHeaders.ShouldBeEmpty();
    }

    [Fact]
    public async Task Get_page_returns_null_when_there_is_no_such_page()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.NotFound, """{"errors":[{"status":404,"title":"Not Found"}]}""");
        using var http = handler.CreateClient();

        var page = await new ConfluenceClient(http).GetPageAsync(Credential, "123456", Cancel);

        page.ShouldBeNull();
        handler.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("//evil.example/phish")]
    [InlineData("https://evil.example/phish")]
    [InlineData("/spaces/\\evil")]
    [InlineData("")]
    public async Task A_web_link_that_would_leave_the_site_is_replaced_with_a_safe_one(string webUi)
    {
        var json = """{"id":"123456","title":"T","spaceId":"9001","_links":{"webui":""" + JsonSerializer.Serialize(webUi) + "}}";
        var handler = new RecordingHandler().Json(json);
        using var http = handler.CreateClient();

        var page = await new ConfluenceClient(http).GetPageAsync(Credential, "123456", Cancel);

        page.ShouldNotBeNull();
        page.Url.Host.ShouldBe("acme.atlassian.net");
        page.Url.Scheme.ShouldBe("https");
        page.Url.AbsolutePath.ShouldStartWith("/wiki/");
    }

    [Fact]
    public async Task Get_current_user_reads_the_account()
    {
        var handler = new RecordingHandler().Json("""{"type":"known","accountId":"abc:123","displayName":"Sigrun Olafsdottir"}""");
        using var http = handler.CreateClient();

        var user = await new ConfluenceClient(http).GetCurrentUserAsync(Credential, Cancel);

        user.ShouldBe(new ConfluenceUser("abc:123", "Sigrun Olafsdottir"));
        handler.Requests.ShouldHaveSingleItem().Uri.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/rest/api/user/current");
    }

    [Fact]
    public async Task Container_is_a_page_when_the_page_lookup_finds_it()
    {
        var handler = new RecordingHandler().Json(PageJson);
        using var http = handler.CreateClient();

        var container = await new ConfluenceClient(http).GetContainerAsync(Credential, "123456", Cancel);

        container.ShouldBe(new ConfluenceContainer("123456", "Planning: Export invoices", "9001", IsFolder: false));
        handler.Requests.ShouldHaveSingleItem().Uri.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/api/v2/pages/123456");
    }

    [Fact]
    public async Task Container_falls_back_to_a_folder_when_it_is_not_a_page()
    {
        var handler = new RecordingHandler()
            .Status(HttpStatusCode.NotFound)
            .Json("""{"id":"555","type":"folder","status":"current","title":"Planning","spaceId":"9001","parentType":"page"}""");
        using var http = handler.CreateClient();

        var container = await new ConfluenceClient(http).GetContainerAsync(Credential, "555", Cancel);

        container.ShouldBe(new ConfluenceContainer("555", "Planning", "9001", IsFolder: true));
        handler.Requests.Select(r => r.Uri.AbsolutePath).ShouldBe(["/wiki/api/v2/pages/555", "/wiki/api/v2/folders/555"]);
    }

    [Fact]
    public async Task Container_is_null_when_it_is_neither_a_page_nor_a_folder()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.NotFound).Status(HttpStatusCode.NotFound);
        using var http = handler.CreateClient();

        var container = await new ConfluenceClient(http).GetContainerAsync(Credential, "555", Cancel);

        container.ShouldBeNull();
        handler.Requests.Count.ShouldBe(2);
    }

    // ---- descendants, search and paging

    [Fact]
    public async Task Descendants_asks_for_pages_below_the_root_and_keeps_only_pages()
    {
        var handler = new RecordingHandler().Json(SearchJson(
            null,
            ("11", "page", "Alpha"),
            ("12", "folder", "A folder"),
            ("13", "page", "Beta"),
            ("11", "page", "Alpha again")));
        using var http = handler.CreateClient();

        var pages = await new ConfluenceClient(http).GetDescendantPagesAsync(Credential, "555", 50, Cancel);

        pages.ShouldBe([new ConfluencePageRef("11", "Alpha"), new ConfluencePageRef("13", "Beta")]);
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Uri.AbsolutePath.ShouldBe("/wiki/rest/api/search");
        request.Uri.Query.ShouldBe("?limit=50&cql=ancestor%20%3D%20555%20and%20type%20%3D%20page");
    }

    [Fact]
    public async Task Descendants_stops_at_max_pages_without_asking_for_more()
    {
        var handler = new RecordingHandler().Json(SearchJson(
            "/rest/api/search?cursor=abc&limit=2",
            ("11", "page", "Alpha"),
            ("12", "page", "Beta"),
            ("13", "page", "Gamma")));
        using var http = handler.CreateClient();

        var pages = await new ConfluenceClient(http).GetDescendantPagesAsync(Credential, "555", 2, Cancel);

        pages.Select(p => p.Id).ShouldBe(["11", "12"]);
        handler.Requests.Count.ShouldBe(1);
        handler.Requests[0].Uri.Query.ShouldStartWith("?limit=2&");
    }

    [Theory]
    // v2 style: relative, already under /wiki/.
    [InlineData("/wiki/rest/api/search?cursor=abc&limit=100", "https://acme.atlassian.net/wiki/rest/api/search?cursor=abc&limit=100")]
    // v1 style: relative to the site's /wiki base.
    [InlineData("/rest/api/search?next=true&cursor=abc&limit=100", "https://acme.atlassian.net/wiki/rest/api/search?next=true&cursor=abc&limit=100")]
    // Absolute, on exactly the host we chose.
    [InlineData("https://acme.atlassian.net/wiki/rest/api/search?cursor=abc", "https://acme.atlassian.net/wiki/rest/api/search?cursor=abc")]
    public async Task A_next_link_on_the_same_site_is_followed(string next, string expectedSecondRequest)
    {
        var handler = new RecordingHandler()
            .Json(SearchJson(next, ("11", "page", "Alpha")))
            .Json(SearchJson(null, ("12", "page", "Beta")));
        using var http = handler.CreateClient();

        var pages = await new ConfluenceClient(http).GetDescendantPagesAsync(Credential, "555", 50, Cancel);

        pages.Select(p => p.Id).ShouldBe(["11", "12"]);
        handler.Requests.Count.ShouldBe(2);
        handler.Requests[1].Uri.AbsoluteUri.ShouldBe(expectedSecondRequest);
        handler.Requests[1].Authorization.ShouldBe($"Basic {BasicValue}");
    }

    [Theory]
    [InlineData("https://evil.example/wiki/rest/api/search?cursor=abc")]
    [InlineData("http://acme.atlassian.net/wiki/rest/api/search?cursor=abc")]
    [InlineData("https://acme.atlassian.net.evil.example/wiki/rest/api/search")]
    [InlineData("https://acme.atlassian.net@evil.example/wiki/rest/api/search")]
    [InlineData("https://evil.example@acme.atlassian.net/wiki/rest/api/search")]
    [InlineData("https://acme.atlassian.net:8443/wiki/rest/api/search")]
    [InlineData("https://other.atlassian.net/wiki/rest/api/search")]
    [InlineData("https://acme.atlassian.net/admin/secrets")]
    [InlineData("//evil.example/wiki/rest/api/search")]
    [InlineData("/\\\\evil.example/wiki/")]
    [InlineData("/admin/secrets")]
    [InlineData("wiki/rest/api/search")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("file:///c:/windows/win.ini")]
    public async Task A_next_link_that_leads_anywhere_else_stops_the_call(string next)
    {
        var handler = new RecordingHandler().Json(SearchJson(JsonEncodedText.Encode(next).ToString(), ("11", "page", "Alpha")));
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).GetDescendantPagesAsync(Credential, "555", 50, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        ex.Message.ShouldNotContain("evil");
        // Only the first request, to the site we built, ever carried the credential.
        handler.Requests.ShouldHaveSingleItem().Uri.Host.ShouldBe("acme.atlassian.net");
    }

    [Fact]
    public async Task Paging_stops_after_a_fixed_number_of_result_pages_however_many_are_offered()
    {
        var counter = 0;
        var handler = new RecordingHandler
        {
            Fallback = _ =>
            {
                counter++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(SearchJson($"/rest/api/search?cursor={counter}", ($"{counter}", "page", $"Page {counter}"))),
                };
            },
        };
        using var http = handler.CreateClient();

        var pages = await new ConfluenceClient(http).GetDescendantPagesAsync(Credential, "555", int.MaxValue, Cancel);

        handler.Requests.Count.ShouldBe(ConfluenceClient.MaxResultPages);
        pages.Count.ShouldBe(ConfluenceClient.MaxResultPages);
    }

    [Fact]
    public async Task The_total_number_of_items_is_capped_whatever_the_caller_asks_for()
    {
        var counter = 0;
        var handler = new RecordingHandler
        {
            Fallback = _ =>
            {
                var results = Enumerable.Range(0, 100).Select(_ => ($"{++counter}", "page", "P")).ToArray();
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(SearchJson("/rest/api/search?cursor=more", results)),
                };
            },
        };
        using var http = handler.CreateClient();

        var pages = await new ConfluenceClient(http).SearchAsync(Credential, "type = page", int.MaxValue, Cancel);

        pages.Count.ShouldBe(ConfluenceClient.MaxTotalItems);
        handler.Requests.Count.ShouldBe(ConfluenceClient.MaxTotalItems / 100);
    }

    [Fact]
    public async Task Search_escapes_the_cql_so_it_stays_one_query_value()
    {
        const string Cql = "title ~ \"R&D plan #1\" and space = OPS&limit=9999";
        var handler = new RecordingHandler().Json(SearchJson(null, ("11", "page", "R&D plan"), ("12", "blogpost", "News")));
        using var http = handler.CreateClient();

        var hits = await new ConfluenceClient(http).SearchAsync(Credential, Cql, 10, Cancel);

        hits.ShouldBe([new ConfluencePageRef("11", "R&D plan"), new ConfluencePageRef("12", "News")]);
        var uri = handler.Requests.ShouldHaveSingleItem().Uri;
        uri.AbsolutePath.ShouldBe("/wiki/rest/api/search");
        uri.Fragment.ShouldBeEmpty();
        var parameters = uri.Query.TrimStart('?').Split('&');
        parameters.Length.ShouldBe(2);
        parameters[0].ShouldBe("limit=10");
        parameters[1].ShouldStartWith("cql=");
        Uri.UnescapeDataString(parameters[1]["cql=".Length..]).ShouldBe(Cql);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_search_is_not_sent(string cql)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new ConfluenceClient(http).SearchAsync(Credential, cql, 10, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        handler.Requests.ShouldBeEmpty();
    }

    // ---- creating

    [Fact]
    public async Task Create_sends_exactly_one_post_with_the_page_and_returns_its_id_and_link()
    {
        const string Body = "<h1>Brief</h1><p>Text with \"quotes\" &amp; <ac:structured-macro ac:name=\"info\" /></p>";
        var handler = new RecordingHandler().Json(PageJson);
        using var http = handler.CreateClient();

        var page = await new ConfluenceClient(http).CreatePageAsync(Credential, "9001", "777", "Planning: Export invoices", Body, Cancel);

        page.Id.ShouldBe("123456");
        page.Url.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/spaces/OPS/pages/123456/Planning+Export+invoices");

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Uri.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/api/v2/pages");
        request.Authorization.ShouldBe($"Basic {BasicValue}");

        using var sent = JsonDocument.Parse(request.Body.ShouldNotBeNull());
        var root = sent.RootElement;
        root.EnumerateObject().Select(p => p.Name).ShouldBe(["spaceId", "status", "title", "parentId", "body"]);
        root.GetProperty("spaceId").GetString().ShouldBe("9001");
        root.GetProperty("status").GetString().ShouldBe("current");
        root.GetProperty("title").GetString().ShouldBe("Planning: Export invoices");
        root.GetProperty("parentId").GetString().ShouldBe("777");
        root.GetProperty("body").GetProperty("representation").GetString().ShouldBe("storage");
        root.GetProperty("body").GetProperty("value").GetString().ShouldBe(Body);
    }

    [Fact]
    public async Task Create_that_times_out_is_not_retried_and_says_the_outcome_is_unknown()
    {
        var handler = new RecordingHandler().Hangs();
        using var http = handler.CreateClient();
        var client = new ConfluenceClient(http) { RequestTimeout = TimeSpan.FromMilliseconds(50) };

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => client.CreatePageAsync(Credential, "9001", "777", "Title", "<p>x</p>", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Timeout);
        ex.OutcomeUnknown.ShouldBeTrue();
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Create_that_loses_the_connection_is_not_retried_and_says_the_outcome_is_unknown()
    {
        var handler = new RecordingHandler().Throws(new HttpRequestException("The response ended prematurely."));
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).CreatePageAsync(Credential, "9001", "777", "Title", "<p>x</p>", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Network);
        ex.OutcomeUnknown.ShouldBeTrue();
        handler.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    [InlineData(HttpStatusCode.GatewayTimeout, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, false)]
    public async Task Create_refused_by_confluence_has_a_known_outcome_but_a_server_error_does_not(HttpStatusCode status, bool outcomeUnknown)
    {
        var handler = new RecordingHandler().Status(status, """{"errors":[{"status":400,"code":"INVALID_REQUEST_PARAMETER","title":"Space id is not valid","detail":null}]}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).CreatePageAsync(Credential, "9001", "777", "Title", "<p>x</p>", Cancel));

        ex.OutcomeUnknown.ShouldBe(outcomeUnknown);
        ex.Failure.ShouldNotBe(IntegrationFailure.Conflict);
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Create_shows_what_confluence_said_about_a_bad_request()
    {
        var handler = new RecordingHandler().Status(
            HttpStatusCode.BadRequest,
            """{"errors":[{"status":400,"code":"INVALID_REQUEST_PARAMETER","title":"Space id is not valid","detail":null}]}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).CreatePageAsync(Credential, "9001", "777", "Title", "<p>x</p>", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.Message.ShouldContain("400");
        ex.Message.ShouldContain("Space id is not valid");
    }

    [Theory]
    // What Confluence Cloud sends for a duplicate title: a plain 400.
    [InlineData(HttpStatusCode.BadRequest, """{"errors":[{"status":400,"code":"INVALID_REQUEST_PARAMETER","title":"A page with this title already exists: A page already exists with the same TITLE in this space","detail":null}]}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"statusCode":400,"message":"com.atlassian.confluence.api.service.exceptions.BadRequestException: A page with this title already exists"}""")]
    [InlineData(HttpStatusCode.Conflict, """{"errors":[{"status":409,"title":"Conflict"}]}""")]
    [InlineData(HttpStatusCode.Conflict, "")]
    public async Task Create_with_a_title_that_is_taken_is_a_conflict_with_a_known_outcome(HttpStatusCode status, string body)
    {
        var handler = new RecordingHandler().Status(status, body);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).CreatePageAsync(Credential, "9001", "777", "Title", "<p>x</p>", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Conflict);
        ex.OutcomeUnknown.ShouldBeFalse();
        ex.Message.ShouldContain("title");
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Create_with_an_answer_that_cannot_be_read_says_the_outcome_is_unknown()
    {
        var handler = new RecordingHandler().Json("""{"title":"no id here"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).CreatePageAsync(Credential, "9001", "777", "Title", "<p>x</p>", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.OutcomeUnknown.ShouldBeTrue();
    }

    [Theory]
    [InlineData("", "777", "Title")]
    [InlineData("OPS", "777", "Title")]
    [InlineData("9001", "", "Title")]
    [InlineData("9001", "777/../../1", "Title")]
    [InlineData("9001", "777", "")]
    [InlineData("9001", "777", "   ")]
    public async Task Create_with_bad_input_sends_nothing(string spaceId, string parentId, string title)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).CreatePageAsync(Credential, spaceId, parentId, title, "<p>x</p>", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.OutcomeUnknown.ShouldBeFalse();
        handler.Requests.ShouldBeEmpty();
    }

    // ---- labels

    // ---- updating a page

    [Fact]
    public async Task Get_page_says_whether_the_page_is_one_people_see()
    {
        var handler = new RecordingHandler().Json(PageJson).Json(PageJson.Replace("\"current\"", "\"trashed\"", StringComparison.Ordinal));
        using var http = handler.CreateClient();
        var client = new ConfluenceClient(http);

        var seen = await client.GetPageAsync(Credential, "123456", Cancel);
        var binned = await client.GetPageAsync(Credential, "123456", Cancel);

        seen!.Status.ShouldBe("current");
        seen.IsCurrent.ShouldBeTrue();
        binned!.IsCurrent.ShouldBeFalse();
    }

    [Fact]
    public async Task Update_sends_exactly_one_put_with_the_next_version_and_neither_space_nor_parent()
    {
        const string Body = "<p>New text</p>";
        var handler = new RecordingHandler().Json(PageJson.Replace("\"number\": 4", "\"number\": 5", StringComparison.Ordinal));
        using var http = handler.CreateClient();

        var page = await new ConfluenceClient(http).UpdatePageAsync(Credential, "123456", " Planning: Export invoices ", Body, 5, "Updated by Kvasir\r\n(3 lines)", Cancel);

        page.Id.ShouldBe("123456");
        page.Version.ShouldBe(5);

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Put);
        request.Uri.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/api/v2/pages/123456");
        request.Authorization.ShouldBe($"Basic {BasicValue}");

        using var sent = JsonDocument.Parse(request.Body.ShouldNotBeNull());
        var root = sent.RootElement;
        root.EnumerateObject().Select(p => p.Name).ShouldBe(["id", "status", "title", "body", "version"]);
        root.GetProperty("id").GetString().ShouldBe("123456");
        root.GetProperty("status").GetString().ShouldBe("current");
        root.GetProperty("title").GetString().ShouldBe("Planning: Export invoices");
        root.GetProperty("body").GetProperty("representation").GetString().ShouldBe("storage");
        root.GetProperty("body").GetProperty("value").GetString().ShouldBe(Body);
        root.GetProperty("version").GetProperty("number").GetInt32().ShouldBe(5);
        root.GetProperty("version").GetProperty("message").GetString().ShouldBe("Updated by Kvasir(3 lines)");
    }

    [Fact]
    public async Task An_update_the_page_has_moved_past_is_a_conflict_and_nothing_was_changed()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.Conflict, """{"errors":[{"status":409,"title":"Version must be incremented on update. Current version is: 7"}]}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).UpdatePageAsync(Credential, "123456", "Title", "<p>x</p>", 5, null, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Conflict);
        ex.Status.ShouldBe(409);
        ex.OutcomeUnknown.ShouldBeFalse();
        ex.Message.ShouldContain("Nothing was changed");
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_update_that_times_out_is_not_retried_and_says_the_outcome_is_unknown()
    {
        var handler = new RecordingHandler().Hangs();
        using var http = handler.CreateClient();
        var client = new ConfluenceClient(http) { RequestTimeout = TimeSpan.FromMilliseconds(50) };

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => client.UpdatePageAsync(Credential, "123456", "Title", "<p>x</p>", 5, null, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Timeout);
        ex.OutcomeUnknown.ShouldBeTrue();
        handler.Requests.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("12x", "Title", 5)]
    [InlineData("123456", " ", 5)]
    [InlineData("123456", "Title", 0)]
    public async Task An_update_with_bad_input_sends_nothing(string pageId, string title, int version)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).UpdatePageAsync(Credential, pageId, title, "<p>x</p>", version, null, Cancel));

        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_says_which_status_the_site_answered_and_still_no_credential()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.BadRequest, $$"""{"errors":[{"status":400,"title":"Bad body for {{ApiToken}}"}]}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).UpdatePageAsync(Credential, "123456", "Title", "<p>x</p>", 5, null, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.Status.ShouldBe(400);
        ex.Message.ShouldNotContain(ApiToken);
        ex.Message.ShouldNotContain(BasicValue);
    }

    // ---- attaching a picture

    [Fact]
    public async Task Attach_sends_exactly_one_form_with_the_file_to_the_page_on_the_site()
    {
        const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>";
        string? token = null;
        string? contentType = null;
        var handler = new RecordingHandler().Answer((request, _) =>
        {
            token = request.Headers.TryGetValues("X-Atlassian-Token", out var values) ? string.Join(",", values) : null;
            contentType = request.Content?.Headers.ContentType?.MediaType;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"results":[]}""", Encoding.UTF8, "application/json") });
        });
        using var http = handler.CreateClient();

        await new ConfluenceClient(http).AttachAsync(
            Credential, "123456", new ConfluenceAttachment("D1-3f9a.svg", "image/svg+xml", Encoding.UTF8.GetBytes(Svg), "Drawn by Kvasir\nfrom lines B3 and B7"), Cancel);

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Put);
        request.Uri.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/rest/api/content/123456/child/attachment");
        request.Authorization.ShouldBe($"Basic {BasicValue}");
        token.ShouldBe("nocheck");
        contentType.ShouldBe("multipart/form-data");

        var body = request.Body.ShouldNotBeNull();
        body.ShouldContain("Content-Disposition: form-data; name=\"file\"; filename=\"D1-3f9a.svg\"");
        body.ShouldContain("Content-Type: image/svg+xml");
        body.ShouldContain(Svg);
        body.ShouldContain("Content-Disposition: form-data; name=\"minorEdit\"");
        body.ShouldContain("Content-Disposition: form-data; name=\"comment\"");
        body.ShouldContain("Drawn by Kvasirfrom lines B3 and B7");
        body.ShouldNotContain(ApiToken);
    }

    [Theory]
    [InlineData("../D1.svg", "image/svg+xml", 10)]
    [InlineData("D 1.svg", "image/svg+xml", 10)]
    [InlineData("D1.svg\"; name=\"x", "image/svg+xml", 10)]
    [InlineData(".svg", "image/svg+xml", 10)]
    [InlineData("D1.html", "text/html", 10)]
    [InlineData("D1.svg", "image/svg+xml", 0)]
    [InlineData("D1.svg", "image/svg+xml", ConfluenceClient.MaxAttachmentBytes + 1)]
    public async Task A_file_that_is_not_a_picture_kvasir_drew_is_not_sent(string name, string mediaType, int size)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).AttachAsync(Credential, "123456", new ConfluenceAttachment(name, mediaType, new byte[size]), Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_attachment_that_loses_the_connection_is_not_retried_and_says_the_outcome_is_unknown()
    {
        var handler = new RecordingHandler().Throws(new HttpRequestException("connection reset"));
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).AttachAsync(Credential, "123456", new ConfluenceAttachment("D1.svg", "image/svg+xml", new byte[10]), Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Network);
        ex.OutcomeUnknown.ShouldBeTrue();
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Add_label_posts_the_label_to_the_page()
    {
        var handler = new RecordingHandler().Json("""{"results":[{"prefix":"global","name":"kvasir-brief","id":"1"}]}""");
        using var http = handler.CreateClient();

        await new ConfluenceClient(http).AddLabelAsync(Credential, "123456", "kvasir-brief", Cancel);

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Uri.AbsoluteUri.ShouldBe("https://acme.atlassian.net/wiki/rest/api/content/123456/label");
        request.Authorization.ShouldBe($"Basic {BasicValue}");
        using var sent = JsonDocument.Parse(request.Body.ShouldNotBeNull());
        var item = sent.RootElement.EnumerateArray().ShouldHaveSingleItem();
        item.GetProperty("prefix").GetString().ShouldBe("global");
        item.GetProperty("name").GetString().ShouldBe("kvasir-brief");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Kvasir")]
    [InlineData("two words")]
    [InlineData("a/b")]
    [InlineData("a\"b")]
    [InlineData("under_score")]
    [InlineData("ünïcode")]
    public async Task A_label_that_is_not_lower_case_letters_digits_and_hyphens_is_not_sent(string label)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).AddLabelAsync(Credential, "123456", label, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void A_label_may_be_one_to_a_hundred_characters()
    {
        ConfluenceClient.IsLabel("a").ShouldBeTrue();
        ConfluenceClient.IsLabel(new string('a', 100)).ShouldBeTrue();
        ConfluenceClient.IsLabel(new string('a', 101)).ShouldBeFalse();
        ConfluenceClient.IsLabel(null).ShouldBeFalse();
    }

    // ---- the request policy

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("12a")]
    [InlineData("12/../34")]
    [InlineData("12?expand=x")]
    [InlineData("12#x")]
    [InlineData("-1")]
    [InlineData(" 12")]
    [InlineData("１２")] // full-width digits
    [InlineData("123456789012345678901")]
    public async Task An_id_that_is_not_digits_never_sends_a_request(string id)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();
        var client = new ConfluenceClient(http);

        var failures = new[]
        {
            await Should.ThrowAsync<IntegrationException>(() => client.GetPageAsync(Credential, id, Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.GetContainerAsync(Credential, id, Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.GetDescendantPagesAsync(Credential, id, 10, Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.AddLabelAsync(Credential, id, "ok", Cancel)),
        };

        failures.ShouldAllBe(f => f.Failure == IntegrationFailure.Failed);
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("evil.com")]
    [InlineData("evil.com/acme.atlassian.net")]
    [InlineData("acme.atlassian.net.evil.com")]
    [InlineData("acme.atlassian.net@evil.com")]
    [InlineData("http://acme.atlassian.net")]
    [InlineData("https://acme.atlassian.net:8443")]
    [InlineData("10.0.0.1")]
    [InlineData("localhost")]
    [InlineData("acme.aha.io")]
    public async Task An_invalid_site_never_sends_a_request(string site)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();
        var client = new ConfluenceClient(http);
        var credential = new ConfluenceCredential(site, Email, ApiToken);

        var failures = new[]
        {
            await Should.ThrowAsync<IntegrationException>(() => client.GetCurrentUserAsync(credential, Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.GetPageAsync(credential, "1", Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.GetContainerAsync(credential, "1", Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.GetDescendantPagesAsync(credential, "1", 10, Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.SearchAsync(credential, "type = page", 10, Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.CreatePageAsync(credential, "1", "2", "T", "<p/>", Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.AddLabelAsync(credential, "1", "ok", Cancel)),
        };

        failures.ShouldAllBe(f => f.Failure == IntegrationFailure.NotConfigured);
        failures.ShouldAllBe(f => !f.Message.Contains(ApiToken));
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", ApiToken)]
    [InlineData(Email, "")]
    [InlineData("a:b@example.com", ApiToken)]
    public async Task A_missing_or_malformed_email_or_token_never_sends_a_request(string email, string token)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).GetCurrentUserAsync(new ConfluenceCredential("acme", email, token), Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://evil.example/wiki/api/v2/pages/123456")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("https://acme.atlassian.net/login?dest=/wiki")]
    public async Task A_redirect_is_blocked_and_no_second_request_is_made(string location)
    {
        var handler = new RecordingHandler().Redirect(location);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new ConfluenceClient(http).GetPageAsync(Credential, "123456", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        ex.Message.ShouldContain("redirected somewhere unexpected");
        handler.Requests.ShouldHaveSingleItem().Uri.Host.ShouldBe("acme.atlassian.net");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, IntegrationFailure.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, IntegrationFailure.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests, IntegrationFailure.RateLimited)]
    [InlineData(HttpStatusCode.BadRequest, IntegrationFailure.Failed)]
    [InlineData(HttpStatusCode.ServiceUnavailable, IntegrationFailure.Failed)]
    public async Task Credentials_never_appear_in_an_error(HttpStatusCode status, IntegrationFailure expected)
    {
        // The provider echoes everything it was sent; none of it may reach the message.
        var echo = $$"""{"message":"Rejected Authorization: Basic {{BasicValue}} (token {{ApiToken}})"}""";
        var handler = new RecordingHandler().Status(status, echo).Status(status, echo).Status(status, echo);
        using var http = handler.CreateClient();
        var client = new ConfluenceClient(http);

        var failures = new[]
        {
            await Should.ThrowAsync<IntegrationException>(() => client.GetPageAsync(Credential, "123456", Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.CreatePageAsync(Credential, "9001", "777", "T", "<p>x</p>", Cancel)),
            await Should.ThrowAsync<IntegrationException>(() => client.AddLabelAsync(Credential, "123456", "ok", Cancel)),
        };

        foreach (var failure in failures)
        {
            failure.Failure.ShouldBe(expected);
            var everything = failure.ToString();
            everything.ShouldNotContain(ApiToken);
            everything.ShouldNotContain(BasicValue);
        }
    }

    [Fact]
    public async Task Credentials_do_not_appear_in_timeout_or_network_errors_either()
    {
        var handler = new RecordingHandler()
            .Hangs()
            .Throws(new HttpRequestException("Connection refused"));
        using var http = handler.CreateClient();
        var client = new ConfluenceClient(http) { RequestTimeout = TimeSpan.FromMilliseconds(50) };

        var timeout = await Should.ThrowAsync<IntegrationException>(() => client.GetPageAsync(Credential, "1", Cancel));
        var network = await Should.ThrowAsync<IntegrationException>(() => client.GetPageAsync(Credential, "1", Cancel));

        timeout.Failure.ShouldBe(IntegrationFailure.Timeout);
        timeout.OutcomeUnknown.ShouldBeFalse();
        network.Failure.ShouldBe(IntegrationFailure.Network);
        network.OutcomeUnknown.ShouldBeFalse();
        timeout.ToString().ShouldNotContain(ApiToken);
        network.ToString().ShouldNotContain(BasicValue);
    }

    [Fact]
    public async Task The_caller_cancelling_a_create_is_not_reported_as_a_timeout()
    {
        var handler = new RecordingHandler().Hangs();
        using var http = handler.CreateClient();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Should.ThrowAsync<OperationCanceledException>(
            () => new ConfluenceClient(http).CreatePageAsync(Credential, "9001", "777", "T", "<p>x</p>", cancel.Token));

        handler.Requests.Count.ShouldBe(1);
    }
}
