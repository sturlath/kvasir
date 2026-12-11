using System.Collections.Concurrent;
using Azure.Core;
using Kvasir.AI.Models;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;

namespace Kvasir.AI.Providers;

/// <summary>The one AI a hosted Kvasir uses, from the server's configuration.</summary>
public sealed record FoundryConfiguration(string? Resource, string? Deployment, FoundryModelFamily Family)
{
    public bool IsComplete => !string.IsNullOrWhiteSpace(Resource) && !string.IsNullOrWhiteSpace(Deployment);
}

/// <summary>
/// Hosted mode: every user gets the same configured Foundry model, called with the app's own
/// identity. It reads no user settings and no file on the server. Calls go through
/// <see cref="AiLimiter"/>, because all users share that one identity and its quota.
/// </summary>
public sealed class ConfiguredProviderFactory(FoundryConfiguration configuration, TokenCredential credential, AiLimiter limiter, IUserContext user)
    : IModelProviderFactory
{
    public async Task<IKvasirModel?> CurrentAsync(CancellationToken cancellationToken)
    {
        var identity = await user.GetAsync(cancellationToken).ConfigureAwait(false);
        return new LimitedModel(Create(ModelProviderFactory.CallTimeout), limiter, identity.Id);
    }

    public async Task<ProviderStatus> CheckAsync(ProviderKind kind, CancellationToken cancellationToken)
    {
        try
        {
            return await ModelProviderFactory.CheckAsync(Create(ModelProviderFactory.CheckTimeout), cancellationToken).ConfigureAwait(false);
        }
        catch (KvasirModelException ex)
        {
            return new ProviderStatus(ProviderKind.Foundry, false, ex.Message);
        }
    }

    private IKvasirModel Create(TimeSpan timeout)
    {
        if (!configuration.IsComplete)
        {
            throw new KvasirModelException(ModelFailure.NotConfigured,
                "The AI isn't set up on this Kvasir server yet. Please tell the people who run it.");
        }

        return configuration.Family == FoundryModelFamily.Gpt
            ? new FoundryOpenAiModel(FoundryOpenAiModel.EndpointFor(configuration.Resource!), configuration.Deployment!.Trim(), credential, timeout)
            : new FoundryModel(configuration.Resource!.Trim(), configuration.Deployment!.Trim(), null, timeout, credential);
    }
}

/// <summary>
/// Caps how many model calls run at once: in total, and per user, so one person running all the
/// readers can't use up what everyone shares. A call over the cap waits its turn.
/// </summary>
public sealed class AiLimiter(int maxConcurrent, int maxPerUser) : IDisposable
{
    private readonly SemaphoreSlim _all = new(Math.Max(1, maxConcurrent));
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _perUser = new(StringComparer.Ordinal);
    private readonly int _maxPerUser = Math.Max(1, maxPerUser);

    public async Task<T> RunAsync<T>(string userId, Func<Task<T>> call, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);
        var mine = _perUser.GetOrAdd(userId, _ => new SemaphoreSlim(_maxPerUser));
        await mine.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _all.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await call().ConfigureAwait(false);
            }
            finally
            {
                _all.Release();
            }
        }
        finally
        {
            mine.Release();
        }
    }

    public void Dispose()
    {
        _all.Dispose();
        foreach (var gate in _perUser.Values)
        {
            gate.Dispose();
        }
    }
}

/// <summary>A model whose calls wait for a free slot in the <see cref="AiLimiter"/>.</summary>
internal sealed class LimitedModel(IKvasirModel inner, AiLimiter limiter, string userId) : IKvasirModel
{
    public ProviderKind Kind => inner.Kind;

    public string DisplayName => inner.DisplayName;

    public Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken) =>
        limiter.RunAsync(userId, () => inner.CompleteAsync(request, cancellationToken), cancellationToken);
}
