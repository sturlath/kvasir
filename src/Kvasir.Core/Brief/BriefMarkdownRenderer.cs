using System.Globalization;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;

namespace Kvasir.Core.Brief;

/// <summary>
/// Renders <c>brief.md</c> in the <c>templates/brief.md</c> shape from a <see cref="ConfirmedBrief"/>,
/// so only confirmed lines appear (technical notes: everything the requester didn't remove). With
/// source tags on, it is the working brief; with them off, it is what the fresh readers read.
/// </summary>
public static class BriefMarkdownRenderer
{
    public const string FileName = "brief.md";

    public static string Render(FeatureSession session, bool withSourceTags = true) =>
        Render(ConfirmedBrief.From(session), withSourceTags);

    public static string Render(ConfirmedBrief brief, bool withSourceTags = true) => Build(brief, withSourceTags).ToMarkdown();

    /// <summary>
    /// The brief as the fresh readers and the critics get it: the lines, without source tags and
    /// without drawings. A drawing says nothing the lines don't, and a reader is to judge the words.
    /// </summary>
    public static string RenderForReaders(ConfirmedBrief brief) => Build(brief, withSourceTags: false, withDrawings: false).ToMarkdown();

    /// <summary>The brief as a document, for the file and for showing it on screen.</summary>
    public static MarkdownDocument Build(ConfirmedBrief brief, bool withSourceTags = true, bool withDrawings = true)
    {
        ArgumentNullException.ThrowIfNull(brief);

        var t = brief.Texts;
        var readiness = brief.Readiness;
        var document = new MarkdownDocument().Heading(1, brief.Title);

        // A detail nobody gave is left out: a row of "not given" says nothing a reader needs.
        var details = new List<IReadOnlyList<string?>>();
        if (brief.HeaderValue(HeaderField.TargetRelease) is { } release)
        {
            details.Add(Row(t["Target release"], release));
        }

        details.AddRange(
        [
            Row(t["Status"], t["Not planned"]),
            Row(t["Readiness (DOR)"], readiness.MissingForNextLevel.Count == 0
                ? readiness.DorLevel.ToString(CultureInfo.InvariantCulture)
                : t.Format("{0}, missing: {1}", readiness.DorLevel, string.Join("; ", readiness.MissingForNextLevel))),
        ]);

        if (brief.ConfirmationNote is { } confirmation)
        {
            details.Add(Row(t["Checked by"], confirmation));
        }

        // Where a copy of the brief lives is set in the Export step, so the row only exists once it is.
        if (brief.HeaderValue(HeaderField.FeatureLink) is { } featureLink)
        {
            details.Add(Row(Sections.Title(HeaderField.FeatureLink, t), featureLink));
        }

        foreach (var field in new[] { HeaderField.ProductManager, HeaderField.RequestedBy, HeaderField.Industry, HeaderField.Application, HeaderField.ExpectedDelivery })
        {
            if (brief.HeaderValue(field) is { } value)
            {
                details.Add(Row(Sections.Title(field, t), value));
            }
        }

        // Only a feature that reads or cites reference notes has a version of them to name.
        if (brief.NotesDate is { } notesDate)
        {
            details.Add(Row(t["Reference notes version"], notesDate));
        }

        document.Table(["", ""], details, boldFirstColumn: true);

        foreach (var section in Sections.BodySections)
        {
            var lines = brief.Lines(section);

            // Not every feature has figures, so an empty In numbers is left out rather than shown as missing.
            if (section == BriefSection.Figures && lines.Count == 0 && brief.DrawingsOf(section).Count == 0)
            {
                continue;
            }

            document.Heading(2, Sections.Title(section, t));

            if (section == BriefSection.OpenQuestions)
            {
                document.Table(
                    [t["Question"], t["Who might know"], t["Answer"], t["Date answered"]],
                    lines.Select(line => (IReadOnlyList<string?>)[Line(line, withSourceTags), line.WhoMightKnow ?? "", null, null]));
            }
            else if (lines.Count == 0)
            {
                document.Paragraph(t["Not yet discussed."], italic: true);
            }
            else
            {
                document.Bullets(lines.Select(line => line.KeptTesterNote is { } note
                    ? t.Format("{0} (Tester note: {1})", Line(line, withSourceTags), note)
                    : Line(line, withSourceTags)));
            }

            if (withDrawings)
            {
                document.Drawings(brief.DrawingsOf(section));
            }
        }

        // An empty log or an empty set of notes is left out: an empty table reads as something missing.
        if (brief.ChallengeLog.Count > 0)
        {
            document.Heading(2, t["Challenge Log"]);
            document.Table(
                [t["Critic"], t["Asked about"], t["Answer"], t["Outcome"]],
                brief.ChallengeLog.Select(row => (IReadOnlyList<string?>)[row.Critic, row.Question, row.Answer, t[Critics.OutcomeName(row.Outcome)]]));
        }

        if (brief.TechnicalNotes.Count > 0)
        {
            document.Heading(2, Sections.Title(BriefSection.TechnicalNotes, t));
            document.Quote(
                t["Written by Kvasir from the reference notes, not confirmed by the requester or the team."],
                t["The developers check these before relying on them."]);
            document.Bullets(brief.TechnicalNotes.Select(note => Line(note, withSourceTags)));
        }

        return document;
    }

    /// <summary>
    /// A line with the tags of what it rests on that a reader of the file can look up: a reference
    /// note, an attachment, a material. An answer's id (<c>A3</c>) is left out: the answers are kept with
    /// the feature, not in any file beside the brief, so the tag would point nowhere.
    /// </summary>
    private static string Line(ConfirmedLine line, bool withSourceTags)
    {
        var tags = withSourceTags ? line.SourceIds.Where(id => !IsAnswerId(id)).ToList() : [];
        return tags.Count > 0 ? $"{line.Text} [{string.Join(", ", tags)}]" : line.Text;
    }

    private static bool IsAnswerId(string id) =>
        id.Length > 1 && id[0] == 'A' && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;

    private static IReadOnlyList<string?> Row(string name, string value) => [name, value];
}
