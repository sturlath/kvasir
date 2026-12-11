using System.Text;
using Kvasir.Core.Brief;
using Kvasir.Core.Publish.Drawings;

namespace Kvasir.Core.Publish;

/// <summary>One part of a <see cref="MarkdownDocument"/>.</summary>
public abstract record MarkdownBlock;

/// <summary>A heading, level 1 to 3.</summary>
public sealed record MarkdownHeading(int Level, string Text) : MarkdownBlock;

/// <summary>A paragraph, shown in italics when <paramref name="Italic"/> is set.</summary>
public sealed record MarkdownParagraph(string Text, bool Italic = false) : MarkdownBlock;

/// <summary>A bulleted list.</summary>
public sealed record MarkdownBullets(IReadOnlyList<string> Items) : MarkdownBlock;

/// <summary>
/// A table. An empty header row (every header empty) is a table of names and values. With
/// <paramref name="BoldFirstColumn"/> set, the first cell of every row is written in bold. A null
/// cell is a blank to fill in by hand, such as the answer to an open question.
/// </summary>
public sealed record MarkdownTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string?>> Rows, bool BoldFirstColumn = false) : MarkdownBlock;

/// <summary>A quoted note, one line per item.</summary>
public sealed record MarkdownQuote(IReadOnlyList<string> Lines) : MarkdownBlock;

/// <summary>A short list of named values, written <c>- **Name:** value</c>, such as the author of a document.</summary>
public sealed record MarkdownFields(IReadOnlyList<MarkdownField> Fields) : MarkdownBlock;

/// <summary>
/// A drawing the requester accepted. In a file it is a link to the picture beside the file, what
/// it was drawn from, and the same content as a list, so the file reads without the picture.
/// </summary>
public sealed record MarkdownDrawing(ConfirmedDrawing Drawing) : MarkdownBlock
{
    /// <summary>The folder the pictures are kept in, beside the file.</summary>
    public const string Folder = "drawings";

    public string Title => Drawing.Drawing.Title;

    /// <summary>Where the picture is, from the file that shows it.</summary>
    public string File => Folder + "/" + SvgDrawing.FileName(Drawing.Drawing);

    public string Caption => Drawing.Caption;

    public IReadOnlyList<string> AsText => SvgDrawing.AsText(Drawing.Drawing, Drawing.Texts);
}

/// <summary>One named value of a <see cref="MarkdownFields"/> block.</summary>
public sealed record MarkdownField(string Name, string Value);

/// <summary>
/// A document Kvasir writes as a Markdown file and shows on screen. Both come from the same blocks,
/// so what the Export step shows is what the file holds. On screen every value is plain text: a
/// requester's words never become markup there.
/// </summary>
public sealed class MarkdownDocument
{
    private readonly List<MarkdownBlock> _blocks = [];

    public IReadOnlyList<MarkdownBlock> Blocks => _blocks;

    public MarkdownDocument Add(MarkdownBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        _blocks.Add(block);
        return this;
    }

    public MarkdownDocument Heading(int level, string text) => Add(new MarkdownHeading(Math.Clamp(level, 1, 3), text));

    public MarkdownDocument Paragraph(string text, bool italic = false) => Add(new MarkdownParagraph(text, italic));

    public MarkdownDocument Bullets(IEnumerable<string> items) => Add(new MarkdownBullets([.. items]));

    public MarkdownDocument Quote(params string[] lines) => Add(new MarkdownQuote(lines));

    public MarkdownDocument Fields(params MarkdownField[] fields) => Add(new MarkdownFields(fields));

    /// <summary>Adds each drawing as a block of its own. Nothing is added when there is none.</summary>
    public MarkdownDocument Drawings(IEnumerable<ConfirmedDrawing> drawings)
    {
        ArgumentNullException.ThrowIfNull(drawings);
        foreach (var drawing in drawings)
        {
            Add(new MarkdownDrawing(drawing));
        }

        return this;
    }

    public MarkdownDocument Table(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows, bool boldFirstColumn = false) =>
        Add(new MarkdownTable(headers, [.. rows], boldFirstColumn));

