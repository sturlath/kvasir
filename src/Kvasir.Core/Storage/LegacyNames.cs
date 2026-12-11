namespace Kvasir.Core.Storage;

/// <summary>
/// Names Kvasir wrote into its files before tools became modules. They are kept here, and only
/// here, so that features, settings and sources saved by an earlier version still load and are
/// written back unchanged. New code never writes a new name of this kind.
/// </summary>
public static class LegacyNames
{
    /// <summary>The stored name of <see cref="Model.HeaderField.FeatureLink"/>.</summary>
    public const string FeatureLinkField = "aha-link";

    /// <summary>The stored name of <see cref="Model.HeaderField.TargetRelease"/>.</summary>
    public const string TargetReleaseField = "target-pi";

    /// <summary>The destination of a publish attempt that was stored without one.</summary>
    public const string FirstDestination = "confluence";

    /// <summary>The material kinds in the order they first had, for a kind that was stored as a number.</summary>
    internal static readonly string[] MaterialKinds = ["aha-field", "source-document"];

    /// <summary>The source item kinds in the order they first had, for a kind that was stored as a number.</summary>
    internal static readonly string[] SourceItemKinds = ["confluence-page", "confluence-tree", "file"];
}
