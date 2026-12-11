namespace Kvasir.Core.Model;

/// <summary>
/// The brief was handed on to the people who take it from here, as a file the requester copied or
/// downloaded. Kept so the Export step can say so, and say when the brief changed since.
/// </summary>
public sealed class Handover
{
    /// <summary>The id of the module that offered the handover. It never changes.</summary>
    public required string Id { get; init; }

    public DateTimeOffset At { get; init; }

    /// <summary>The SHA-256 of the file text that was handed over, in lower-case hex.</summary>
    public required string Fingerprint { get; init; }
}
