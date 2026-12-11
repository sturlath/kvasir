using System.ComponentModel;
using GitHub.Copilot;
using Kvasir.AI.Models;
using Kvasir.Core.Settings;
using CopilotMemory = GitHub.Copilot.MemoryConfiguration;
using PermissionDecision = GitHub.Copilot.Rpc.PermissionDecision;

namespace Kvasir.AI.Providers;

/// <summary>
/// GitHub Copilot through the GitHub Copilot SDK. The SDK starts the Copilot runtime it ships with
/// (pinned by the package, not the 'copilot' command on PATH) and signs in as the user who signed in
/// to GitHub Copilot CLI on this machine. Every call starts a fresh runtime and session and deletes
/// the session afterwards, so nothing carries over between calls and nothing is left in the user's
/// Copilot history. Kvasir's system prompt replaces Copilot's own, and every tool, MCP server,
/// skill, instruction file and memory is switched off: the model can only return text.
/// </summary>
/// <remarks>
/// The client runs in <see cref="CopilotClientMode.CopilotCli"/> mode with everything switched off
/// one by one. <see cref="CopilotClientMode.Empty"/> would be stricter, but it needs its own Copilot
/// home and keeps credentials out of the system keychain, so it can't see the CLI user's sign-in.
/// <see cref="ModelRequest.MaxOutputTokens"/> isn't passed on: the only setting for it is
/// experimental, and when a reply hits the cap the runtime makes up to three follow-up calls and
/// returns just the last piece. Copilot charges per request, not per token.
/// </remarks>
public sealed class CopilotModel(string? model, TimeSpan timeout, string? runtimePath = null) : IKvasirModel
{
    /// <summary>The MCP server the Copilot runtime connects by default, which Kvasir turns off.</summary>
    internal const string DefaultMcpServer = "github-mcp-server";

    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(5);

    public ProviderKind Kind => ProviderKind.GitHubCopilot;

    public string DisplayName => string.IsNullOrWhiteSpace(model) ? "GitHub Copilot" : $"GitHub Copilot ({model})";

    public TimeSpan Timeout { get; } = timeout;

    /// <summary>Sees every session event. Lets the live conformance tests check what was loaded.</summary>
    internal Action<SessionEvent>? EventObserver { get; init; }

    public async Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var workDir = Path.Combine(Path.GetTempPath(), "kvasir-copilot");
        Directory.CreateDirectory(workDir);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(Timeout);
        var token = timeoutCts.Token;

        var calls = new CallObserver(EventObserver);
        var client = new CopilotClient(BuildClientOptions(workDir, runtimePath));
        CopilotSession? session = null;
        var answered = false;
        try
        {
            await StartAsync(client, token).ConfigureAwait(false);

            var auth = await client.GetAuthStatusAsync(token).ConfigureAwait(false);
            if (!auth.IsAuthenticated)
            {
                throw NotSignedIn();
            }

            var config = BuildSessionConfig(model, request, workDir);
            config.OnEvent = calls.Observe;
            session = await client.CreateSessionAsync(config, token).ConfigureAwait(false);

            var reply = await session.SendAndWaitAsync(
                new MessageOptions { Prompt = TranscriptFormatter.Flatten(request.Turns) }, Timeout, token).ConfigureAwait(false);
            var text = reply?.Data.Content;
            if (string.IsNullOrWhiteSpace(text))
            {
                throw calls.LastError is { } error
                    ? Classify(error.StatusCode, error.Message, model)
                    : new KvasirModelException(ModelFailure.Failed, "GitHub Copilot sent an empty reply.");
            }

            answered = true;
            return new ModelReply(text, calls.InputTokens, calls.OutputTokens);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw TimedOut(ex);
        }
        catch (TimeoutException ex)
        {
            throw TimedOut(ex);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            var error = calls.LastError;
            throw Classify(error?.StatusCode, error?.Message ?? ex.Message, model, ex);
        }
        finally
        {
            await ShutDownAsync(client, session, answered).ConfigureAwait(false);
        }

