using System.Security.Cryptography;
using System.Text;
using Kvasir.Core.Brief;
using Kvasir.Core.Text;

namespace Kvasir.Core.Model;

/// <summary>
/// A design document the developers wrote from the brief and gave back, kept as it came. It is not
/// the brief, not a material a line may cite, and not checked by anyone: the requester reads it, and
/// may have the design reader ask where it and the brief disagree.
/// </summary>
public sealed class ReturnedDesign
{
    /// <summary>The most text kept. A longer design is refused, not cut, so what is shown is the whole of it.</summary>
    public const int MaxChars = 200_000;

    /// <summary>The file name it came in, or a name for pasted text. For display and for the download only.</summary>
    public required string Name { get; init; }

    public required string Text { get; init; }

    public DateTimeOffset AddedAt { get; init; }

    /// <summary>
    /// The <see cref="BriefFingerprint"/> of the brief the design reader last compared the design with;
    /// null when it never did.
    /// </summary>
    public string? CheckedBrief { get; set; }

    /// <summary>
    /// The brief as the readers get it, the confirmed lines without sources, as a SHA-256 in lower-case
    /// hex. It changes when a line the readers would see changes, and only then.
    /// </summary>
    public static string BriefFingerprint(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var brief = BriefMarkdownRenderer.RenderForReaders(ConfirmedBrief.From(session, Texts.For(Language.English)));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(brief)));
    }
}
