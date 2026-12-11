using System.Text.Json;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;

namespace Kvasir.Web.Tests.Support;

/// <summary>One user's settings, kept in memory.</summary>
internal sealed class InMemorySettingsStore(KvasirSettings? settings = null) : IUserSettingsStore
{
    public KvasirSettings Current { get; set; } = settings ?? new KvasirSettings();

    public int Saves { get; private set; }

    /// <summary>When set, the next save throws it once and saves nothing: a full disk or a locked file.</summary>
    public Exception? FailNextSaveWith { get; set; }

    /// <summary>
    /// When true, a load hands out a copy and a save keeps a copy, as a file or a database does. A
    /// change a page made but did not save then can't pass for a saved one.
    /// </summary>
    public bool HandsOutCopies { get; set; }

    public Task<KvasirSettings> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(HandsOutCopies ? Copy(Current) : Current);

    public Task SaveAsync(KvasirSettings settings, CancellationToken cancellationToken)
    {
        if (FailNextSaveWith is { } error)
        {
            FailNextSaveWith = null;
            return Task.FromException(error);
        }

        Current = HandsOutCopies ? Copy(settings) : settings;
        Saves++;
        return Task.CompletedTask;
    }

    private static KvasirSettings Copy(KvasirSettings settings) =>
        JsonSerializer.Deserialize<KvasirSettings>(JsonSerializer.Serialize(settings, SessionJson.Options), SessionJson.Options)!;
}