        KvasirModelException TimedOut(Exception inner) =>
            new(ModelFailure.Timeout, $"GitHub Copilot didn't answer within {Timeout.TotalSeconds:0} seconds.", inner);
    }

    internal static CopilotClientOptions BuildClientOptions(string workDir, string? runtimePath) => new()
    {
        Mode = CopilotClientMode.CopilotCli,
        UseLoggedInUser = true,
        WorkingDirectory = workDir,
        Connection = string.IsNullOrWhiteSpace(runtimePath) ? null : RuntimeConnection.ForStdio(runtimePath),
    };

    internal static SessionConfig BuildSessionConfig(string? model, ModelRequest request, string workDir)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new SessionConfig
        {
            Model = string.IsNullOrWhiteSpace(model) ? null : model,
            SystemMessage = new SystemMessageConfig { Mode = SystemMessageMode.Replace, Content = request.SystemPrompt },
            Streaming = false,

            // No tools of any kind, and refuse anything that still asks.
            AvailableTools = [],
            OnPermissionRequest = RejectAll,
            McpServers = new Dictionary<string, McpServerConfig>(),
            DisabledMcpServers = [DefaultMcpServer],

            // Nothing from the user's or any project's setup.
            SkipCustomInstructions = true,
            EnableOnDemandInstructionDiscovery = false,
            EnableConfigDiscovery = false,
            EnableSkills = false,
            EnableFileHooks = false,
            CustomAgentsLocalOnly = true,
            EnableHostGitOperations = false,
            WorkingDirectory = workDir,

            // Nothing remembered between calls.
            EnableSessionStore = false,
            SkipEmbeddingRetrieval = true,
            Memory = new CopilotMemory { Enabled = false },
            InfiniteSessions = new InfiniteSessionConfig { Enabled = false },
        };
    }

    // PermissionDecision is marked experimental (GHCP001), but a handler that answers is the only way
    // to refuse a request: without one, requests are left pending.
#pragma warning disable GHCP001

    /// <summary>The model has no tools, so any permission request is refused.</summary>
    internal static Task<PermissionDecision> RejectAll(PermissionRequest request, PermissionInvocation invocation) =>
        Task.FromResult(PermissionDecision.Reject("Kvasir gives the model no tools."));
