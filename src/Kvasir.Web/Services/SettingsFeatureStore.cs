using System.Collections.Concurrent;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;

namespace Kvasir.Web.Services;

/// <summary>
/// The feature store for the folder chosen in settings. Changing the folder in Setup takes effect
/// for listing and creating at once, but a feature that is already open keeps saving to the folder
/// it was loaded from. Each folder keeps one store, so its per-feature write locks are shared. The
/// brief files the user switched on are written next to brief.md on every save.
/// </summary>
public sealed class SettingsFeatureStore(SettingsStore settings, TimeProvider clock, IEnumerable<IBriefFile> files) : IFeatureStore, IDisposable
{
    private readonly ConcurrentDictionary<string, FolderFeatureStore> _stores = new(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyList<IBriefFile> _files = [.. files];

    private FolderFeatureStore Current => StoreFor(settings.Load().ResolveFeaturesFolder());

    public string Location => Current.Location;

    public Task<IReadOnlyList<FeatureSummary>> ListAsync(CancellationToken cancellationToken) => Current.ListAsync(cancellationToken);

    public Task<FeatureSession> CreateAsync(string title, string? notesDate, CancellationToken cancellationToken) =>
        Current.CreateAsync(title, notesDate, cancellationToken);

    public Task<FeatureSession?> LoadAsync(string slug, CancellationToken cancellationToken) => Current.LoadAsync(slug, cancellationToken);

    public Task SaveAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var store = session.StoreLocation is { } location ? StoreFor(location) : Current;
        return store.SaveAsync(session, cancellationToken);
    }

    public void Dispose()
    {
        foreach (var store in _stores.Values)
        {
            store.Dispose();
        }
    }

    private FolderFeatureStore StoreFor(string folder) =>
        _stores.GetOrAdd(Path.GetFullPath(folder), f => new FolderFeatureStore(f, clock, _files, settings.Load));
}
