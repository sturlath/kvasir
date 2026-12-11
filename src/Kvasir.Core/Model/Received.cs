namespace Kvasir.Core.Model;

/// <summary>How the person who opened a Kvasir file took the brief in it.</summary>
public enum ReceivedMode
{
    /// <summary>Taken as it is. The received lines stay confirmed and cannot be changed.</summary>
    Accepted,

    /// <summary>Gone through again. Every received line is a suggestion the receiver accepts or not.</summary>
    Reviewed,
}

/// <summary>
/// One time a brief went from one person to the next as a Kvasir file. The name is what the sender
/// typed: it is not proven.
/// </summary>
/// <param name="From">The name the sender gave.</param>
/// <param name="SentAt">When the file was made.</param>
/// <param name="Accepted">True when the receiver took the brief as it was, false when they went through it again.</param>
/// <param name="At">When the receiver made that choice.</param>
public sealed record Hop(string From, DateTimeOffset SentAt, bool Accepted, DateTimeOffset At);

/// <summary>A critic question the sender answered and filed, as it came in the file.</summary>
public sealed record ReceivedAnswer(string Critic, string Question, string Answer, ChallengeOutcome Outcome);

/// <summary>
/// A technical note the sender's Kvasir wrote from the sender's reference notes. The note ids name
/// notes this Kvasir has not read, so nothing here can cite them.
/// </summary>
public sealed record ReceivedNote(string Text, IReadOnlyList<string> NoteIds);

/// <summary>
/// What a feature keeps about the Kvasir file it was started from. Only a feature that was opened
/// from such a file has one.
/// </summary>
public sealed class Received
{
    /// <summary>The name the sender typed. Not proven.</summary>
    public required string Sender { get; init; }

    public DateTimeOffset SentAt { get; init; }

    /// <summary>The feature the file was made from, in the sender's Kvasir.</summary>
    public string? OriginFeatureId { get; init; }

    public long OriginRevision { get; init; }

    /// <summary>The checksum of the data in the file. It shows damage; it does not show who sent it.</summary>
    public required string Checksum { get; init; }

    public ReceivedMode Mode { get; set; }

    /// <summary>When the receiver chose how to take it; set again when they change that choice.</summary>
    public DateTimeOffset OpenedAt { get; set; }

    /// <summary>The sender's lines were confirmed by a reviewer of an existing feature, not by the person who asked for it.</summary>
    public bool CheckedByReviewer { get; init; }

    /// <summary>The version of the sender's reference notes, when the brief named one.</summary>
    public string? NotesDate { get; init; }

    /// <summary>The times the brief went from person to person before this one, oldest first.</summary>
    public List<Hop>? EarlierHops { get; init; }

    /// <summary>The sender's Challenge Log. Part of the outputs only while the brief is accepted as it is.</summary>
    public List<ReceivedAnswer>? ChallengeLog { get; init; }

    /// <summary>The sender's technical notes. Part of the outputs only while the brief is accepted as it is.</summary>
    public List<ReceivedNote>? TechnicalNotes { get; init; }
}
