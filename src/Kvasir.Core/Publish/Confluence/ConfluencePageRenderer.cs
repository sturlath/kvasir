using System.Text;
using System.Xml;
using System.Xml.Linq;
using Kvasir.Core.Brief;
using Kvasir.Core.Sharing;
using Kvasir.Core.Model;
using Kvasir.Core.Publish.Drawings;

namespace Kvasir.Core.Publish;

/// <summary>
/// Builds the Confluence page, the <see cref="PlanningPage"/> in Confluence storage format, from
/// confirmed content only. The page is built from XML nodes, so
/// every value is escaped; nothing from the brief can become markup, a macro or a script, and a
/// link is only written as a link when it is a plain https address.
/// </summary>
public static class ConfluencePageRenderer
{
    public const string Intro =
        "This page was generated with Kvasir from an interview with the requester. Developers: please ask " +
        "follow-up questions by @-mentioning the requester on this page.";

    /// <summary>The marker that identifies the page of one publish attempt: one word, so a search finds it exactly.</summary>
    public static string Marker(string attemptId) => $"kvasirref{attemptId}";

    /// <summary>What the folded part that holds Kvasir's data is called on the page.</summary>
    public const string DataTitle = "Kvasir data. Kvasir needs this to pick the page up again. Please don't edit or remove it.";