#pragma warning restore GHCP001

    /// <summary>Turns a Copilot error into something the Setup screen can explain.</summary>
    internal static KvasirModelException Classify(int? statusCode, string? message, string? model, Exception? inner = null)
    {
        var text = (message ?? "").Trim();
        if (statusCode == 401 || ContainsAny(text, "OAuth token", "not authenticated", "not logged in", "/login"))
        {
            return NotSignedIn(inner);
        }

        if (text.Contains("model", StringComparison.OrdinalIgnoreCase) && ContainsAny(text, "not available", "not supported", "unknown model"))
        {
            return new KvasirModelException(ModelFailure.NotConfigured,
                string.IsNullOrWhiteSpace(model)
                    ? "GitHub Copilot's default model isn't available to your account. Choose a model in Settings."
                    : $"GitHub Copilot can't use the model '{model}' for your account. Choose another model in Settings, or leave it empty.",
                inner);
        }

        if (statusCode == 403 || ContainsAny(text, "forbidden", "access denied", "not enabled"))
        {
            return new KvasirModelException(ModelFailure.Refused,
                "GitHub Copilot refused the request. Check that the account you signed in with has Copilot, and that your organisation allows it.",
                inner);
        }

        if (statusCode == 429 || ContainsAny(text, "rate limit", "quota"))
        {
            return new KvasirModelException(ModelFailure.Failed,
                "GitHub Copilot is limiting your requests right now. Wait a minute and try again.", inner);
        }

        var shortText = text.Length > 300 ? text[..300] + "…" : text;
        return new KvasirModelException(ModelFailure.Failed,
            $"GitHub Copilot failed: {(shortText.Length == 0 ? "no details" : shortText)}", inner);
    }

    private static KvasirModelException NotSignedIn(Exception? inner = null) =>
        new(ModelFailure.NotSignedIn, "GitHub Copilot isn't signed in. Open a terminal, run 'copilot', and sign in with /login.", inner);

    private static async Task StartAsync(CopilotClient client, CancellationToken cancellationToken)
    {
        try
        {
            await client.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or DirectoryNotFoundException)
        {
            throw new KvasirModelException(ModelFailure.NotInstalled,
                "Kvasir couldn't start GitHub Copilot: the Copilot runtime that comes with Kvasir is missing. Reinstall Kvasir.", ex);
        }
    }

    /// <summary>
    /// Deletes the session so the conversation isn't kept in the user's Copilot history, then stops
    /// the runtime. After a cancel or failure the turn is aborted first and the runtime is killed.
    /// Every graceful step has a deadline, and a step that fails or runs late means the runtime is
    /// killed. Nothing here throws, so cleanup can't hide the call's own reply or error.
    /// </summary>
    private static async Task ShutDownAsync(CopilotClient client, CopilotSession? session, bool answered)
    {
        using var cleanup = new CancellationTokenSource(CleanupTimeout);
        var graceful = answered;
        if (session is not null)
        {
            var sessionId = session.SessionId;
            if (!answered)
            {
                await TryAsync(() => session.AbortAsync(cleanup.Token).WaitAsync(cleanup.Token)).ConfigureAwait(false);
            }

            graceful &= await TryAsync(() => session.DisposeAsync().AsTask().WaitAsync(cleanup.Token)).ConfigureAwait(false);
            graceful &= await TryAsync(() => client.DeleteSessionAsync(sessionId, cleanup.Token).WaitAsync(cleanup.Token)).ConfigureAwait(false);
        }

        if (!graceful || !await TryAsync(() => client.StopAsync().WaitAsync(cleanup.Token)).ConfigureAwait(false))
        {
            await TryAsync(() => client.ForceStopAsync().WaitAsync(CleanupTimeout)).ConfigureAwait(false);
        }

        await TryAsync(() => client.DisposeAsync().AsTask().WaitAsync(CleanupTimeout)).ConfigureAwait(false);
    }

    /// <summary>Runs one best-effort cleanup step and says whether it finished in time.</summary>
    private static async Task<bool> TryAsync(Func<Task> step)
    {
        try
        {
            await step().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The SDK documents few of its cleanup exceptions, and none of them may replace the
            // call's own result: a failed or late step just means the next, harder step runs.
            return false;
        }
    }

    private static bool ContainsAny(string text, params string[] needles) =>
        needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds up token usage and keeps the last session error. Events arrive on other threads.</summary>
    private sealed class CallObserver(Action<SessionEvent>? next)
    {
        private readonly Lock _gate = new();
        private long? _inputTokens;
        private long? _outputTokens;
        private SessionErrorData? _lastError;

        public int? InputTokens
        {
            get
            {
                lock (_gate)
                {
                    return Clamp(_inputTokens);
                }
            }
        }

        public int? OutputTokens
        {
            get
            {
                lock (_gate)
                {
                    return Clamp(_outputTokens);
                }
            }
        }

        public SessionErrorData? LastError
        {
            get
            {
                lock (_gate)
                {
                    return _lastError;
                }
            }
        }

        public void Observe(SessionEvent evt)
        {
            lock (_gate)
            {
                switch (evt)
                {
                    case AssistantUsageEvent usage:
                        _inputTokens = Add(_inputTokens, usage.Data.InputTokens);
                        _outputTokens = Add(_outputTokens, usage.Data.OutputTokens);
                        break;
                    case SessionErrorEvent error:
                        _lastError = error.Data;
                        break;
                }
            }

            next?.Invoke(evt);
        }

        private static long? Add(long? total, long? value) => value is null ? total : (total ?? 0) + value;

        private static int? Clamp(long? value) => value is null ? null : (int)Math.Min(value.Value, int.MaxValue);
    }
}
