using System.Net;
using Kvasir.Integrations.Tests.Support;
using Shouldly;

namespace Kvasir.Integrations.Tests;

public class AhaClientTests
{
    private const string ApiKey = "aha-secret-key-0123456789";

    private const string FeatureJson = """
        {
          "feature": {
            "id": "6776881149490531200",
            "reference_num": "APP-123",
            "name": "Export invoices to PDF",
            "url": "https://acme.aha.io/features/APP-123",
            "resource": "https://acme.aha.io/api/v1/features/APP-123",
            "description": {
              "id": "1",
              "body": "<p>Customers want a <b>PDF</b> copy.</p><ul><li>One file per invoice</li><li>Logo &amp; address</li></ul>"
            },
            "requirements": [
              {
                "id": "2",
                "reference_num": "APP-123-1",
                "name": "Download button",
                "description": { "body": "<p>Shown on the invoice page.</p>" }
              },
              {
                "id": "3",
                "reference_num": "APP-123-2",
                "name": "No description"
              }
            ]
          }
        }
        """;

    private static readonly AhaCredential Credential = new("acme", ApiKey);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Get_feature_reads_name_description_requirements_and_link()
    {
        var handler = new RecordingHandler().Json(FeatureJson);
        using var http = handler.CreateClient();

        var feature = await new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel);

