using System.Net;
using System.Text.Json;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Azure.Identity;
using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Kvasir.Core.Settings;
using Shouldly;

namespace Kvasir.AI.Tests.Providers;

public sealed class FoundryModelTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData(null, "claude-sonnet")]
    [InlineData("kvasir-ai", null)]
    [InlineData(" ", "claude-sonnet")]
    [InlineData("kvasir-ai", "  ")]
    public void Settings_without_a_resource_and_deployment_are_not_configured(string? resource, string? deployment)
    {
        var settings = new KvasirSettings { FoundryResource = resource, FoundryDeployment = deployment };

        var ex = Should.Throw<KvasirModelException>(() => FoundryModel.FromSettings(settings, Timeout));

        ex.Failure.ShouldBe(ModelFailure.NotConfigured);
    }

    [Fact]
    public void Complete_settings_give_a_model()
    {
        var settings = new KvasirSettings { FoundryResource = "kvasir-ai", FoundryDeployment = "claude-sonnet", FoundryTenantId = "contoso.example" };

        var model = FoundryModel.FromSettings(settings, Timeout);

        model.Resource.ShouldBe("kvasir-ai");
        model.TenantId.ShouldBe("contoso.example");
        model.Timeout.ShouldBe(Timeout);
        model.DisplayName.ShouldBe("Azure AI Foundry (claude-sonnet)");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" contoso.example ", "contoso.example")]
    public void The_tenant_is_passed_to_az_login_only_when_set(string? tenantId, string? expected) =>
        FoundryModel.BuildCredentialOptions(tenantId).TenantId.ShouldBe(expected);

    [Fact]
    public void The_request_carries_the_whole_transcript_and_no_tools()
    {
        var request = new ModelRequest("You are Kvasir.",
        [
            new ModelTurn(ModelRole.User, "Start the interview."),
            new ModelTurn(ModelRole.Assistant, "What problem are you solving?"),
            new ModelTurn(ModelRole.User, "[A1] Weights are typed in twice."),
        ], MaxOutputTokens: 1234);

        var parameters = FoundryModel.BuildParams("claude-sonnet", request);

        parameters.Model.Raw().ShouldBe("claude-sonnet");
        parameters.MaxTokens.ShouldBe(1234);
        parameters.System.ShouldNotBeNull();
        parameters.System.TryPickString(out var system).ShouldBeTrue();
        system.ShouldBe("You are Kvasir.");
        parameters.Tools.ShouldBeNull();
        parameters.Messages.Count.ShouldBe(3);
        parameters.Messages[0].TryPickUser(out _).ShouldBeTrue();
        parameters.Messages[1].TryPickAssistant(out _).ShouldBeTrue();
        parameters.Messages[2].TryPickUser(out _).ShouldBeTrue();
        parameters.Messages[2].Content.TryPickString(out var last).ShouldBeTrue();
        last.ShouldBe("[A1] Weights are typed in twice.");
    }

    [Fact]
    public void A_reply_gives_its_text_and_token_usage()
    {
        var message = MessageFromJson("""
            {"id":"msg_1","type":"message","role":"assistant","model":"claude-sonnet",
             "content":[{"type":"text","text":"Hello "},{"type":"text","text":"there."}],
             "stop_reason":"end_turn","stop_sequence":null,
             "usage":{"input_tokens":321,"output_tokens":12}}
            """);

        var reply = FoundryModel.ToReply(message);

        reply.Text.ShouldBe("Hello there.");
        reply.InputTokens.ShouldBe(321);
        reply.OutputTokens.ShouldBe(12);
    }

    [Fact]
    public void A_refusal_is_reported_as_refused()
    {
        var message = MessageFromJson("""
            {"id":"msg_2","type":"message","role":"assistant","model":"claude-sonnet",
             "content":[{"type":"text","text":"I can't help with that."}],
             "stop_reason":"refusal","stop_sequence":null,
             "usage":{"input_tokens":10,"output_tokens":5}}
            """);

        Should.Throw<KvasirModelException>(() => FoundryModel.ToReply(message)).Failure.ShouldBe(ModelFailure.Refused);
    }

    [Fact]
    public void An_empty_reply_fails()
    {
        var message = MessageFromJson("""
            {"id":"msg_3","type":"message","role":"assistant","model":"claude-sonnet",
             "content":[],"stop_reason":"end_turn","stop_sequence":null,
             "usage":{"input_tokens":10,"output_tokens":0}}
            """);

        Should.Throw<KvasirModelException>(() => FoundryModel.ToReply(message)).Failure.ShouldBe(ModelFailure.Failed);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ModelFailure.NotSignedIn)]
    [InlineData(HttpStatusCode.Forbidden, ModelFailure.NotSignedIn)]
    [InlineData(HttpStatusCode.NotFound, ModelFailure.NotConfigured)]
    [InlineData(HttpStatusCode.RequestTimeout, ModelFailure.Timeout)]
    [InlineData(HttpStatusCode.GatewayTimeout, ModelFailure.Timeout)]
    [InlineData(HttpStatusCode.TooManyRequests, ModelFailure.Failed)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ModelFailure.Failed)]
    [InlineData(HttpStatusCode.BadRequest, ModelFailure.Failed)]
    public void Http_statuses_map_to_a_failure_the_setup_screen_can_explain(HttpStatusCode status, ModelFailure expected) =>
        FoundryModel.FromStatus(status, "kvasir-ai", "claude-sonnet", Timeout).Failure.ShouldBe(expected);

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public void Not_signed_in_mentions_az_login_and_the_role(HttpStatusCode status)
    {
        var ex = FoundryModel.FromStatus(status, "kvasir-ai", "claude-sonnet", Timeout);

        ex.Message.ShouldContain("az login");
        ex.Message.ShouldContain("Foundry User");
        ex.Message.ShouldContain("Cognitive Services User");
    }

    [Fact]
    public void A_missing_deployment_names_it() =>
        FoundryModel.FromStatus(HttpStatusCode.NotFound, "kvasir-ai", "claude-sonnet", Timeout).Message.ShouldContain("'claude-sonnet'");

    [Fact]
    public void No_azure_cli_means_not_installed() =>
        FoundryModel.Classify(new CredentialUnavailableException("Azure CLI not installed"), "r", "d", Timeout)
            .Failure.ShouldBe(ModelFailure.NotInstalled);

    [Fact]
    public void No_az_login_means_not_signed_in() =>
        FoundryModel.Classify(new CredentialUnavailableException("Please run 'az login' to set up account"), "r", "d", Timeout)
            .Failure.ShouldBe(ModelFailure.NotSignedIn);

    [Fact]
    public void A_failed_azure_sign_in_means_not_signed_in() =>
        FoundryModel.Classify(new AuthenticationFailedException("AADSTS50076: MFA required"), "r", "d", Timeout)
            .Failure.ShouldBe(ModelFailure.NotSignedIn);

    [Fact]
    public void A_cancelled_http_call_is_a_timeout()
    {
        var ex = FoundryModel.Classify(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"), "r", "d", Timeout);

        ex.Failure.ShouldBe(ModelFailure.Timeout);
        ex.Message.ShouldContain("30 seconds");
    }

    [Fact]
    public void An_unknown_resource_host_is_not_configured()
    {
        var dns = new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known.");

        var ex = FoundryModel.Classify(new AnthropicIOException("I/O error", dns), "no-such-resource", "d", Timeout);

        ex.Failure.ShouldBe(ModelFailure.NotConfigured);
        ex.Message.ShouldContain("'no-such-resource'");
    }

    [Fact]
    public void Anything_else_fails_with_a_short_message()
    {
        var ex = FoundryModel.Classify(new HttpRequestException(new string('x', 1000)), "r", "d", Timeout);

        ex.Failure.ShouldBe(ModelFailure.Failed);
        ex.Message.Length.ShouldBeLessThan(400);
    }

    private static Message MessageFromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Message.FromRawUnchecked(doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()));
    }
}
