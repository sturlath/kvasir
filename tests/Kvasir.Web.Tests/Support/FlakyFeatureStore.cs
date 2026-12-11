using Kvasir.Core.Model;
using Kvasir.Core.Storage;

namespace Kvasir.Web.Tests.Support;

/// <summary>A feature store whose next matching save fails once, to stand in for a full disk or a locked file.</summary>
internal sealed class FlakyFeatureStore(IFeatureStore inner) : IFeatureStore
{
    private Func<FeatureSession, bool>? _when;
    private Exception? _error;

    public string Location => inner.Location;

    /// <summary>How many saves failed on purpose.</summary>
    public int Failures { get; private set; }

    /// <summary>The next save of a session that matches <paramref name="when"/> throws <paramref name="error"/>, once. Nothing is written.</summary>
    public void FailOnce(Func<FeatureSession, bool> when, Exception error)
    {
        _when = when;
        _error = error;
    }

    public Task<IReadOnlyList<FeatureSummary>> ListAsync(CancellationToken cancellationToken) => inner.ListAsync(cancellationToken);

    public Task<FeatureSession> CreateAsync(string title, string? notesDate, CancellationToken cancellationToken) =>
        inner.CreateAsync(title, notesDate, cancellationToken);

    public Task<FeatureSession?> LoadAsync(string slug, CancellationToken cancellationToken) => inner.LoadAsync(slug, cancellationToken);

    public Task SaveAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        if (_when is { } when && _error is { } error && when(session))
        {
            _when = null;
            _error = null;
            Failures++;
            return Task.FromException(error);
        }

        return inner.SaveAsync(session, cancellationToken);
    }
}
