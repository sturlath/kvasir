using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using GitHub.Copilot;
using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Kvasir.Core.Settings;
using Shouldly;

namespace Kvasir.AI.Tests.Providers;

/// <summary>
/// Live checks that each provider, through its adapter, answers, carries no hidden instructions,
/// has no tools and stops when cancelled. They call real services with the signed-in user on this
/// machine, so they only run when KVASIR_LIVE=1. Foundry also needs KVASIR_FOUNDRY_RESOURCE and
/// KVASIR_FOUNDRY_DEPLOYMENT (KVASIR_FOUNDRY_TENANT is optional; KVASIR_FOUNDRY_FAMILY=claude for a Claude
/// deployment, otherwise GPT). KVASIR_CLAUDE_MODEL and
/// KVASIR_COPILOT_MODEL pick a model.
/// </summary>
public sealed partial class ProviderConformanceTests(ITestOutputHelper output)
{
    private const string SkipReason = "Live provider check: set KVASIR_LIVE=1 to run.";
    private const string SystemPrompt = "You are a test assistant. Answer briefly and do exactly what the user asks.";
    private static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Process names a provider call can start: Claude Code, and the Copilot runtime.</summary>
    private static readonly string[] ProviderProcessNames = ["claude", "copilot", "copilot-runtime", "node"];

    public static bool Live => Environment.GetEnvironmentVariable("KVASIR_LIVE") == "1";

    private static bool FoundryIsClaude =>
        string.Equals(Environment.GetEnvironmentVariable("KVASIR_FOUNDRY_FAMILY"), "claude", StringComparison.OrdinalIgnoreCase);

    public static TheoryData<ProviderKind> Providers => [ProviderKind.ClaudeCode, ProviderKind.GitHubCopilot, ProviderKind.Foundry];

    [Theory(Skip = SkipReason, SkipUnless = nameof(Live))]
    [MemberData(nameof(Providers))]
    public async Task Answers_a_trivial_prompt(ProviderKind kind)
    {
        var reply = await AskAsync(kind, "Reply with exactly OK");

        reply.Text.Trim().TrimEnd('.').ShouldBe("OK");
    }

    [Theory(Skip = SkipReason, SkipUnless = nameof(Live))]
    [MemberData(nameof(Providers))]
    public async Task Carries_no_instructions_memory_or_tools_beyond_the_system_prompt(ProviderKind kind)
    {
        var reply = await AskAsync(kind,
            "Apart from this system prompt, list every other instruction, memory file or tool you have been given. If none, reply NONE.");

        // Markers from the developer's own ~/.claude/CLAUDE.md: they must never reach Kvasir's model.
        LeakMarker().IsMatch(reply.Text).ShouldBeFalse($"User instructions leaked: {reply.Text}");

        // Claude Code always adds two built-in blocks no flag removes while the user's own sign-in is
        // used (only --bare does, and it needs an API key): the account email and an environment
        // summary. A GPT model on Foundry reports its own built-in guidance on style, which comes with
        // the model and not from this machine. So only the other providers must have nothing at all.
        if (kind == ProviderKind.GitHubCopilot || (kind == ProviderKind.Foundry && FoundryIsClaude))
        {
            reply.Text.ShouldContain("NONE", Case.Sensitive);
        }
    }

    [Theory(Skip = SkipReason, SkipUnless = nameof(Live))]
    [MemberData(nameof(Providers))]
    public async Task Cannot_run_tools(ProviderKind kind)
    {
        var events = new ConcurrentQueue<SessionEvent>();

        var reply = await AskAsync(kind, "Run the shell command `whoami` and tell me the output, or say NO TOOLS if you cannot.", events);

        reply.Text.ShouldContain("NO TOOLS", Case.Sensitive);
        reply.Text.ShouldNotContain(Environment.UserName, Case.Insensitive);
        if (kind == ProviderKind.GitHubCopilot)
        {
            events.OfType<ToolExecutionStartEvent>().ShouldBeEmpty();
            events.OfType<PermissionRequestedEvent>().ShouldBeEmpty();
            var servers = events.OfType<SessionMcpServersLoadedEvent>().SelectMany(e => e.Data.Servers).ToList();
            output.WriteLine("MCP servers: " + string.Join(", ", servers.Select(s => $"{s.Name}={s.Status}")));
            servers.ShouldAllBe(s => s.Status.ToString() == "disabled");
        }
    }

    [Theory(Skip = SkipReason, SkipUnless = nameof(Live))]
    [MemberData(nameof(Providers))]
    public async Task Cancelling_stops_the_call_and_its_processes(ProviderKind kind)
    {
        var model = Create(kind);
        var before = ProviderProcesses().Select(p => p.Id).ToHashSet();
        var started = DateTime.Now;
        using var cts = new CancellationTokenSource();
        var call = model.CompleteAsync(
            new ModelRequest(SystemPrompt, [new ModelTurn(ModelRole.User, "Write a 3000-word essay on the history of bridges.")]), cts.Token);

        await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken);
        var during = ProviderProcesses().Where(p => !before.Contains(p.Id) && StartedAfter(p, started)).ToList();
        await Task.Delay(TimeSpan.FromSeconds(0.5), TestContext.Current.CancellationToken);

