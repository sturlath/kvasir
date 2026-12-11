using System.Net;
using System.Text;
using Kvasir.Integrations.Tests.Support;
using Shouldly;

namespace Kvasir.Integrations.Tests;

public sealed class AdoClientTests
{
    private const string Token = "ado-secret-token-0123456789";

    private const string ItemJson = """
        {
          "id": 12,
          "fields": {
            "System.Title": "Parcel reminders",
            "System.WorkItemType": "Feature",
            "System.State": "Active",
            "System.Description": "<div>Couriers <b>wait</b> at the door.</div><ul><li>Twice a day</li></ul>",
            "Microsoft.VSTS.Common.AcceptanceCriteria": "<p>A text is sent a day before.</p>"
          },
          "relations": [
            { "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/acme/_apis/wit/workItems/13", "attributes": {} },
            { "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/8f0e2a1c/_apis/wit/workItems/14" },
            { "rel": "System.LinkTypes.Hierarchy-Reverse", "url": "https://dev.azure.com/acme/_apis/wit/workItems/5" },
            { "rel": "System.LinkTypes.Related", "url": "https://dev.azure.com/acme/_apis/wit/workItems/6" },
            { "rel": "ArtifactLink", "url": "vstfs:///Git/Commit/abc" }
          ],
          "_links": { "html": { "href": "https://dev.azure.com/acme/0f1e/_workitems/edit/12" } }
        }
        """;

    private const string ChildrenJson = """
        {
          "count": 3,
          "value": [
            { "id": 13, "fields": { "System.Title": "Scan at the door", "System.WorkItemType": "User Story", "System.State": "New",
              "System.Description": "<p>The courier scans.</p>" } },
            null,
            { "id": 14, "fields": { "System.Title": "Wrong label", "System.WorkItemType": "Bug", "System.State": "Closed",
              "Microsoft.VSTS.TCM.ReproSteps": "<p>Print a label twice.</p>" } }
          ]
        }
        """;

    private static readonly AdoCredential Credential = new("acme", Token);

