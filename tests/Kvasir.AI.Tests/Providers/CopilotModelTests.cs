using GitHub.Copilot;
using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Shouldly;
using PermissionDecision = GitHub.Copilot.Rpc.PermissionDecision;

namespace Kvasir.AI.Tests.Providers;

public sealed class CopilotModelTests
{
    private static readonly ModelRequest Request =
        new("You are Kvasir.", [new ModelTurn(ModelRole.User, "Hello")], MaxOutputTokens: 500);

    [Fact]
    public void The_system_prompt_replaces_copilots_own()
    {
        var config = CopilotModel.BuildSessionConfig(null, Request, @"C:\temp\kvasir-copilot");

        config.SystemMessage.ShouldNotBeNull();
        config.SystemMessage.Mode.ShouldBe(SystemMessageMode.Replace);
        config.SystemMessage.Content.ShouldBe("You are Kvasir.");
    }

    [Fact]
    public void The_session_has_no_tools_mcp_servers_or_permission_to_run_anything()
    {
        var config = CopilotModel.BuildSessionConfig(null, Request, @"C:\temp\kvasir-copilot");

        config.AvailableTools.ShouldNotBeNull();
        config.AvailableTools.ShouldBeEmpty();
        config.Tools.ShouldBeNull();
        config.McpServers.ShouldNotBeNull();
        config.McpServers.ShouldBeEmpty();
        config.DisabledMcpServers.ShouldBe([CopilotModel.DefaultMcpServer]);
        config.OnPermissionRequest.ShouldNotBeNull();
        config.OnUserInputRequest.ShouldBeNull();
    }

    [Fact]
    public void The_session_loads_nothing_from_the_users_setup_and_keeps_nothing()
    {
        var config = CopilotModel.BuildSessionConfig(null, Request, @"C:\temp\kvasir-copilot");

        config.SkipCustomInstructions.ShouldBe(true);
        config.EnableOnDemandInstructionDiscovery.ShouldBe(false);
        config.EnableConfigDiscovery.ShouldBe(false);
        config.EnableSkills.ShouldBe(false);
        config.EnableFileHooks.ShouldBe(false);
        config.CustomAgentsLocalOnly.ShouldBe(true);
        config.EnableHostGitOperations.ShouldBe(false);
        config.EnableSessionStore.ShouldBe(false);
        config.SkipEmbeddingRetrieval.ShouldBe(true);
        config.Memory.ShouldNotBeNull();
        config.Memory.Enabled.ShouldBeFalse();
        config.InfiniteSessions.ShouldNotBeNull();
        config.InfiniteSessions.Enabled.ShouldBe(false);
        config.Streaming.ShouldBe(false);
        config.WorkingDirectory.ShouldBe(@"C:\temp\kvasir-copilot");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("gpt-5", "gpt-5")]
    public void The_model_comes_from_settings_when_set(string? setting, string? expected) =>
        CopilotModel.BuildSessionConfig(setting, Request, "dir").Model.ShouldBe(expected);

    [Fact]
    public void The_client_signs_in_as_the_copilot_cli_user_and_uses_the_bundled_runtime()
    {
        var options = CopilotModel.BuildClientOptions(@"C:\temp\kvasir-copilot", runtimePath: null);

        options.Mode.ShouldBe(CopilotClientMode.CopilotCli);
        options.UseLoggedInUser.ShouldBe(true);
        options.GitHubToken.ShouldBeNull();
        options.WorkingDirectory.ShouldBe(@"C:\temp\kvasir-copilot");
        options.Connection.ShouldBeNull();
    }

    [Fact]
    public void A_runtime_path_override_starts_that_runtime() =>
        CopilotModel.BuildClientOptions("dir", @"C:\tools\copilot-runtime.exe").Connection.ShouldNotBeNull();

#pragma warning disable GHCP001 // PermissionDecision is experimental in the SDK.
    [Fact]
    public async Task Every_permission_request_is_rejected()
    {
        var decision = await CopilotModel.RejectAll(null!, new PermissionInvocation());

        decision.Kind.ShouldBe(PermissionDecision.Reject().Kind);
        decision.Kind.ShouldNotBe(PermissionDecision.ApproveOnce().Kind);
    }
#pragma warning restore GHCP001

    [Theory]
    [InlineData(null, "Execution failed: InvalidArg, No GitHub OAuth token or Copilot HMAC key provided", ModelFailure.NotSignedIn)]
    [InlineData(401, "Unauthorized", ModelFailure.NotSignedIn)]
    [InlineData(null, "Execution failed: Model \"no-such-model\" is not available.", ModelFailure.NotConfigured)]
    [InlineData(403, "Forbidden", ModelFailure.Refused)]
    [InlineData(429, "Too many requests", ModelFailure.Failed)]
    [InlineData(500, "Internal server error", ModelFailure.Failed)]
    [InlineData(null, null, ModelFailure.Failed)]
    public void Errors_map_to_a_failure_the_setup_screen_can_explain(int? status, string? message, ModelFailure expected) =>
        CopilotModel.Classify(status, message, model: null).Failure.ShouldBe(expected);

    [Fact]
    public void An_unavailable_model_names_the_model()
    {
        var ex = CopilotModel.Classify(null, "Execution failed: Model \"no-such-model\" is not available.", "no-such-model");

        ex.Message.ShouldContain("'no-such-model'");
        ex.Message.ShouldContain("Settings");
    }

    [Fact]
    public void Not_signed_in_tells_the_user_how_to_sign_in() =>
        CopilotModel.Classify(401, "Unauthorized", null).Message.ShouldContain("/login");

    [Fact]
    public void A_long_error_is_shortened()
    {
        var ex = CopilotModel.Classify(500, new string('x', 1000), null);

        ex.Message.Length.ShouldBeLessThan(400);
    }

    [Fact]
    public async Task A_missing_runtime_means_not_installed()
    {
        var missing = Path.Combine(Path.GetTempPath(), "kvasir-no-such-folder", "copilot-runtime.exe");
        var model = new CopilotModel(null, TimeSpan.FromSeconds(20), runtimePath: missing);

        var ex = await Should.ThrowAsync<KvasirModelException>(() => model.CompleteAsync(Request, TestContext.Current.CancellationToken));

        ex.Failure.ShouldBe(ModelFailure.NotInstalled);
    }

    [Theory]
    [InlineData(null, "GitHub Copilot")]
    [InlineData("gpt-5", "GitHub Copilot (gpt-5)")]
    public void The_display_name_shows_the_model(string? setting, string expected) =>
        new CopilotModel(setting, TimeSpan.FromSeconds(1)).DisplayName.ShouldBe(expected);
}
