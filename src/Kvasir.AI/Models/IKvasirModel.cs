using Kvasir.Core.Settings;

namespace Kvasir.AI.Models;

/// <summary>
/// One AI provider. Kvasir owns the conversation state and sends the whole transcript on every
/// call, so a provider keeps no session. Providers must run with every built-in tool disabled:
/// the model can only return text.
/// </summary>
public interface IKvasirModel
{
    ProviderKind Kind { get; }

    /// <summary>A short name for the header, e.g. "Claude Code (sonnet)".</summary>
    string DisplayName { get; }

    Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken);
}

public enum ModelRole
{
    User,
    Assistant,
}

public sealed record ModelTurn(ModelRole Role, string Text);

/// <param name="JsonReply">The reply must be one JSON object. Providers that can enforce it do; the others rely on the prompt.</param>
public sealed record ModelRequest(string SystemPrompt, IReadOnlyList<ModelTurn> Turns, int MaxOutputTokens = 4000, bool JsonReply = false);

public sealed record ModelReply(string Text, int? InputTokens = null, int? OutputTokens = null);

/// <summary>What went wrong, in terms the Setup screen can explain.</summary>
public enum ModelFailure
{
    NotInstalled,
    NotSignedIn,
    NotConfigured,
    Timeout,
    Refused,
    Failed,
}

/// <summary>A provider failure with a message a business user can act on.</summary>
public sealed class KvasirModelException(ModelFailure failure, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public ModelFailure Failure { get; } = failure;
}

/// <summary>Result of checking whether a provider can be used on this machine.</summary>
public sealed record ProviderStatus(ProviderKind Kind, bool Available, string Summary, string? HowToFix = null);

/// <summary>Creates the configured provider and checks providers for the Setup screen.</summary>
public interface IModelProviderFactory
{
    /// <summary>The provider to use for this user, or null when none is chosen yet.</summary>
    Task<IKvasirModel?> CurrentAsync(CancellationToken cancellationToken);

    /// <summary>Checks one provider with a real, tiny call. Never throws.</summary>
    Task<ProviderStatus> CheckAsync(ProviderKind kind, CancellationToken cancellationToken);
}