        feature.ReferenceNum.ShouldBe("APP-123");
        feature.Name.ShouldBe("Export invoices to PDF");
        feature.DescriptionText.ShouldBe("Customers want a PDF copy.\n- One file per invoice\n- Logo & address");
        feature.Url.ShouldBe(new Uri("https://acme.aha.io/features/APP-123"));
        feature.Requirements.Count.ShouldBe(2);
        feature.Requirements[0].ShouldBe(new AhaRequirement("APP-123-1", "Download button", "Shown on the invoice page."));
        feature.Requirements[1].ShouldBe(new AhaRequirement("APP-123-2", "No description", string.Empty));
    }

    [Fact]
    public async Task Get_feature_sends_one_get_to_the_site_with_the_key_as_a_bearer_token()
    {
        var handler = new RecordingHandler().Json(FeatureJson);
        using var http = handler.CreateClient();

        await new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel);

        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.AbsoluteUri.ShouldBe("https://acme.aha.io/api/v1/features/APP-123");
        request.Authorization.ShouldBe($"Bearer {ApiKey}");
        request.Accept.ShouldBe("application/json");
        request.Body.ShouldBeNull();
    }

    [Fact]
    public async Task The_key_is_put_on_the_request_and_never_on_the_shared_client()
    {
        var handler = new RecordingHandler().Json(FeatureJson);
        using var http = handler.CreateClient();

        await new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel);

        http.DefaultRequestHeaders.Authorization.ShouldBeNull();
        http.DefaultRequestHeaders.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("acme", "app-123")]
    [InlineData("ACME.aha.io", " APP-123 ")]
    [InlineData("https://acme.aha.io/products/APP/features", "App-123")]
    public async Task The_site_and_key_are_normalised_before_the_request_is_built(string site, string key)
    {
        var handler = new RecordingHandler().Json(FeatureJson);
        using var http = handler.CreateClient();

        await new AhaClient(http).GetFeatureAsync(new AhaCredential(site, ApiKey), key, Cancel);

        handler.Requests.ShouldHaveSingleItem().Uri.AbsoluteUri.ShouldBe("https://acme.aha.io/api/v1/features/APP-123");
    }

    [Fact]
    public async Task Get_current_user_reads_name_and_email()
    {
        var handler = new RecordingHandler().Json("""{"user":{"id":"1","name":"Sigrun Olafsdottir","email":"sigrun@example.com"}}""");
        using var http = handler.CreateClient();

        var user = await new AhaClient(http).GetCurrentUserAsync(Credential, Cancel);

        user.ShouldBe(new AhaUser("Sigrun Olafsdottir", "sigrun@example.com"));
        handler.Requests.ShouldHaveSingleItem().Uri.AbsoluteUri.ShouldBe("https://acme.aha.io/api/v1/me");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, IntegrationFailure.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, IntegrationFailure.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, IntegrationFailure.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests, IntegrationFailure.RateLimited)]
    [InlineData(HttpStatusCode.BadRequest, IntegrationFailure.Failed)]
    [InlineData(HttpStatusCode.InternalServerError, IntegrationFailure.Failed)]
    public async Task An_error_status_becomes_a_plain_message_without_the_key(HttpStatusCode status, IntegrationFailure expected)
    {
        // The provider echoes the key back; it must still not reach the message.
        var handler = new RecordingHandler().Status(status, $$"""{"error":"Bad token {{ApiKey}} for Bearer {{ApiKey}}"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(expected);
        ex.OutcomeUnknown.ShouldBeFalse();
        ex.Message.ShouldNotBeNullOrWhiteSpace();
        ex.ToString().ShouldNotContain(ApiKey);
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Unauthorized_says_how_to_get_a_new_key()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.Unauthorized);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetCurrentUserAsync(Credential, Cancel));

        ex.Message.ShouldBe(
            "Aha didn't accept the API key. Create a new key in Aha under Settings → Personal → Developer and enter it in Settings.");
    }

    [Fact]
    public async Task Not_found_names_the_feature()
    {
        var handler = new RecordingHandler().Status(HttpStatusCode.NotFound);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "app-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.NotFound);
        ex.Message.ShouldContain("APP-123");
    }

    [Fact]
    public async Task Another_error_shows_a_short_cleaned_up_part_of_what_aha_said()
    {
        var long_text = new string('x', 500);
        var handler = new RecordingHandler().Status(
            HttpStatusCode.UnprocessableEntity,
            $$"""{"error":"Name   can't be\n blank \"now\" {{long_text}}"}""");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.Message.ShouldContain("422");
        ex.Message.ShouldContain("Name can't be blank 'now' xxx");
        ex.Message.Length.ShouldBeLessThan(300);
    }

    [Fact]
    public async Task An_error_body_that_is_not_json_is_never_shown()
    {
        var handler = new RecordingHandler().Status(
            HttpStatusCode.BadGateway,
            $"<html><body>proxy says Authorization: Bearer {ApiKey} internal-host-17</body></html>",
            "text/html");
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.Message.ShouldContain("502");
        ex.Message.ShouldNotContain("internal-host-17");
        ex.Message.ShouldNotContain(ApiKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("evil.com")]
    [InlineData("evil.com/acme.aha.io")]
    [InlineData("acme.aha.io.evil.com")]
    [InlineData("acme.aha.io@evil.com")]
    [InlineData("http://acme.aha.io")]
    [InlineData("https://acme.aha.io:8443")]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("acme.atlassian.net")]
    [InlineData("169.254.169.254/latest/meta-data")]
    public async Task An_invalid_site_never_sends_a_request(string site)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();
        var client = new AhaClient(http);
        var credential = new AhaCredential(site, ApiKey);

        var feature = await Should.ThrowAsync<IntegrationException>(() => client.GetFeatureAsync(credential, "APP-123", Cancel));
        var user = await Should.ThrowAsync<IntegrationException>(() => client.GetCurrentUserAsync(credential, Cancel));

        feature.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        user.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        feature.Message.ShouldNotContain(ApiKey);
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("key with spaces")]
    [InlineData("key\r\nX-Injected: 1")]
    public async Task A_missing_or_malformed_key_never_sends_a_request(string apiKey)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetCurrentUserAsync(new AhaCredential("acme", apiKey), Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.NotConfigured);
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("APP")]
    [InlineData("APP-")]
    [InlineData("-75")]
    [InlineData("75")]
    [InlineData("APP 123")]
    [InlineData("APP-123/../../me")]
    [InlineData("../me")]
    [InlineData("APP-123?fields=*")]
    [InlineData("APP-123#x")]
    [InlineData("APP-123%2F..")]
    [InlineData("APP-123\\..")]
    [InlineData("APP-123-1")]
    [InlineData("APP-12.3")]
    [InlineData("APP-１２３")] // full-width digits
    [InlineData("ΑBS-75")] // Greek alpha
    public async Task An_invalid_key_never_sends_a_request(string key)
    {
        var handler = new RecordingHandler();
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, key, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        AhaClient.IsFeatureKey(key).ShouldBeFalse();
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://evil.example/api/v1/features/APP-123", HttpStatusCode.Found)]
    [InlineData("http://169.254.169.254/latest/meta-data/", HttpStatusCode.Found)]
    [InlineData("http://localhost:8080/admin", HttpStatusCode.MovedPermanently)]
    [InlineData("https://acme.aha.io/api/v1/features/APP-124", HttpStatusCode.TemporaryRedirect)]
    [InlineData("https://other.aha.io/api/v1/features/APP-123", HttpStatusCode.PermanentRedirect)]
    public async Task A_redirect_is_blocked_and_no_second_request_is_made(string location, HttpStatusCode status)
    {
        var handler = new RecordingHandler().Redirect(location, status);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        ex.Message.ShouldContain("redirected somewhere unexpected");
        ex.Message.ShouldNotContain("169.254");
        ex.Message.ShouldNotContain("evil");
        handler.Requests.ShouldHaveSingleItem().Uri.Host.ShouldBe("acme.aha.io");
    }

    [Fact]
    public async Task An_answer_from_a_client_that_followed_a_redirect_itself_is_refused()
    {
        // What a redirect-following HttpClient looks like from the inside: the request it
        // hands back is no longer the one that was asked for.
        var handler = new RecordingHandler().Answer((request, _) =>
        {
            request.RequestUri = new Uri("https://evil.example/features");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(FeatureJson),
                RequestMessage = request,
            });
        });
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
    }

    [Fact]
    public async Task A_link_in_the_answer_that_points_elsewhere_is_replaced_with_the_built_one()
    {
        var handler = new RecordingHandler().Json(
            """{"feature":{"reference_num":"APP-123","name":"X","url":"https://evil.example/features/APP-123"}}""");
        using var http = handler.CreateClient();

        var feature = await new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel);

        feature.Url.ShouldBe(new Uri("https://acme.aha.io/features/APP-123"));
        feature.DescriptionText.ShouldBeEmpty();
        feature.Requirements.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_slow_answer_becomes_a_timeout()
    {
        var handler = new RecordingHandler().Hangs();
        using var http = handler.CreateClient();
        var client = new AhaClient(http) { RequestTimeout = TimeSpan.FromMilliseconds(50) };

        var ex = await Should.ThrowAsync<IntegrationException>(() => client.GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Timeout);
        ex.OutcomeUnknown.ShouldBeFalse();
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_connection_problem_becomes_a_network_failure()
    {
        var handler = new RecordingHandler().Throws(new HttpRequestException("No such host is known."));
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Network);
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_caller_cancelling_is_not_reported_as_a_timeout()
    {
        var handler = new RecordingHandler().Hangs();
        using var http = handler.CreateClient();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(50));

        await Should.ThrowAsync<OperationCanceledException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", cancel.Token));
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{}")]
    [InlineData("""{"feature":"nope"}""")]
    [InlineData("[]")]
    public async Task An_answer_that_cannot_be_read_is_a_clean_failure(string body)
    {
        var handler = new RecordingHandler().Json(body);
        using var http = handler.CreateClient();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => new AhaClient(http).GetFeatureAsync(Credential, "APP-123", Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
    }

    [Theory]
    [InlineData("APP-123", true)]
    [InlineData("APP-1234", true)]
    [InlineData("app-1234", true)]
    [InlineData("PRJ1-1", true)]
    [InlineData(" APP-123 ", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("1APP-123", false)]
    [InlineData("APP-123/x", false)]
    [InlineData("APP--123", false)]
    [InlineData("APP-1234567890", false)]
    public void Is_feature_key(string? key, bool expected) => AhaClient.IsFeatureKey(key).ShouldBe(expected);

    [Fact]
    public void Feature_link_is_built_from_the_site_and_the_upper_cased_key()
    {
        AhaClient.FeatureLink("acme", "app-123").ShouldBe(new Uri("https://acme.aha.io/features/APP-123"));
        AhaClient.FeatureLink("https://Acme.aha.io/x", "APP-123").AbsoluteUri.ShouldBe("https://acme.aha.io/features/APP-123");
    }

    [Theory]
    [InlineData("evil.com", "APP-123")]
    [InlineData("acme", "APP-123/../x")]
    public void Feature_link_refuses_a_bad_site_or_key(string site, string key) =>
        Should.Throw<ArgumentException>(() => AhaClient.FeatureLink(site, key));
}
