using Kvasir.AI.Models;
using Kvasir.Core.Settings;

namespace Kvasir.AI.Providers;

/// <summary>
/// Local mode: creates the provider the user chose in Settings, and checks providers for the
/// Settings screen. Hosted mode uses a provider fixed by configuration instead.
/// </summary>
public sealed class ModelProviderFactory(IUserSettingsStore settingsStore) : IModelProviderFactory
{
    internal static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(3);
    internal static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(90);

    internal const string CheckSystemPrompt = "You are a connectivity check. Reply with exactly the word OK and nothing else.";

    public async Task<IKvasirModel?> CurrentAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        return settings.Provider is { } kind ? Create(kind, settings, CallTimeout) : null;
    }

    public async Task<ProviderStatus> CheckAsync(ProviderKind kind, CancellationToken cancellationToken)
    {
        IKvasirModel model;
        try
        {
            model = Create(kind, await settingsStore.LoadAsync(cancellationToken).ConfigureAwait(false), CheckTimeout);
        }
        catch (KvasirModelException ex)
        {
            return new ProviderStatus(kind, false, ex.Message, HowToFix(kind, ex.Failure));
        }

        return await CheckAsync(model, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks a provider with one real, tiny call. Never throws.</summary>
    internal static async Task<ProviderStatus> CheckAsync(IKvasirModel model, CancellationToken cancellationToken)
    {
        try
        {
            var reply = await model.CompleteAsync(
                new ModelRequest(CheckSystemPrompt, [new ModelTurn(ModelRole.User, "Connectivity check.")], MaxOutputTokens: 20),
                cancellationToken).ConfigureAwait(false);
            var ok = reply.Text.Contains("OK", StringComparison.OrdinalIgnoreCase);
            return ok
                ? new ProviderStatus(model.Kind, true, $"{model.DisplayName} answered.")
                : new ProviderStatus(model.Kind, false, $"{model.DisplayName} answered, but not as expected: \"{Shorten(reply.Text)}\"");
        }
        catch (KvasirModelException ex)
        {
            return new ProviderStatus(model.Kind, false, ex.Message, HowToFix(model.Kind, ex.Failure));
        }
    }

    private static IKvasirModel Create(ProviderKind kind, KvasirSettings settings, TimeSpan timeout) => kind switch
    {
        ProviderKind.ClaudeCode => new ClaudeCodeModel(settings.ClaudeModel, timeout),
        ProviderKind.GitHubCopilot => new CopilotModel(settings.CopilotModel, timeout),
        ProviderKind.Foundry => settings.FoundryFamily == FoundryModelFamily.Gpt
            ? FoundryOpenAiModel.FromSettings(settings, timeout)
            : FoundryModel.FromSettings(settings, timeout),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    internal static string? HowToFix(ProviderKind kind, ModelFailure failure) => (kind, failure) switch
    {
        (ProviderKind.ClaudeCode, ModelFailure.NotInstalled) => "Install Claude Code (https://claude.com/claude-code), then restart Kvasir.",
        (ProviderKind.ClaudeCode, ModelFailure.NotSignedIn) => "Open a terminal, type 'claude', and sign in with your Claude account.",
        (ProviderKind.GitHubCopilot, ModelFailure.NotSignedIn) =>
            "Kvasir brings its own Copilot runtime, but you sign in once with GitHub Copilot CLI: install it " +
            "(winget install GitHub.Copilot), type 'copilot' in a terminal and use /login.",
        (ProviderKind.GitHubCopilot, ModelFailure.NotInstalled) => "Kvasir's Copilot runtime is missing. Rebuild Kvasir, then restart it.",
        (ProviderKind.Foundry, ModelFailure.NotConfigured) => "Enter the Foundry resource and deployment names below.",
        (ProviderKind.Foundry, ModelFailure.NotSignedIn) => "Open a terminal and run 'az login', then check again.",
        _ => null,
    };

    private static string Shorten(string text) => text.Length > 80 ? text[..80] + "…" : text;
}
