using System.Globalization;
using System.Net;
using System.Text;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Publish;

/// <summary>One Aha requirement: a short name and the acceptance criterion it checks.</summary>
public sealed record AhaRequirementText(string Name, string Description);

/// <summary>
/// The texts to paste into an Aha feature, one per field. The description comes as plain text and
/// as HTML (for Aha's rich text box).
/// </summary>
public sealed record AhaCopy(
    string Name,
    string DescriptionText,
    string DescriptionHtml,
    string Hypothesis,
    IReadOnlyList<AhaRequirementText> Requirements);

/// <summary>
/// Builds the Aha copy blocks in the shape of <c>templates/aha.md</c> from confirmed content only.
/// Every value is HTML-encoded in the HTML form; nothing the requester or a document wrote is
/// treated as markup.
/// </summary>
public static class AhaTextRenderer
{
    private const int MaxRequirementName = 70;

    /// <summary>The file a user who pastes into Aha by hand can keep with the feature.</summary>
    public const string FileName = "aha-feature.md";

    public static AhaCopy Render(ConfirmedBrief brief, string? publishedUrl = null)
    {
        ArgumentNullException.ThrowIfNull(brief);

        var blocks = DescriptionBlocks(brief);
        var readiness = Readiness(brief);
        var link = SafeLinks.HttpsOrNull(publishedUrl);

        var text = new StringBuilder();
        var html = new StringBuilder();
        foreach (var (heading, lines, asList) in blocks)
        {
            if (lines.Count == 0)
            {
                continue;
            }

            text.AppendLine(heading);
            html.Append("<h3>").Append(WebUtility.HtmlEncode(heading)).Append("</h3>");
            if (asList)
            {
                html.Append("<ul>");
                foreach (var line in lines)
                {
                    text.Append("- ").AppendLine(line);
                    html.Append("<li>").Append(WebUtility.HtmlEncode(line)).Append("</li>");
                }

                html.Append("</ul>");
            }
            else
            {
                foreach (var line in lines)
                {
                    text.AppendLine(line);
                    html.Append("<p>").Append(WebUtility.HtmlEncode(line)).Append("</p>");
                }
            }

            text.AppendLine();
        }

        text.Append(readiness);
        html.Append("<p>").Append(WebUtility.HtmlEncode(readiness));
        if (link is not null)
        {
            text.Append(" Full brief: ").Append(link);
            html.Append(" Full brief: <a href=\"").Append(WebUtility.HtmlEncode(link)).Append("\">").Append(WebUtility.HtmlEncode(link)).Append("</a>");
        }

        html.Append("</p>");

        return new AhaCopy(
            brief.Title,
            text.ToString().TrimEnd(),
            html.ToString(),
            string.Join("\n", Texts(brief, BriefSection.Hypothesis)),
            Requirements(brief));
    }

    /// <summary>
    /// The same fields as <see cref="Render"/>, as a Markdown document: for <c>aha-feature.md</c> and
    /// for showing it on screen.
    /// </summary>
    public static MarkdownDocument BuildDocument(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var document = new MarkdownDocument()
            .Heading(1, brief.Title)
            .Paragraph("The fields of an Aha feature, filled from the confirmed brief. Copy each part into the matching field.", italic: true)
            .Heading(2, "Description");

        foreach (var (heading, lines, asList) in DescriptionBlocks(brief).Where(b => b.Lines.Count > 0))
        {
            document.Heading(3, heading);
            if (asList)
            {
                document.Bullets(lines);
            }
            else
            {
                foreach (var line in lines)
                {
                    document.Paragraph(line);
                }
            }
        }

        document.Paragraph(Readiness(brief));

        document.Heading(2, "Hypothesis / benefit");
        var hypothesis = Texts(brief, BriefSection.Hypothesis);
        if (hypothesis.Count == 0)
        {
            document.Paragraph("No hypothesis is confirmed yet.", italic: true);
        }

        foreach (var line in hypothesis)
        {
            document.Paragraph(line);
        }

        document.Heading(2, "Requirements");
        var requirements = Requirements(brief);
        if (requirements.Count == 0)
        {
            document.Paragraph("No acceptance criteria are confirmed yet.", italic: true);
        }

        foreach (var requirement in requirements)
        {
            document.Heading(3, requirement.Name).Paragraph(requirement.Description);
        }

        return document;
    }

