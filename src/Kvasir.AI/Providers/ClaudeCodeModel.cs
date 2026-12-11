using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Kvasir.AI.Models;
using Kvasir.Core.Settings;

namespace Kvasir.AI.Providers;

/// <summary>
/// Calls the local Claude Code CLI in print mode, using the user's own Claude sign-in. The Claude
/// Agent SDK has no .NET version, so a subprocess is the documented route. Every built-in tool,
/// MCP server, skill, hook and settings file is switched off, and it runs from an empty folder so
/// no project CLAUDE.md is picked up: the model can only return text.
/// </summary>
public sealed class ClaudeCodeModel(string? model, TimeSpan timeout, string executable = "claude") : IKvasirModel
{
    public ProviderKind Kind => ProviderKind.ClaudeCode;

    public string DisplayName => string.IsNullOrWhiteSpace(model) ? "Claude Code" : $"Claude Code ({model})";

    public async Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var workDir = Path.Combine(Path.GetTempPath(), "kvasir-claude");
        Directory.CreateDirectory(workDir);
        var systemFile = Path.Combine(workDir, $"system-{Guid.NewGuid():N}.md");
        await File.WriteAllTextAsync(systemFile, request.SystemPrompt, cancellationToken).ConfigureAwait(false);

        try
        {
            var startInfo = new ProcessStartInfo(executable)
            {
                WorkingDirectory = workDir,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var arg in BuildArguments(systemFile, model))
            {
                startInfo.ArgumentList.Add(arg);
            }

            using var process = new Process { StartInfo = startInfo };
            try
            {
                process.Start();
            }
            catch (Win32Exception ex)
            {
                throw new KvasirModelException(ModelFailure.NotInstalled,
                    "Claude Code isn't installed on this machine (the 'claude' command wasn't found).", ex);
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);

            var stdout = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            try
            {
                try
                {
                    await process.StandardInput.WriteAsync(TranscriptFormatter.Flatten(request.Turns).AsMemory(), timeoutCts.Token).ConfigureAwait(false);
                    await process.StandardInput.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
                    process.StandardInput.Close();
                }
                catch (IOException ex)
                {
                    // The CLI quit before reading the prompt (for example: not signed in). Its own
                    // error output says why.
                    KillTree(process);
                    await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
                    var early = await stderr.ConfigureAwait(false);
                    throw Classify(string.IsNullOrWhiteSpace(early) ? ex.Message : early, process.ExitCode);
                }

                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
                var output = await stdout.ConfigureAwait(false);
                var errors = await stderr.ConfigureAwait(false);
                return ParseOutput(output, errors, process.ExitCode);
            }
            catch (OperationCanceledException ex)
            {
                KillTree(process);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new KvasirModelException(ModelFailure.Timeout,
                    $"Claude Code didn't answer within {timeout.TotalSeconds:0} seconds.", ex);
            }
        }
        finally
        {
            TryDelete(systemFile);
        }
    }

    internal static IReadOnlyList<string> BuildArguments(string systemPromptFile, string? model)
    {
        var args = new List<string>
        {
            "-p",
            "--output-format", "json",
            "--system-prompt-file", systemPromptFile,
            "--tools", "",
            "--strict-mcp-config",
            "--restricted",
            "--disable-slash-commands",
            "--no-session-persistence",
            "--max-turns", "1",
        };
        if (!string.IsNullOrWhiteSpace(model))
        {
            args.Add("--model");
            args.Add(model);
        }

        return args;
    }

    internal static ModelReply ParseOutput(string stdout, string stderr, int exitCode)
    {
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(stdout);
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw Classify(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr, exitCode);
        }

        var isError = root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True;
        var result = root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? "" : "";
        if (isError || exitCode != 0 || string.IsNullOrWhiteSpace(result))
        {
            throw Classify(string.IsNullOrWhiteSpace(result) ? stderr : result, exitCode);
        }

        int? inTokens = null, outTokens = null;
        if (root.TryGetProperty("usage", out var usage))
        {
            // Most of the prompt is cached after the first turn, so cached tokens count as input too.
            foreach (var name in new[] { "input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens" })
            {
                if (usage.TryGetProperty(name, out var value) && value.TryGetInt32(out var count))
                {
                    inTokens = (inTokens ?? 0) + count;
                }
            }

            if (usage.TryGetProperty("output_tokens", out var o) && o.TryGetInt32(out var ov))
            {
                outTokens = ov;
            }
        }

        return new ModelReply(result, inTokens, outTokens);
    }

    private static KvasirModelException Classify(string message, int exitCode)
    {
        var text = message.Trim();
        if (text.Contains("login", StringComparison.OrdinalIgnoreCase)
            || text.Contains("not logged in", StringComparison.OrdinalIgnoreCase)
            || text.Contains("authenticat", StringComparison.OrdinalIgnoreCase)
            || text.Contains("API key", StringComparison.OrdinalIgnoreCase))
        {
            return new KvasirModelException(ModelFailure.NotSignedIn,
                "Claude Code isn't signed in. Open a terminal, run 'claude', and sign in once.");
        }

        var shortText = text.Length > 300 ? text[..300] + "…" : text;
        return new KvasirModelException(ModelFailure.Failed,
            $"Claude Code failed (exit code {exitCode}): {(shortText.Length == 0 ? "no output" : shortText)}");
    }

    private static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Already gone.
        }
        catch (Win32Exception)
        {
            // Couldn't kill; nothing more to do.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // A leftover temp file is harmless.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }
}