    /// <summary>The Markdown text: one blank line between blocks, the line ending of the platform.</summary>
    public string ToMarkdown()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < _blocks.Count; i++)
        {
            if (i > 0)
            {
                sb.AppendLine();
            }

            Write(sb, _blocks[i]);
        }

        return sb.ToString();
    }

    /// <summary>
    /// The document as HTML, to paste into an email, a chat or a word processor with its headings,
    /// lists and tables. Every value is escaped text: nothing a requester wrote becomes markup. A
    /// drawing can't travel with pasted text, so its title, its caption and its content as a list do.
    /// </summary>
    public string ToHtml()
    {
        var sb = new StringBuilder();
        foreach (var block in _blocks)
        {
            WriteHtml(sb, block);
        }

        return sb.ToString();
    }

    private static string Html(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "").ReplaceLineEndings("<br>");

    private static void HtmlList(StringBuilder sb, IEnumerable<string> items)
    {
        sb.Append("<ul>");
        foreach (var item in items)
        {
            sb.Append("<li>").Append(Html(item)).Append("</li>");
        }

        sb.Append("</ul>\n");
    }

    private static void WriteHtml(StringBuilder sb, MarkdownBlock block)
    {
        switch (block)
        {
            case MarkdownHeading heading:
                var tag = "h" + heading.Level.ToString(System.Globalization.CultureInfo.InvariantCulture);
                sb.Append('<').Append(tag).Append('>').Append(Html(heading.Text)).Append("</").Append(tag).Append(">\n");
                break;

            case MarkdownParagraph { Italic: true } paragraph:
                sb.Append("<p><em>").Append(Html(paragraph.Text)).Append("</em></p>\n");
                break;

            case MarkdownParagraph paragraph:
                sb.Append("<p>").Append(Html(paragraph.Text)).Append("</p>\n");
                break;

            case MarkdownBullets bullets:
                HtmlList(sb, bullets.Items);
                break;

            case MarkdownQuote quote:
                sb.Append("<blockquote>");
                foreach (var line in quote.Lines)
                {
                    sb.Append("<p>").Append(Html(line)).Append("</p>");
                }

                sb.Append("</blockquote>\n");
                break;

            case MarkdownFields fields:
                sb.Append("<table>");
                foreach (var field in fields.Fields)
                {
                    sb.Append("<tr><th>").Append(Html(field.Name)).Append("</th><td>").Append(Html(field.Value)).Append("</td></tr>");
                }

                sb.Append("</table>\n");
                break;

            case MarkdownDrawing drawing:
                sb.Append("<p><strong>").Append(Html(drawing.Title)).Append("</strong></p>\n");
                sb.Append("<p><em>").Append(Html(drawing.Caption)).Append("</em></p>\n");
                HtmlList(sb, drawing.AsText);
                break;

            case MarkdownTable table:
                sb.Append("<table>");
                if (table.Headers.Any(h => h.Length > 0))
                {
                    sb.Append("<tr>");
                    foreach (var header in table.Headers)
                    {
                        sb.Append("<th>").Append(Html(header)).Append("</th>");
                    }

                    sb.Append("</tr>");
                }

                foreach (var row in table.Rows)
                {
                    sb.Append("<tr>");
                    for (var i = 0; i < row.Count; i++)
                    {
                        var cell = Html(row[i]);
                        sb.Append(table.BoldFirstColumn && i == 0 ? "<th>" : "<td>").Append(cell).Append(table.BoldFirstColumn && i == 0 ? "</th>" : "</td>");
                    }

                    sb.Append("</tr>");
                }

                sb.Append("</table>\n");
                break;

            default:
                throw new InvalidOperationException($"Kvasir can't write a {block.GetType().Name} as HTML.");
        }
    }

    /// <summary>Text for a table cell: a backslash or a pipe in it must not end or split the cell.</summary>
    public static string Cell(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");
    }

    private static void Write(StringBuilder sb, MarkdownBlock block)
    {
        switch (block)
        {
            case MarkdownHeading heading:
                sb.Append('#', heading.Level).Append(' ').AppendLine(heading.Text);
                break;

            case MarkdownParagraph { Italic: true } paragraph:
                sb.Append('_').Append(paragraph.Text).AppendLine("_");
                break;

            case MarkdownParagraph paragraph:
                sb.AppendLine(paragraph.Text);
                break;

            case MarkdownBullets bullets:
                foreach (var item in bullets.Items)
                {
                    sb.Append("- ").AppendLine(item);
                }

                break;

            case MarkdownQuote quote:
                foreach (var line in quote.Lines)
                {
                    sb.Append("> ").AppendLine(line);
                }

                break;

            case MarkdownFields fields:
                foreach (var field in fields.Fields)
                {
                    sb.Append("- **").Append(field.Name).Append(":** ").AppendLine(field.Value);
                }

                break;

            case MarkdownDrawing drawing:
                // The title is alternative text: a bracket or a backslash in it must not end the link.
                sb.Append("![").Append(drawing.Title.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("[", "\\[", StringComparison.Ordinal).Replace("]", "\\]", StringComparison.Ordinal))
                  .Append("](").Append(drawing.File).AppendLine(")");
                sb.AppendLine();
                sb.Append('_').Append(drawing.Caption).AppendLine("_");
                sb.AppendLine();
                foreach (var line in drawing.AsText)
                {
                    sb.Append("- ").AppendLine(line);
                }

                break;

            case MarkdownTable table:
                Row(sb, [.. table.Headers.Select(h => h.Length == 0 ? null : h)], bold: false, escape: false);
                sb.Append('|');
                foreach (var _ in table.Headers)
                {
                    sb.Append("---|");
                }

                sb.AppendLine();
                foreach (var row in table.Rows)
                {
                    Row(sb, row, table.BoldFirstColumn, escape: true);
                }

                break;

            default:
                throw new InvalidOperationException($"Kvasir can't write a {block.GetType().Name} as Markdown.");
        }
    }

    private static void Row(StringBuilder sb, IReadOnlyList<string?> cells, bool bold, bool escape)
    {
        sb.Append('|');
        for (var i = 0; i < cells.Count; i++)
        {
            if (cells[i] is not { } cell)
            {
                sb.Append(" |");
                continue;
            }

            var text = escape ? Cell(cell) : cell;
            if (bold && i == 0 && text.Length > 0)
            {
                sb.Append(" **").Append(text).Append("** |");
            }
            else
            {
                sb.Append(' ').Append(text).Append(" |");
            }
        }

        sb.AppendLine();
    }
}
