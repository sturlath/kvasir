using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Kvasir.Integrations;

/// <summary>
/// Turns HTML, or a wiki's storage format (XHTML with macro elements), into plain text a person or an AI can read.
/// The markup is only parsed: no scripts run and nothing it refers to (images, links, styles) is fetched.
/// </summary>
public static class HtmlText
{
    private const int MaxInputChars = 4_000_000;
    private const int MaxListIndent = 8;

    private static readonly HashSet<string> Blocks = new(StringComparer.Ordinal)
    {
        "address", "article", "aside", "blockquote", "caption", "dd", "details", "div", "dl", "dt",
        "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6",
        "header", "main", "nav", "p", "section", "summary", "table", "tbody", "tfoot", "thead",
        // Wiki macro bodies and page layout. A macro itself is not a block: one without a body
        // (a status lozenge, say) sits inside a sentence.
        "ac:rich-text-body", "ac:layout", "ac:layout-section", "ac:layout-cell",
        "ac:task-body",
    };

    /// <summary>
    /// Returns the readable text: one line per block, list items as "- item", table rows with
    /// cells joined by " | ". For wiki macros the body text is kept and the settings are dropped.
    /// Never throws on malformed markup. Markup nested deeper than any real page is flattened:
    /// its text is kept, one line per block, without list or table marks.
    /// </summary>
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        if (html.Length > MaxInputChars)
        {
            html = html[..MaxInputChars];
        }

        // The cleaner drops scripts, styles, comments and every attribute that could point
        // somewhere, and bounds the nesting. The parser is a bare one: it has no loaders, so it
        // cannot request anything, and scripting is off.
        var parser = new HtmlParser(new HtmlParserOptions { IsScripting = false });
        using var document = parser.ParseDocument(MarkupCleaner.Clean(html));
        INode? root = document.Body ?? document.DocumentElement;
        if (root is null)
        {
            return string.Empty;
        }

        var writer = new PlainTextWriter();
        var state = new WalkState();

        // An explicit stack instead of recursion, so nesting cannot overflow the call stack.
        var pending = new Stack<Frame>();
        PushChildren(pending, root);
        while (pending.TryPop(out var frame))
        {
            if (frame.Exit)
            {
                Leave((IElement)frame.Node, frame.Mark, writer, state);
            }
            else if (frame.Node is IText text)
            {
                writer.Text(text.Data, state.PreDepth > 0);
            }
            else if (frame.Node is IElement element)
            {
                var mark = Enter(element, writer, state);
                pending.Push(new Frame(element, Exit: true, mark));
                PushChildren(pending, element);
            }
        }

