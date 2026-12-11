using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Kvasir.Core.Publish;

/// <summary>
/// Markdown someone else wrote, such as a design document, as XHTML a page can show. It knows the
/// common blocks (headings, paragraphs, lists, quotes, tables, code, rules) and, inside a line,
/// <c>`code`</c> and <c>**bold**</c>. Every other character is text: a tag, an entity or a link in
/// the Markdown is shown as written and never becomes markup or a link. The result is built from
/// XML nodes, so it is always well formed.
/// </summary>
public static partial class MarkdownXhtml
{
    /// <summary>The nodes for the text, in order.</summary>
    public static IReadOnlyList<XNode> ToNodes(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var lines = Clean(markdown).Split('\n');
        var nodes = new List<XNode>();
        var i = 0;
        while (i < lines.Length)
        {
            var line = lines[i];
            if (line.Trim().Length == 0)
            {
                i++;
            }
            else if (Fence().Match(line) is { Success: true } fence)
            {
                // Everything up to the closing fence is code, shown as it is.
                var code = new List<string>();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith(fence.Groups[1].Value, StringComparison.Ordinal))
                {
                    code.Add(lines[i]);
                    i++;
                }

                i++;
                nodes.Add(new XElement("pre", string.Join("\n", code)));
            }
            else if (Heading().Match(line) is { Success: true } heading)
            {
                nodes.Add(new XElement($"h{Math.Min(heading.Groups[1].Length, 6)}", Inline(heading.Groups[2].Value.TrimEnd('#', ' '))));
                i++;
            }
            else if (Rule().IsMatch(line))
            {
                nodes.Add(new XElement("hr"));
                i++;
            }
            else if (line.TrimStart().StartsWith('|'))
            {
                var rows = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('|'))
                {
                    rows.Add(lines[i]);
                    i++;
                }

                nodes.Add(Table(rows));
            }
            else if (line.TrimStart().StartsWith('>'))
            {
                var quoted = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('>'))
                {
                    quoted.Add(lines[i].TrimStart()[1..].TrimStart());
                    i++;
                }

                nodes.Add(new XElement("blockquote", new XElement("p", Inline(string.Join(" ", quoted)))));
            }
            else if (Bullet().IsMatch(line) || Numbered().IsMatch(line))
            {
                var ordered = Numbered().IsMatch(line);
                var items = new List<XElement>();
                while (i < lines.Length && (ordered ? Numbered() : Bullet()).Match(lines[i]) is { Success: true } item)
                {
                    var text = item.Groups[1].Value;
                    i++;
                    // A line indented under an item goes on with it.
                    while (i < lines.Length && lines[i].StartsWith("  ", StringComparison.Ordinal) && lines[i].Trim().Length > 0
                           && !Bullet().IsMatch(lines[i].TrimStart()) && !Numbered().IsMatch(lines[i].TrimStart()))
                    {
                        text += " " + lines[i].Trim();
                        i++;
                    }

                    items.Add(new XElement("li", Inline(text)));
                }

                nodes.Add(new XElement(ordered ? "ol" : "ul", items));
            }
            else
            {
                var paragraph = new List<string>();
                while (i < lines.Length && lines[i].Trim().Length > 0 && !StartsBlock(lines[i]))
                {
                    paragraph.Add(lines[i].Trim());
                    i++;
                }

                if (paragraph.Count == 0)
                {
                    // A line that looks like a block but wasn't taken as one is text.
                    paragraph.Add(lines[i].Trim());
                    i++;
                }

                nodes.Add(new XElement("p", Inline(string.Join(" ", paragraph))));
            }
        }

        return nodes;
    }

    /// <summary>The nodes written out, without line breaks between them.</summary>
    public static string ToXhtml(string markdown) =>
        string.Concat(ToNodes(markdown).Select(n => n.ToString(SaveOptions.DisableFormatting)));

    private static bool StartsBlock(string line) =>
        Fence().IsMatch(line) || Heading().IsMatch(line) || Rule().IsMatch(line) || Bullet().IsMatch(line) || Numbered().IsMatch(line)
        || line.TrimStart().StartsWith('|') || line.TrimStart().StartsWith('>');

    private static XElement Table(List<string> rows)
    {
        static List<string> Cells(string row)
        {
            var trimmed = row.Trim();
            if (trimmed.StartsWith('|'))
            {
                trimmed = trimmed[1..];
            }

            if (trimmed.EndsWith('|') && !trimmed.EndsWith("\\|", StringComparison.Ordinal))
            {
                trimmed = trimmed[..^1];
            }

            return [.. Regex.Split(trimmed, @"(?<!\\)\|").Select(c => c.Replace("\\|", "|", StringComparison.Ordinal).Trim())];
        }

        var body = new XElement("tbody");
        var headed = rows.Count > 1 && Separator().IsMatch(rows[1]);
        for (var r = 0; r < rows.Count; r++)
        {
            if (headed && r == 1)
            {
                continue;
            }

            var tag = headed && r == 0 ? "th" : "td";
            body.Add(new XElement("tr", Cells(rows[r]).Select(c => new XElement(tag, Inline(c)))));
        }

        return new XElement("table", body);
    }

    /// <summary>A line's text with <c>`code`</c> and <c>**bold**</c>; everything else as written.</summary>
    private static List<object> Inline(string text)
    {
        var parts = new List<object>();
        var at = 0;
        foreach (Match match in InlineMark().Matches(text))
        {
            if (match.Index > at)
            {
                parts.Add(new XText(text[at..match.Index]));
            }

            parts.Add(match.Groups["code"].Success
                ? new XElement("code", match.Groups["code"].Value)
                : new XElement("strong", match.Groups["bold"].Value));
            at = match.Index + match.Length;
        }

        if (at < text.Length)
        {
            parts.Add(new XText(text[at..]));
        }

        return parts;
    }

    /// <summary>One kind of line break, and no character XML can't hold.</summary>
    private static string Clean(string text)
    {
        var lines = text.ReplaceLineEndings("\n");
        var clean = new System.Text.StringBuilder(lines.Length);
        for (var k = 0; k < lines.Length; k++)
        {
            var c = lines[k];
            if (char.IsHighSurrogate(c) && k + 1 < lines.Length && char.IsLowSurrogate(lines[k + 1]))
            {
                clean.Append(c).Append(lines[k + 1]);
                k++;
            }
            else if (System.Xml.XmlConvert.IsXmlChar(c))
            {
                clean.Append(c);
            }
        }

        return clean.ToString();
    }

    [GeneratedRegex(@"^\s{0,3}(```+|~~~+)", RegexOptions.CultureInvariant)]
    private static partial Regex Fence();

    [GeneratedRegex(@"^\s{0,3}(#{1,6})\s+(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s{0,3}([-*_])(\s*\1){2,}\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Rule();

    [GeneratedRegex(@"^\s{0,3}[-*+]\s+(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Bullet();

    [GeneratedRegex(@"^\s{0,3}\d{1,9}[.)]\s+(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Numbered();

    [GeneratedRegex(@"^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Separator();

    [GeneratedRegex(@"`(?<code>[^`]+)`|\*\*(?<bold>[^*]+)\*\*", RegexOptions.CultureInvariant)]
    private static partial Regex InlineMark();
}