    private static List<(string Heading, IReadOnlyList<string> Lines, bool AsList)> DescriptionBlocks(ConfirmedBrief brief) =>
    [
        ("Summary", Texts(brief, BriefSection.Summary), false),
        ("Problem", Texts(brief, BriefSection.ProblemAndContext), false),
        ("In numbers", Texts(brief, BriefSection.Figures), true),
        ("Goals", Texts(brief, BriefSection.Goals), true),
        ("Not in scope", Texts(brief, BriefSection.NonGoals), true),
        ("Solution direction", Texts(brief, BriefSection.SolutionDirection), false),
        ("Alternatives considered", Texts(brief, BriefSection.Alternatives), true),
        ("Risks and unknowns", Texts(brief, BriefSection.RisksAndUnknowns), true),
        ("Open questions", Texts(brief, BriefSection.OpenQuestions), true),
    ];

    private static string Readiness(ConfirmedBrief brief)
    {
        var readiness = brief.Readiness.MissingForNextLevel.Count == 0
            ? $"Readiness: DOR {brief.Readiness.DorLevel.ToString(CultureInfo.InvariantCulture)}."
            : $"Readiness: DOR {brief.Readiness.DorLevel.ToString(CultureInfo.InvariantCulture)}. Still missing: {string.Join("; ", brief.Readiness.MissingForNextLevel)}.";
        return brief.ConfirmationNote is { } confirmation ? $"{readiness} {confirmation}" : readiness;
    }

    private static List<AhaRequirementText> Requirements(ConfirmedBrief brief) =>
    [
        .. brief.Lines(BriefSection.AcceptanceCriteria)
            .Select(c => new AhaRequirementText(ShortName(c.Text), c.KeptTesterNote is null ? c.Text : $"{c.Text} (Tester note: {c.KeptTesterNote})")),
    ];

    private static List<string> Texts(ConfirmedBrief brief, BriefSection section) => [.. brief.Lines(section).Select(l => l.Text)];

    /// <summary>A requirement name from the criterion's own words: its start, cut at a word.</summary>
    internal static string ShortName(string criterion)
    {
        var text = criterion.Trim();
        foreach (var lead in new[] { "It is done when ", "Done when " })
        {
            if (text.StartsWith(lead, StringComparison.OrdinalIgnoreCase))
            {
                text = text[lead.Length..];
                break;
            }
        }

        text = text.TrimEnd('.', ' ');
        if (text.Length > 0)
        {
            text = char.ToUpperInvariant(text[0]) + text[1..];
        }

        if (text.Length <= MaxRequirementName)
        {
            return text;
        }

        var cut = text.LastIndexOf(' ', MaxRequirementName);
        return (cut > 20 ? text[..cut] : text[..MaxRequirementName]).TrimEnd(',', ';', ':', ' ') + "…";
    }
}

/// <summary>The fields of an Aha feature, and which part of the brief fills each, as <see cref="AhaTextRenderer"/> fills them.</summary>
public static class AhaExportNeeds
{
    public static IReadOnlyList<ExportNeed> For(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return
        [
            ExportNeeds.Body(brief, "Description (summary)", BriefSection.Summary),
            ExportNeeds.Body(brief, "Description (problem)", BriefSection.ProblemAndContext),
            ExportNeeds.Body(brief, "Hypothesis / benefit", BriefSection.Hypothesis),
            ExportNeeds.Body(brief, "Requirements", BriefSection.AcceptanceCriteria),
        ];
    }
}
