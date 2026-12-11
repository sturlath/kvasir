using Kvasir.Core.Model;

namespace Kvasir.Web.Modules;

/// <summary>
/// What a module may do with the feature that is open in this browser tab. A module never gets
/// the store or the workspace itself: everything it does to the feature goes through here, so it
/// queues behind the feature's other steps and is saved the same way.
/// </summary>
public interface IOpenFeature
{
    FeatureSession? Session { get; }

    /// <summary>A step is running on the feature.</summary>
    bool Busy { get; }

    /// <summary>
    /// Sends the brief somewhere. Only ever call this from the user's own press of a button. It
    /// runs as one step of the feature, and what it led to is kept for <see cref="LastSend"/>.
    /// </summary>
    /// <param name="destinationId">The id of the destination that sends.</param>
    /// <param name="busyWith">What Kvasir is doing meanwhile, for the screen.</param>
    /// <param name="send">Sends, and says what happened. A failure the user can act on is a result, not an exception.</param>
    Task SendAsync(string destinationId, string busyWith, Func<FeatureSession, CancellationToken, Task<PublishResult>> send);

    /// <summary>What the last send to a destination led to, while this feature stays open.</summary>
    PublishResult? LastSend(string destinationId);

    /// <summary>
    /// Records that the requester handed the brief on as a file: copied or downloaded it. It runs
    /// as one step of the feature and replaces an earlier handover with the same id.
    /// </summary>
    /// <param name="featureId">The feature the file was taken from. Nothing is marked when another feature is open by then.</param>
    /// <param name="handover">What was handed over, and when.</param>
    Task MarkHandedOverAsync(string featureId, Handover handover);

    /// <summary>
    /// Reads something for the open feature without changing it, such as where a page would go.
    /// It doesn't queue behind the feature's steps and stops when the user leaves the feature.
    /// </summary>
    /// <param name="whenGone">The result when no feature is open, or the user left meanwhile.</param>
    Task<T> ReadAsync<T>(Func<FeatureSession, CancellationToken, Task<T>> read, T whenGone);
}
