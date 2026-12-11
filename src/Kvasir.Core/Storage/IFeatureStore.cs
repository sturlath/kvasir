using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Storage;

/// <summary>Where features live. M1 keeps them in folders; the cloud version will use a database.</summary>
public interface IFeatureStore
{
    /// <summary>The folder or location features are stored in, for display.</summary>
    string Location { get; }

    Task<IReadOnlyList<FeatureSummary>> ListAsync(CancellationToken cancellationToken);

    Task<FeatureSession> CreateAsync(string title, string? notesDate, CancellationToken cancellationToken);

    Task<FeatureSession?> LoadAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the session if the stored revision still equals <paramref name="session"/>'s revision,
    /// then increments it. Otherwise throws <see cref="StaleRevisionException"/>.
    /// </summary>
    Task SaveAsync(FeatureSession session, CancellationToken cancellationToken);
}

/// <summary>What the board needs to show one feature, and which context sources it reads.</summary>
public sealed record FeatureSummary(
    string Slug,
    string Title,
    Stage Stage,
    Readiness Readiness,
    DateTimeOffset UpdatedAt,
    string? TargetRelease,
    string? Application,
    bool HasConflictCopies,
    string? LoadError = null,
    string? PublishedUrl = null,
    IReadOnlyList<string>? ContextSourceIds = null);

/// <summary>Someone (another tab, or a sync tool) saved a newer revision first.</summary>
public sealed class StaleRevisionException(string slug, long expected, long actual)
    : InvalidOperationException($"Feature '{slug}' changed elsewhere (revision {actual}, you have {expected}). Reload it before saving.")
{
    public string Slug { get; } = slug;
}