    private static readonly string Basic = Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + Token));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_work_item_is_read_with_its_texts_its_link_and_the_items_under_it()
    {
        var handler = new RecordingHandler().Json(ItemJson).Json(ChildrenJson);
        using var http = handler.CreateClient();

        var item = await new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel);

        item.Id.ShouldBe(12);
        item.Type.ShouldBe("Feature");
        item.State.ShouldBe("Active");
        item.Title.ShouldBe("Parcel reminders");
        item.DescriptionText.ShouldBe("Couriers wait at the door.\n- Twice a day");
        item.AcceptanceCriteriaText.ShouldBe("A text is sent a day before.");
        item.Url.ShouldBe(new Uri("https://dev.azure.com/acme/0f1e/_workitems/edit/12"));
        item.Children.Select(c => (c.Id, c.Type, c.Title, c.DescriptionText)).ShouldBe(
        [
            (13, "User Story", "Scan at the door", "The courier scans."),
            (14, "Bug", "Wrong label", "Print a label twice."),
        ]);
        item.Children[0].Url.ShouldBe(new Uri("https://dev.azure.com/acme/_workitems/edit/13"));
        item.Children.ShouldAllBe(c => c.Children.Count == 0);
    }

    [Fact]
    public async Task Only_get_requests_go_to_the_organisation_on_dev_azure_com_with_the_token_as_basic_auth()
    {
        var handler = new RecordingHandler().Json(ItemJson).Json(ChildrenJson);
        using var http = handler.CreateClient();

        await new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel);

        handler.Requests.Count.ShouldBe(2);
        handler.Requests.ShouldAllBe(r => r.Method == HttpMethod.Get && r.Uri.Host == "dev.azure.com" && r.Authorization == $"Basic {Basic}" && r.Body == null);
        handler.Requests[0].Uri.PathAndQuery.ShouldBe("/acme/_apis/wit/workitems/12?$expand=all&api-version=7.1");
        handler.Requests[1].Uri.AbsolutePath.ShouldBe("/acme/_apis/wit/workitems");
        handler.Requests[1].Uri.Query.ShouldStartWith("?ids=13,14&fields=");
        handler.Requests[1].Uri.Query.ShouldContain("errorPolicy=omit");
        http.DefaultRequestHeaders.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_link_in_a_relation_is_never_requested_and_only_the_number_is_taken()
    {
        var json = ItemJson
            .Replace("https://dev.azure.com/acme/_apis/wit/workItems/13", "https://evil.example/_apis/wit/workItems/13", StringComparison.Ordinal)
            .Replace("https://dev.azure.com/8f0e2a1c/_apis/wit/workItems/14", "https://dev.azure.com/acme/_apis/wit/workItems/14?x=/../../me", StringComparison.Ordinal);
        var handler = new RecordingHandler().Json(json).Json("""{"count":1,"value":[{"id":13,"fields":{"System.Title":"Scan"}}]}""");
        using var http = handler.CreateClient();

        var item = await new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel);

        handler.Requests.ShouldAllBe(r => r.Uri.Host == "dev.azure.com" && r.Uri.AbsolutePath.StartsWith("/acme/_apis/wit/workitems", StringComparison.Ordinal));
        handler.Requests[1].Uri.Query.ShouldStartWith("?ids=13&");
        item.Children.ShouldHaveSingleItem().Id.ShouldBe(13);
    }

    [Fact]
    public async Task A_child_the_batch_did_not_ask_for_is_left_out()
    {
        var handler = new RecordingHandler().Json(ItemJson).Json("""{"value":[{"id":99,"fields":{"System.Title":"Not asked for"}}]}""");
        using var http = handler.CreateClient();

        var item = await new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel);

        item.Children.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_work_item_with_nothing_under_it_takes_one_request()
    {
        var handler = new RecordingHandler().Json("""{"id":12,"fields":{"System.Title":"Alone"}}""");
        using var http = handler.CreateClient();

        var item = await new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel);

        handler.Requests.ShouldHaveSingleItem();
        item.Title.ShouldBe("Alone");
        item.Url.ShouldBe(new Uri("https://dev.azure.com/acme/_workitems/edit/12"));
    }

    [Fact]
    public async Task At_most_thirty_children_are_read()
    {
        var relations = string.Join(",", Enumerable.Range(100, 40).Select(i => $$"""{"rel":"System.LinkTypes.Hierarchy-Forward","url":"https://dev.azure.com/acme/_apis/wit/workItems/{{i}}"}"""));
        var handler = new RecordingHandler().Json($$"""{"id":12,"fields":{"System.Title":"Big"},"relations":[{{relations}}]}""").Json("""{"value":[]}""");
        using var http = handler.CreateClient();

        await new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel);

        var ids = handler.Requests[1].Uri.Query.Split('&')[0]["?ids=".Length..].Split(',');
        ids.Length.ShouldBe(AdoClient.MaxChildren);
    }

    [Theory]
    [InlineData("https://evil.example/acme/_workitems/edit/12")]
    [InlineData("https://dev.azure.com/other/_workitems/edit/12")]
    [InlineData("http://dev.azure.com/acme/_workitems/edit/12")]
    [InlineData("not a link")]
    public async Task A_link_in_the_answer_that_points_elsewhere_is_replaced_with_the_built_one(string href)
    {
        var handler = new RecordingHandler().Json("""{"id":12,"fields":{"System.Title":"X"},"_links":{"html":{"href":""" + "\"" + href + "\"}}}");
        using var http = handler.CreateClient();

        var item = await new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel);

        item.Url.ShouldBe(new Uri("https://dev.azure.com/acme/_workitems/edit/12"));
    }

    [Fact]
    public async Task The_current_user_is_read_from_the_connection_data()
    {
        var handler = new RecordingHandler().Json("""{"authenticatedUser":{"id":"1","providerDisplayName":"Sigrun Olafsdottir"},"authorizedUser":{}}""");
        using var http = handler.CreateClient();

        var user = await new AdoClient(http).GetCurrentUserAsync(new AdoCredential("https://dev.azure.com/Acme", Token), Cancel);

        user.ShouldBe(new AdoUser("Sigrun Olafsdottir"));
        handler.Requests.ShouldHaveSingleItem().Uri.AbsoluteUri.ShouldBe("https://dev.azure.com/acme/_apis/connectionData");
    }

    [Fact]
    public async Task A_sign_in_page_instead_of_an_answer_means_the_token_was_not_accepted()
    {
        var handler = new RecordingHandler()
            .Status(HttpStatusCode.NonAuthoritativeInformation, $"<html>Sign in {Token}</html>", "text/html")
            .Status(HttpStatusCode.OK, "<html>Sign in</html>", "text/html");
        using var http = handler.CreateClient();
        var client = new AdoClient(http);

        var first = await Should.ThrowAsync<IntegrationException>(() => client.GetCurrentUserAsync(Credential, Cancel));
        var second = await Should.ThrowAsync<IntegrationException>(() => client.GetWorkItemAsync(Credential, 12, Cancel));

        first.Failure.ShouldBe(IntegrationFailure.Unauthorized);
        second.Failure.ShouldBe(IntegrationFailure.Unauthorized);
        first.Message.ShouldStartWith("Azure DevOps didn't accept the personal access token.");
        first.ToString().ShouldNotContain(Token);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, IntegrationFailure.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, IntegrationFailure.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, IntegrationFailure.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, IntegrationFailure.RateLimited)]
    [InlineData(HttpStatusCode.BadRequest, IntegrationFailure.Failed)]
    [InlineData(HttpStatusCode.InternalServerError, IntegrationFailure.Failed)]
    public async Task An_error_status_becomes_a_plain_message_without_the_token(HttpStatusCode status, IntegrationFailure expected)
    {
        var handler = new RecordingHandler().Status(status, $$"""{"message":"Bad token {{Token}} sent as Basic {{Basic}}"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel));

        ex.Failure.ShouldBe(expected);
        ex.ToString().ShouldNotContain(Token);
        ex.ToString().ShouldNotContain(Basic);
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Not_found_names_the_work_item()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.NotFound);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel));

        ex.Message.ShouldBe("Azure DevOps couldn't find work item 12. Check the number, and that your account can see it.");
    }

    [Theory]
    [InlineData("https://evil.example/acme/_apis/wit/workitems/12", HttpStatusCode.Found)]
    [InlineData("https://dev.azure.com/other/_apis/wit/workitems/12", HttpStatusCode.TemporaryRedirect)]
    [InlineData("https://acme.visualstudio.com/_signin", HttpStatusCode.Redirect)]
    public async Task A_redirect_is_blocked_and_no_second_request_is_made(string location, HttpStatusCode status)
    {
        var handler = new RecordingHandler().Redirect(location, status);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("")]
    [InlineData("evil.example")]
    [InlineData("https://evil.example/acme")]
    [InlineData("http://dev.azure.com/acme")]
    [InlineData("acme.visualstudio.com.evil.example")]
    [InlineData("ac/me")]
    public async Task An_invalid_organisation_never_sends_a_request(string organization)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AdoClient(http).GetWorkItemAsync(new AdoCredential(organization, Token), 12, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("token with spaces")]
    [InlineData("token\r\nX-Injected: 1")]
    public async Task A_missing_or_malformed_token_never_sends_a_request(string token)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AdoClient(http).GetCurrentUserAsync(new AdoCredential("acme", token), Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_number_that_is_not_a_work_item_never_sends_a_request(int id)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        await Should.ThrowAsync<IntegrationException>(() => new AdoClient(http).GetWorkItemAsync(Credential, id, Cancel));

        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{}")]
    [InlineData("""{"fields":"nope"}""")]
    [InlineData("[]")]
    public async Task An_answer_that_cannot_be_read_is_a_clean_failure(string body)
    {
        var handler = new RecordingHandler().Json(body);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(() => new AdoClient(http).GetWorkItemAsync(Credential, 12, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
    }

    [Theory]
    [InlineData("https://dev.azure.com/acme/_apis/wit/workItems/13", 13)]
    [InlineData("https://dev.azure.com/acme/_apis/wit/workitems/13", 13)]
    [InlineData("https://dev.azure.com/acme/_apis/wit/workItems/13/", null)]
    [InlineData("https://dev.azure.com/acme/_apis/wit/workItems/13?x=1", null)]
    [InlineData("https://dev.azure.com/acme/_apis/wit/workItems/0", null)]
    [InlineData("https://dev.azure.com/acme/_apis/wit/workItems/99999999999", null)]
    [InlineData("vstfs:///Git/Commit/abc", null)]
    [InlineData(null, null)]
    public void The_number_of_a_child_is_read_from_the_end_of_its_link(string? url, int? expected) =>
        AdoClient.ChildId(url).ShouldBe(expected);
}