        return writer.ToString();
    }

    private static void PushChildren(Stack<Frame> pending, INode parent)
    {
        var children = parent.ChildNodes;
        for (var i = children.Length - 1; i >= 0; i--)
        {
            pending.Push(new Frame(children[i], Exit: false, Mark: 0));
        }
    }

    private static int Enter(IElement element, PlainTextWriter writer, WalkState state)
    {
        switch (element.LocalName)
        {
            case "br":
            case "hr":
                writer.BlockBoundary();
                break;
            case "ul":
            case "ol":
            case "ac:task-list":
                writer.BlockBoundary();
                state.ListDepth++;
                break;
            case "li":
            case "ac:task":
                writer.StartItem(Math.Min(state.ListDepth, MaxListIndent));
                break;
            case "tr":
                writer.BlockBoundary();
                state.RowCells.Push(0);
                break;
            case "td":
            case "th":
                if (state.RowCells.TryPop(out var cells))
                {
                    if (cells > 0)
                    {
                        writer.CellSeparator();
                    }

                    state.RowCells.Push(cells + 1);
                }

                writer.CellDepth++;
                break;
            case "pre":
            case "ac:plain-text-body":
                writer.BlockBoundary();
                state.PreDepth++;
                break;
            case "time":
                // Wiki dates are <time datetime="2026-01-31" /> with no text.
                if (element.GetAttribute("datetime") is { Length: > 0 } date)
                {
                    writer.Text(date, preserveLines: false);
                }

                break;
            default:
                if (Blocks.Contains(element.LocalName))
                {
                    writer.BlockBoundary();
                }

                break;
        }

        return writer.Written;
    }

    private static void Leave(IElement element, int mark, PlainTextWriter writer, WalkState state)
    {
        switch (element.LocalName)
        {
            case "ul":
            case "ol":
            case "ac:task-list":
                state.ListDepth = Math.Max(0, state.ListDepth - 1);
                writer.BlockBoundary();
                break;
            case "li":
            case "ac:task":
                writer.EndItem();
                break;
            case "tr":
                state.RowCells.TryPop(out _);
                writer.BlockBoundary();
                break;
            case "td":
            case "th":
                writer.CellDepth = Math.Max(0, writer.CellDepth - 1);
                break;
            case "pre":
            case "ac:plain-text-body":
                state.PreDepth = Math.Max(0, state.PreDepth - 1);
                writer.BlockBoundary();
                break;
            case "ac:link":
                // A link with no text of its own: show what it points to.
                if (writer.Written == mark && LinkTarget(element) is { } target)
                {
                    writer.Text(target, preserveLines: false);
                }

                break;
            default:
                if (Blocks.Contains(element.LocalName))
                {
                    writer.BlockBoundary();
                }

                break;
        }
    }

    private static string? LinkTarget(IElement link)
    {
        foreach (var child in link.Children)
        {
            var title = child.LocalName switch
            {
                "ri:page" or "ri:blog-post" => child.GetAttribute("ri:content-title"),
                "ri:attachment" => child.GetAttribute("ri:filename"),
                _ => null,
            };

            if (!string.IsNullOrWhiteSpace(title))
            {
                return title;
            }
        }

        return null;
    }

    private readonly record struct Frame(INode Node, bool Exit, int Mark);

    private sealed class WalkState
    {
        public int ListDepth { get; set; }

        public int PreDepth { get; set; }

        /// <summary>For each open table row, how many cells it has had so far.</summary>
        public Stack<int> RowCells { get; } = new();
    }

    /// <summary>Builds the text line by line, collapsing whitespace as it goes.</summary>
    private sealed class PlainTextWriter
    {
        private readonly StringBuilder _text = new();
        private bool _lineHasText;
        private bool _pendingSpace;
        private string? _itemPrefix;

        /// <summary>Above zero while inside a table cell, where blocks become spaces so a row stays on one line.</summary>
        public int CellDepth { get; set; }

        /// <summary>How many visible characters have been written; used to tell whether an element produced text.</summary>
        public int Written { get; private set; }

        public void Text(string data, bool preserveLines)
        {
            foreach (var c in data)
            {
                if (preserveLines && c == '\n')
                {
                    BlockBoundary();
                }
                else if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    _pendingSpace = _lineHasText;
                }
                else
                {
                    Put(c);
                }
            }
        }

        public void BlockBoundary()
        {
            if (CellDepth > 0)
            {
                _pendingSpace = _lineHasText;
                return;
            }

            if (_lineHasText)
            {
                _text.Append('\n');
                _lineHasText = false;
            }

            _pendingSpace = false;
        }

        public void StartItem(int listDepth)
        {
            BlockBoundary();
            if (CellDepth > 0)
            {
                Put('-');
                _pendingSpace = true;
                return;
            }

            _itemPrefix = new string(' ', 2 * Math.Max(0, listDepth - 1)) + "- ";
        }

        public void EndItem()
        {
            BlockBoundary();
            _itemPrefix = null;
        }

        public void CellSeparator()
        {
            if (_lineHasText)
            {
                _text.Append(" |");
            }
            else
            {
                FlushPrefix();
                _text.Append('|');
                _lineHasText = true;
            }

            _pendingSpace = true;
        }

        public override string ToString() => _text.ToString().TrimEnd('\n');

        private void Put(char c)
        {
            if (!_lineHasText)
            {
                FlushPrefix();
            }

            if (_pendingSpace)
            {
                _text.Append(' ');
                _pendingSpace = false;
            }

            _text.Append(c);
            _lineHasText = true;
            Written++;
        }

        private void FlushPrefix()
        {
            if (_itemPrefix is not null)
            {
                _text.Append(_itemPrefix);
                _itemPrefix = null;
            }
        }
    }
}
