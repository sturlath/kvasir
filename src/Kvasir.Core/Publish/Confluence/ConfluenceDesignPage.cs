using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Publish;

/// <summary>
/// The page that holds the developers' design, under the feature's own page. It opens with a note
/// that says whose text it is: the developers wrote it, nobody checked it in Kvasir, and it is not
/// part of the brief. Then the design follows as it came, its Markdown shown as text and never as
/// markup. The page carries a marker of its own, so Kvasir knows it again and never reads it back
/// as a brief, as an idea or as context.
/// </summary>
public static partial class ConfluenceDesignPage
{
    /// <summary>The marker of the page of one attempt: one word, so a search finds it exactly.</summary>
    public static string Marker(string attemptId) => $"kvasirdesign{attemptId}";

    /// <summary>True for a page Kvasir wrote to hold a developers' design.</summary>
    public static bool IsDesignPage(string? storageBody) => DesignMarker().IsMatch(storageBody ?? "");

    /// <summary>True when the page carries the marker of this attempt.</summary>
    public static bool Carries(string? storageBody, string attemptId) =>
        (storageBody ?? "").Contains(Marker(attemptId), StringComparison.Ordinal);

    /// <summary>The page title: the brief's title, said to be the developers' design. At most 255 characters.</summary>
    public static string Title(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return brief.Texts.Format("{0}: the developers' design", ConfluencePageRenderer.Title(brief));
    }

    /// <summary>The SHA-256 of the design's text, in lower-case hex: what tells whether the page holds this design.</summary>
    public static string Fingerprint(ReturnedDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(design.Text)));
    }

    /// <summary>The whole page: the note, then the design. In the brief's language, as the brief's own page is.</summary>
    /// <param name="sum">A short part of the design's fingerprint, shown beside the marker, so a read tells which design a page holds.</param>
    public static string Render(ConfirmedBrief brief, ReturnedDesign design, string attemptId, string by, DateTimeOffset at, string sum)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(design);
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptId);
        ArgumentNullException.ThrowIfNull(by);
        var t = brief.Texts;
        var note = new XElement(
            "p",
            ConfluencePageRenderer.Clean(t.Format("This is the developers' design for the feature “{0}”. The developers wrote it. Nobody checked it in Kvasir, and it is not part of the brief: the brief is on the page above this one.", ConfluencePageRenderer.Title(brief))),
            " ",
            ConfluencePageRenderer.Clean(t.Format("{0} put it here from Kvasir on {1}, from the file “{2}”.", by, at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), design.Name)),
            " ",
            new XElement("sub", Marker(attemptId) + " " + ConfluencePageRenderer.Clean(sum)));
        return "<ac:structured-macro ac:name=\"info\"><ac:rich-text-body>"
            + note.ToString(SaveOptions.DisableFormatting)
            + "</ac:rich-text-body></ac:structured-macro>"
            + MarkdownXhtml.ToXhtml(design.Text);
    }

    [GeneratedRegex("kvasirdesign[0-9a-f]{32}(?![0-9a-f])", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex DesignMarker();
}