    /// <summary>
    /// The folded part at the end of a page that holds the brief as data (<c>KvasirFile.TryWriteBlock</c>),
    /// as plain text the page does not format. The block is marks and Base64 only; anything else is
    /// refused, so nothing in it can end the text part or become markup.
    /// </summary>
    public static string DataPart(string block, Text.Texts? texts = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(block);
        var t = texts ?? English;
        if (block.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '=' or '-' or ' ' or '\n')))
        {
            throw new ArgumentException("A block of Kvasir data holds only its marks and Base64 text.", nameof(block));
        }

        return "<ac:structured-macro ac:name=\"expand\"><ac:parameter ac:name=\"title\">"
            + new XText(t[DataTitle]).ToString(SaveOptions.DisableFormatting)
            + "</ac:parameter><ac:rich-text-body><ac:structured-macro ac:name=\"code\"><ac:plain-text-body><![CDATA["
            + block
            + "]]></ac:plain-text-body></ac:structured-macro></ac:rich-text-body></ac:structured-macro>";
    }

    /// <summary>The heading of the page's history.</summary>
    public const string UpdatesHeading = "Updates";

    /// <summary>What opens the changes of one update.</summary>
    public const string ShowChanges = "Show the changes";

    /// <summary>
    /// The whole page: the brief, then the history of its updates, then Kvasir's data. The history
    /// and the data come last, so the page reads as the brief first.
    /// </summary>
    public static string Render(ConfirmedBrief brief, string markerId, IReadOnlyList<SentUpdate> updates, string block) =>
        Render(brief, markerId) + UpdatesPart(updates, brief?.Texts) + DataPart(block, brief?.Texts);

    /// <summary>The id in the marker a page carries, or null when it has none. It stays the same through every update.</summary>
    public static string? MarkerId(string? storageBody)
    {
        var match = System.Text.RegularExpressions.Regex.Match(storageBody ?? "", "kvasirref([0-9a-f]{32})(?![0-9a-f])", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>
    /// The page's text above its history, or null when the history's heading can't be found. What
    /// is under that heading is Kvasir's own (the updates and the data) and is never read as text.
    /// </summary>
    public static string? AboveUpdates(string? storageBody)
    {
        var matches = System.Text.RegularExpressions.Regex.Matches(
            storageBody ?? "", "<h2(\\s[^>]*)?>\\s*" + InAnyLanguage(UpdatesHeading) + "\\s*</h2>", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return matches.Count == 0 ? null : storageBody![..matches[^1].Index];
    }

    /// <summary>
    /// The text of a page Kvasir wrote that is the brief: what is above the developer's part and
    /// above the page's history. Null for a page that does not carry Kvasir's marker: such a page is
    /// someone's own, and all of it is its text.
    /// </summary>
    public static string? BriefPart(string? storageBody)
    {
        if (MarkerId(storageBody) is null)
        {
            return null;
        }

        var body = AboveUpdates(storageBody) ?? storageBody!;
        var plan = System.Text.RegularExpressions.Regex.Match(
            body, "<h2(\\s[^>]*)?>\\s*" + InAnyLanguage(DeveloperPlan.Heading) + "\\s*</h2>",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return plan.Success ? body[..plan.Index] : body;
    }

    /// <summary>The history of the page: one row an update, newest first, with what changed folded under it.</summary>
    /// <summary>
    /// A heading as it stands on a page, whatever language the page was written in: a pattern
    /// that finds it in each. A page is read by the Kvasir of whoever picks it up, in any language.
    /// </summary>
    private static string InAnyLanguage(string heading) =>
        "(?:" + string.Join("|", Enum.GetValues<Text.Language>()
            .Select(language => new XText(Text.Texts.For(language)[heading]).ToString(SaveOptions.DisableFormatting))
            .Distinct(StringComparer.Ordinal)
            .Select(System.Text.RegularExpressions.Regex.Escape)) + ")";

    private static Text.Texts English => Text.Texts.For(Text.Language.English);

    public static string UpdatesPart(IReadOnlyList<SentUpdate> updates, Text.Texts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(updates);
        var t = texts ?? English;
        var sb = new StringBuilder();
        sb.Append("<h2>").Append(Escaped(t[UpdatesHeading])).Append("</h2><table><tbody><tr><th>").Append(Escaped(t["When"])).Append("</th><th>").Append(Escaped(t["By"]))
            .Append("</th><th>").Append(Escaped(t["Readiness"])).Append("</th><th>").Append(Escaped(t["What changed"])).Append("</th></tr>");
        foreach (var update in updates)
        {
            sb.Append("<tr><td>").Append(Escaped(update.At.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC"))
                .Append("</td><td>").Append(Escaped(update.By))
                .Append("</td><td>").Append(Escaped(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DOR {update.DorLevel}")))
                .Append("</td><td><p>").Append(Escaped(Counts(update, t))).Append("</p>");
            if (update.Changes is { Count: > 0 } changes)
            {
                sb.Append("<ac:structured-macro ac:name=\"expand\"><ac:parameter ac:name=\"title\">").Append(Escaped(t[ShowChanges]))
                    .Append("</ac:parameter><ac:rich-text-body><ul>");
                foreach (var change in changes)
                {
                    sb.Append("<li>").Append(Escaped(ChangeText(change, t))).Append("</li>");
                }

                sb.Append("</ul></ac:rich-text-body></ac:structured-macro>");
            }

            sb.Append("</td></tr>");
        }

        return sb.Append("</tbody></table>").ToString();
    }

    /// <summary>One update in a sentence: how many lines were added, changed and removed.</summary>
    public static string Counts(SentUpdate update, Text.Texts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(update);
        var t = texts ?? English;
        if (update.First)
        {
            return t["First version."];
        }

        var parts = new List<string>();
        if (update.Added > 0)
        {
            parts.Add(t.Format("{0} added", update.Added));
        }

        if (update.Changed > 0)
        {
            parts.Add(t.Format("{0} changed", update.Changed));
        }

        if (update.Removed > 0)
        {
            parts.Add(t.Format("{0} removed", update.Removed));
        }

        var joined = string.Join(", ", parts);
        var counts = parts.Count > 0 ? char.ToUpperInvariant(joined[0]) + joined[1..] + "."
            : update.Replaced ? t["No line of the brief changed."]
            : t["Small changes, such as the order of the lines."];
        return update.Replaced ? counts + " " + t["This update replaced a page that had changed since its writer last read it."] : counts;
    }

    /// <summary>One change as a line of text: what happened, where, and the words.</summary>
    public static string ChangeText(SentChange change, Text.Texts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        var t = texts ?? English;
        var part = BriefChanges.PartTitle(change.Part, t);
        return change.Kind switch
        {
            BriefChangeKind.Added => t.Format("Added under “{0}”: {1}", part, change.Text),
            BriefChangeKind.Removed => t.Format("Removed from “{0}”: {1}", part, change.Text),
            _ when change.Before is { } before => t.Format("Changed under “{0}”: {1} (it was: {2})", part, change.Text, before),
            _ when change.Part == BriefChanges.DrawingsPart => t.Format("Changed under “{0}”: {1}", part, change.Text),
            _ => t.Format("Changed under “{0}”, in what goes with the line: {1}", part, change.Text),
        };
    }

    private static string Escaped(string text) => new XText(Clean(text)).ToString(SaveOptions.DisableFormatting);

    /// <summary>True for a file name Kvasir gives a picture it attaches: letters, digits, dot, hyphen and underscore.</summary>
    public static bool IsAttachmentName(string? name) =>
        name is { Length: > 0 and <= 100 }
        && char.IsAsciiLetterOrDigit(name[0])
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    /// <summary>A picture that is attached to the page, shown where this is put.</summary>
    public static string AttachedImage(string fileName) =>
        IsAttachmentName(fileName)
            ? $"<ac:image><ri:attachment ri:filename=\"{fileName}\" /></ac:image>"
            : throw new ArgumentException("That is not a name Kvasir gives a file it attaches.", nameof(fileName));

    public static string Title(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var title = Clean(brief.Title).ReplaceLineEndings(" ").Trim();
        if (title.Length <= 200)
        {
            return title;
        }

        // Never cut between the two halves of an emoji or other character outside the basic plane.
        return char.IsHighSurrogate(title[199]) ? title[..199] : title[..200];
    }

    public static string Render(ConfirmedBrief brief, string attemptId)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentException.ThrowIfNullOrWhiteSpace(attemptId);

        // An element, or text that is already written in the page's own format (a picture).
        var t = brief.Texts;
        // The same order as planning-page.md: the summary, the details, then only the parts that hold something.
        var nodes = new List<object> { new XElement("p", Clean(t[Intro]), " ", new XElement("sub", Marker(attemptId))) };
        var sections = PlanningPage.FilledSections(brief).ToList();
        if (sections.Find(s => s.Of == BriefSection.Summary) is { } summary)
        {
            sections.Remove(summary);
            AddSection(nodes, summary, t);
        }

        nodes.Add(new XElement("table", new XElement("tbody", PlanningPage.Details(brief).Select(d => HeaderRow(d.Name, d.Value, d.IsLink)))));
        foreach (var section in sections)
        {
            AddSection(nodes, section, t);
        }

        var rows = PlanningPage.ChallengeRows(brief);
        if (rows.Count > 0)
        {
            nodes.Add(new XElement("h2", t[PlanningPage.ChallengeLogHeading]));
            nodes.Add(Table(PlanningPage.Headers(PlanningPage.ChallengeHeaders, t), rows));
        }

        var questions = PlanningPage.OpenQuestions(brief);
        if (questions.Count > 0)
        {
            nodes.Add(new XElement("h2", t[PlanningPage.OpenQuestionsHeading]));
            nodes.Add(Table(PlanningPage.Headers(PlanningPage.QuestionHeaders, t), questions.Select(q => new[] { q.Question, q.WhoMightKnow, "", "" })));
        }

        var notes = PlanningPage.TechnicalNotes(brief);
        if (notes.Count > 0)
        {
            nodes.Add(new XElement("h2", t[PlanningPage.TechnicalNotesHeading]));
            nodes.Add(new XElement("blockquote", new XElement("p", t[PlanningPage.TechnicalNotesWarning])));
            nodes.Add(new XElement("ul", notes.Select(n => new XElement("li", Clean(n)))));
        }

        if (PlanningPage.NotCovered(brief) is { } notCovered)
        {
            nodes.Add(new XElement("p", new XElement("em", Clean(notCovered))));
        }

        if (brief.HasPlan)
        {
            // The developer's part comes last, under its own heading, and says whose it is.
            nodes.Add(new XElement("h2", t[DeveloperPlan.Heading]));
            nodes.Add(new XElement("blockquote", new XElement("p", t[DeveloperPlan.Note])));
            foreach (var section in DeveloperPlan.Sections(brief))
            {
                nodes.Add(new XElement("h3", section.Heading));
                nodes.Add(section.Texts.Count == 0
                    ? new XElement("p", new XElement("em", t[DeveloperPlan.NothingYet]))
                    : new XElement("ul", section.Texts.Select(line => new XElement("li", Clean(line)))));
                AddDrawings(nodes, section, t);
            }
        }

        var sb = new StringBuilder();
        foreach (var node in nodes)
        {
            sb.Append(node is XElement element ? element.ToString(SaveOptions.DisableFormatting) : (string)node);
        }

        return sb.ToString();
    }

    /// <summary>The pictures a page of this brief shows, each by the name of the file that has to be attached to the page.</summary>
    public static IReadOnlyList<(string FileName, Drawing Drawing)> Pictures(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return [.. brief.Drawings.Select(d => (SvgDrawing.AttachmentName(d.Drawing), d.Drawing))];
    }

    private static void AddSection(List<object> nodes, PlanningPage.Section section, Text.Texts t)
    {
        nodes.Add(new XElement("h2", section.Heading));
        if (section.Texts.Count == 0)
        {
            nodes.Add(new XElement("p", new XElement("em", t[PlanningPage.NotYetDiscussed])));
        }
        else if (section.AsList)
        {
            nodes.Add(new XElement("ul", section.Texts.Select(line => new XElement("li", Clean(line)))));
        }
        else
        {
            nodes.AddRange(section.Texts.Select(line => new XElement("p", Clean(line))));
        }

        AddDrawings(nodes, section, t);
    }

    /// <summary>
    /// A drawing on the page: the attached picture, what it was drawn from, and the same content
    /// as a list, so the page reads when the picture is not there yet.
    /// </summary>
    private static void AddDrawings(List<object> nodes, PlanningPage.Section section, Text.Texts t)
    {
        foreach (var drawing in section.Drawings ?? [])
        {
            nodes.Add(new XElement("p", new XElement("strong", Clean(drawing.Drawing.Title))));
            nodes.Add("<p>" + AttachedImage(SvgDrawing.AttachmentName(drawing.Drawing)) + "</p>");
            nodes.Add(new XElement("p", new XElement("em", Clean(drawing.Caption))));
            nodes.Add(new XElement("ul", SvgDrawing.AsText(drawing.Drawing, t).Select(line => new XElement("li", Clean(line)))));
        }
    }

    private static XElement HeaderRow(string name, string? value, bool asLink = false)
    {
        object content = Clean(value ?? "");
        if (asLink && SafeLinks.HttpsOrNull(value) is { } link)
        {
            content = new XElement("a", new XAttribute("href", link), link);
        }

        return new XElement("tr", new XElement("th", name), new XElement("td", content));
    }

    private static XElement Table(IReadOnlyList<string> headers, IEnumerable<string[]> rows) =>
        new("table", new XElement("tbody",
            new XElement("tr", headers.Select(h => new XElement("th", h))),
            rows.Select(r => new XElement("tr", r.Select(cell => new XElement("td", Clean(cell)))))));

    /// <summary>Drops characters XML can't carry (control characters), which would otherwise make the page unsendable.</summary>
    internal static string Clean(string value)
    {
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (XmlConvert.IsXmlChar(ch))
            {
                sb.Append(ch);
            }
            else if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], ch))
            {
                // An emoji or other character outside the basic plane: keep both halves.
                sb.Append(ch).Append(value[++i]);
            }
        }

        return sb.ToString();
    }
}

/// <summary>The details and sections of the Confluence page, as <see cref="ConfluencePageRenderer"/> fills them.</summary>
public static class ConfluenceExportNeeds
{
    public static IReadOnlyList<ExportNeed> For(ConfirmedBrief brief) => ExportNeeds.WholeBrief(brief);
}