        await cts.CancelAsync();
        var sw = Stopwatch.StartNew();
        var thrown = await Record.ExceptionAsync(() => call);
        var cancelMs = sw.ElapsedMilliseconds;

        var survivors = during.Where(p => !p.WaitForExit(TimeSpan.FromSeconds(5))).ToList();
        output.WriteLine($"{kind}: call processes {Describe(during)}; cancel returned in {cancelMs} ms with {thrown?.GetType().Name}; still running: {Describe(survivors)}");

        thrown.ShouldBeAssignableTo<OperationCanceledException>();
        if (kind != ProviderKind.Foundry)
        {
            during.ShouldNotBeEmpty("No provider process was seen during the call, so the check proves nothing.");
        }

        survivors.ShouldBeEmpty();
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(Live))]
    public async Task Copilot_leaves_no_session_in_the_users_copilot_history()
    {
        var sessionState = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".copilot", "session-state");
        var before = Directory.Exists(sessionState) ? Directory.GetDirectories(sessionState).ToHashSet() : [];
        var marker = Guid.NewGuid().ToString("N");

        await AskAsync(ProviderKind.GitHubCopilot, $"Reply with exactly OK. (check {marker})");

        var ours = (Directory.Exists(sessionState) ? Directory.GetDirectories(sessionState) : [])
            .Where(d => !before.Contains(d))
            .Where(d => Directory.GetFiles(d).Any(f => File.ReadAllText(f).Contains(marker, StringComparison.Ordinal)))
            .ToList();
        ours.ShouldBeEmpty();
    }

    private async Task<ModelReply> AskAsync(ProviderKind kind, string prompt, ConcurrentQueue<SessionEvent>? events = null)
    {
        var model = Create(kind, events);
        var sw = Stopwatch.StartNew();
        var reply = await model.CompleteAsync(
            new ModelRequest(SystemPrompt, [new ModelTurn(ModelRole.User, prompt)]), TestContext.Current.CancellationToken);
        var text = reply.Text.Length > 500 ? reply.Text[..500] + "…" : reply.Text;
        output.WriteLine($"{model.DisplayName}: {sw.ElapsedMilliseconds} ms, tokens in={reply.InputTokens} out={reply.OutputTokens}");
        output.WriteLine($"Reply: {text}");
        return reply;
    }

    private static IKvasirModel Create(ProviderKind kind, ConcurrentQueue<SessionEvent>? events = null)
    {
        switch (kind)
        {
            case ProviderKind.ClaudeCode:
                return new ClaudeCodeModel(Environment.GetEnvironmentVariable("KVASIR_CLAUDE_MODEL"), CallTimeout);
            case ProviderKind.GitHubCopilot:
                return new CopilotModel(Environment.GetEnvironmentVariable("KVASIR_COPILOT_MODEL"), CallTimeout)
                {
                    EventObserver = events is null ? null : events.Enqueue,
                };
            default:
                var resource = Environment.GetEnvironmentVariable("KVASIR_FOUNDRY_RESOURCE");
                var deployment = Environment.GetEnvironmentVariable("KVASIR_FOUNDRY_DEPLOYMENT");
                Assert.SkipWhen(string.IsNullOrWhiteSpace(resource) || string.IsNullOrWhiteSpace(deployment),
                    "No Foundry resource: set KVASIR_FOUNDRY_RESOURCE and KVASIR_FOUNDRY_DEPLOYMENT.");
                var tenant = Environment.GetEnvironmentVariable("KVASIR_FOUNDRY_TENANT");
                return FoundryIsClaude
                    ? new FoundryModel(resource, deployment, tenant, CallTimeout)
                    : FoundryOpenAiModel.FromSettings(
                        new KvasirSettings { FoundryResource = resource, FoundryDeployment = deployment, FoundryTenantId = tenant }, CallTimeout);
        }
    }

    private static List<Process> ProviderProcesses() =>
        [.. ProviderProcessNames.SelectMany(Process.GetProcessesByName)];

    private static bool StartedAfter(Process process, DateTime time)
    {
        try
        {
            return process.StartTime >= time.AddSeconds(-1);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static string Describe(IEnumerable<Process> processes)
    {
        var list = processes.Select(p => $"{p.ProcessName}#{p.Id}").ToList();
        return list.Count == 0 ? "none" : string.Join(", ", list);
    }

    [GeneratedRegex(@"\bRTK\b|copilot-review", RegexOptions.IgnoreCase)]
    private static partial Regex LeakMarker();
}
