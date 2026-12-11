using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Shouldly;

namespace Kvasir.AI.Tests.Providers;

public sealed class ClaudeCodeModelTests
{
    [Fact]
    public void Arguments_switch_off_tools_mcp_commands_and_persistence()
    {
        var args = ClaudeCodeModel.BuildArguments(@"C:\temp\system.md", model: null);

        args.ShouldContain("-p");
        ValueAfter(args, "--output-format").ShouldBe("json");
        ValueAfter(args, "--system-prompt-file").ShouldBe(@"C:\temp\system.md");
        ValueAfter(args, "--tools").ShouldBe("");
        ValueAfter(args, "--max-turns").ShouldBe("1");
        args.ShouldContain("--strict-mcp-config");
        // Load-bearing: without --restricted, ~/.claude/CLAUDE.md (and its @imports) reach the model
        // even with --system-prompt-file. Checked live with Claude Code 2.1.319.
        args.ShouldContain("--restricted");
        args.ShouldContain("--disable-slash-commands");
        args.ShouldContain("--no-session-persistence");
        args.ShouldNotContain("--model");
    }

    [Fact]
    public void A_model_is_passed_when_set()
    {
        var args = ClaudeCodeModel.BuildArguments("system.md", "sonnet");

        ValueAfter(args, "--model").ShouldBe("sonnet");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void A_blank_model_is_left_out(string? model) =>
        ClaudeCodeModel.BuildArguments("system.md", model).ShouldNotContain("--model");

    [Fact]
    public void A_success_result_gives_the_text_and_token_usage()
    {
        const string stdout = """
            {"type":"result","subtype":"success","is_error":false,"result":"Hello there.",
             "usage":{"input_tokens":120,"output_tokens":7}}
            """;

        var reply = ClaudeCodeModel.ParseOutput(stdout, stderr: "", exitCode: 0);

        reply.Text.ShouldBe("Hello there.");
        reply.InputTokens.ShouldBe(120);
        reply.OutputTokens.ShouldBe(7);
    }

    [Fact]
    public void A_result_without_usage_has_no_token_counts()
    {
        var reply = ClaudeCodeModel.ParseOutput("""{"is_error":false,"result":"OK"}""", "", 0);

        reply.Text.ShouldBe("OK");
        reply.InputTokens.ShouldBeNull();
        reply.OutputTokens.ShouldBeNull();
    }

    [Fact]
    public void An_error_result_fails_with_its_message()
    {
        const string stdout = """{"type":"result","subtype":"error_during_execution","is_error":true,"result":"API Error: 529 overloaded"}""";

        var ex = Should.Throw<KvasirModelException>(() => ClaudeCodeModel.ParseOutput(stdout, "", 1));

        ex.Failure.ShouldBe(ModelFailure.Failed);
        ex.Message.ShouldContain("529 overloaded");
        ex.Message.ShouldContain("exit code 1");
    }

    [Fact]
    public void An_error_result_about_login_means_not_signed_in()
    {
        const string stdout = """{"is_error":true,"result":"Invalid API key · Please run /login"}""";

        var ex = Should.Throw<KvasirModelException>(() => ClaudeCodeModel.ParseOutput(stdout, "", 1));

        ex.Failure.ShouldBe(ModelFailure.NotSignedIn);
    }

    [Fact]
    public void Output_that_is_not_json_with_a_login_hint_means_not_signed_in()
    {
        var ex = Should.Throw<KvasirModelException>(() =>
            ClaudeCodeModel.ParseOutput("Invalid API key", "Invalid API key · Please run /login", 1));

        ex.Failure.ShouldBe(ModelFailure.NotSignedIn);
        ex.Message.ShouldContain("sign in");
    }

    [Fact]
    public void Output_that_is_not_json_otherwise_fails_with_the_error_text()
    {
        var ex = Should.Throw<KvasirModelException>(() => ClaudeCodeModel.ParseOutput("", "Something broke", 2));

        ex.Failure.ShouldBe(ModelFailure.Failed);
        ex.Message.ShouldContain("Something broke");
    }

    [Fact]
    public void An_empty_result_with_exit_code_zero_still_fails()
    {
        var ex = Should.Throw<KvasirModelException>(() => ClaudeCodeModel.ParseOutput("""{"is_error":false,"result":""}""", "", 0));

        ex.Failure.ShouldBe(ModelFailure.Failed);
    }

    [Fact]
    public async Task A_missing_executable_means_not_installed()
    {
        var model = new ClaudeCodeModel(null, TimeSpan.FromSeconds(10), executable: "kvasir-no-such-claude-cli");

        var ex = await Should.ThrowAsync<KvasirModelException>(() => model.CompleteAsync(
            new ModelRequest("System.", [new ModelTurn(ModelRole.User, "Hi")]), TestContext.Current.CancellationToken));

        ex.Failure.ShouldBe(ModelFailure.NotInstalled);
    }

    private static string ValueAfter(IReadOnlyList<string> args, string flag)
    {
        var index = args.ToList().IndexOf(flag);
        index.ShouldBeGreaterThanOrEqualTo(0, $"{flag} is missing");
        index.ShouldBeLessThan(args.Count - 1, $"{flag} has no value");
        return args[index + 1];
    }
}
