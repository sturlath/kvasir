using System.Text;

namespace Kvasir.Integrations;

/// <summary>
/// Rewrites untrusted markup into a plain, predictable form before the HTML parser sees it.
/// <para>
/// Every tag is read here and written out again from scratch: only the name and the few
/// attributes the text needs. Comments, doctypes, scripts, styles and other elements whose
/// content is not text are removed. Because the parser only ever sees what was written here,
/// it cannot read the markup differently from this class, and that is what makes the nesting
/// count below trustworthy.
/// </para>
/// <para>
/// HTML parsers get very slow on deep nesting (each new tag looks back through all the open
/// ones). When the markup nests deeper than any real page, it is flattened instead: tags
/// become line breaks or nothing, and the text is kept.
/// </para>
/// </summary>
internal static class MarkupCleaner
{
    /// <summary>Deeper nesting than this is not a real document; it is flattened.</summary>
    internal const int MaxDepth = 200;

    private const int MaxTagNameLength = 64;

    private static readonly HashSet<string> VoidElements = new(StringComparer.Ordinal)
    {
        "area", "base", "basefont", "bgsound", "br", "col", "embed", "frame", "hr", "img", "input",
        "keygen", "link", "meta", "param", "source", "track", "wbr",
    };

    /// <summary>
    /// Removed together with everything inside them. Either the content is not text for a reader,
    /// or the parser would switch to special rules inside (raw text, foreign content) that this
    /// class does not want to depend on.
    /// </summary>
    private static readonly HashSet<string> RemovedWithContent = new(StringComparer.Ordinal)
    {
        "script", "style", "template", "noscript", "iframe", "noembed", "noframes", "xmp", "textarea",
        "title", "svg", "math", "select", "object", "plaintext",
        // Wiki storage format: macro settings, template hints, pictures, smileys and task bookkeeping.
        "ac:parameter", "ac:placeholder", "ac:image", "ac:emoticon", "ac:task-id", "ac:task-status",
    };

    /// <summary>
    /// The removed elements whose content a parser reads as raw text. With no end tag they
    /// swallow the rest of the input, as they do in a browser.
    /// </summary>
    private static readonly HashSet<string> RawText = new(StringComparer.Ordinal)
    {
        "script", "style", "textarea", "title", "xmp", "plaintext", "iframe", "noembed", "noframes",
    };

    /// <summary>
    /// Elements whose end tag closes everything opened inside them, however carelessly nested
    /// (a list ending while an item is still open, say).
    /// </summary>
    private static readonly HashSet<string> EndTagClosesThrough = new(StringComparer.Ordinal)
    {
        "address", "article", "aside", "blockquote", "details", "div", "dl", "fieldset", "figcaption",
        "figure", "footer", "header", "main", "nav", "ol", "pre", "section", "summary", "ul",
        "li", "dd", "dt", "p", "table",
    };

    /// <summary>An end tag does not reach past these to close something outside them.</summary>
    private static readonly HashSet<string> ScopeBoundaries = new(StringComparer.Ordinal)
    {
        "applet", "button", "caption", "marquee", "table", "td", "th",
    };

    /// <summary>
    /// Elements a parser opens again by itself after a block that contained them closes. They
    /// stay counted as open until their own end tag arrives.
    /// </summary>
    private static readonly HashSet<string> Reopened = new(StringComparer.Ordinal)
    {
        "a", "b", "big", "code", "em", "font", "i", "nobr", "s", "small", "strike", "strong", "tt", "u",
    };

    /// <summary>Elements a parser closes by itself when a block starts while a paragraph is open.</summary>
    private static readonly HashSet<string> ClosesParagraph = new(StringComparer.Ordinal)
    {
        "address", "article", "aside", "blockquote", "details", "div", "dl", "fieldset", "figcaption",
        "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "main", "nav", "ol",
        "p", "pre", "section", "table", "ul", "li", "dd", "dt",
    };

    /// <summary>In flattened output these become a line break; everything else just disappears.</summary>
    private static readonly HashSet<string> LineMakers = new(StringComparer.Ordinal)
    {
        "address", "article", "aside", "blockquote", "br", "caption", "dd", "details", "div", "dl", "dt",
        "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6",
        "header", "hr", "li", "main", "nav", "ol", "p", "pre", "section", "summary", "table", "td",
        "th", "tr", "ul",
        "ac:rich-text-body", "ac:plain-text-body", "ac:layout-section", "ac:layout-cell", "ac:task",
    };

    /// <summary>The only attributes the text needs. Everything else (links, sources, styles, handlers) is dropped.</summary>
    private static readonly string[] KeptAttributes = ["datetime", "ri:content-title", "ri:filename"];

    /// <summary>Returns markup that is safe and quick to parse, flattened when the input nests too deep.</summary>
    internal static string Clean(string html) => Rewrite(html, flatten: false) ?? Rewrite(html, flatten: true)!;

    /// <summary>
    /// One pass over the input, linear in its length. Returns null when not flattening and the
    /// nesting goes past <see cref="MaxDepth"/>.
    /// </summary>
    private static string? Rewrite(string html, bool flatten)
    {
        // Standards mode, so the parser closes an open paragraph before a table, as counted below.
        var output = new StringBuilder(html.Length + 32).Append("<!DOCTYPE html>");

        // The names of the elements this pass believes are open. It is deliberately pessimistic:
        // an entry is only removed when the parser is certain to have closed that element too,
        // so the parser's own depth never runs far ahead of this one.
        var open = new List<string>();
        var attributes = new List<(string Name, string Value)>();

        // Removed elements already known to have no end tag further on, so the search is not repeated.
        var withoutEndTag = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;

        while (position < html.Length)
        {
            var tagStart = html.IndexOf('<', position);
            if (tagStart < 0)
            {
                output.Append(html, position, html.Length - position);
                break;
            }

            output.Append(html, position, tagStart - position);
            var rest = html.AsSpan(tagStart);

            if (rest.StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                // Wiki storage format puts code and plain-text bodies in CDATA, which HTML does not have.
                var start = tagStart + "<![CDATA[".Length;
                var close = html.IndexOf("]]>", start, StringComparison.Ordinal);
                AppendText(output, html.AsSpan(start, (close < 0 ? html.Length : close) - start));
                position = close < 0 ? html.Length : close + 3;
                continue;
            }

            if (rest.StartsWith("<!--", StringComparison.Ordinal))
            {
                var close = html.IndexOf("-->", tagStart + 4, StringComparison.Ordinal);
                position = close < 0 ? html.Length : close + 3;
                continue;
            }

            if (rest.Length > 1 && rest[1] is '!' or '?')
            {
                // Doctype, processing instruction or another declaration.
                var close = html.IndexOf('>', tagStart + 2);
                position = close < 0 ? html.Length : close + 1;
                continue;
            }

            var isEndTag = rest.Length > 1 && rest[1] == '/';
            var nameStart = tagStart + (isEndTag ? 2 : 1);
            if (nameStart >= html.Length || !char.IsAsciiLetter(html[nameStart]))
            {
                // A "<" that does not start a tag is just a character.
                output.Append("&lt;");
                position = tagStart + 1;
                continue;
            }

            var nameEnd = nameStart + 1;
            while (nameEnd < html.Length && !IsSpace(html[nameEnd]) && html[nameEnd] is not ('/' or '>'))
            {
                nameEnd++;
            }

            attributes.Clear();
            var tagEnd = ReadAttributes(html, nameEnd, attributes, out var selfClosing);
            if (tagEnd < 0)
            {
                // The tag never ends. A parser drops it at the end of input; so does this.
                break;
            }

            position = tagEnd + 1;

            var name = TagName(html.AsSpan(nameStart, nameEnd - nameStart));
            if (name is null || name is "html" or "head" or "body" or "frameset")
            {
                continue;
            }

            if (isEndTag)
            {
                if (RemovedWithContent.Contains(name))
                {
                    // Its start tag was removed with the content, so this one closes nothing.
                    continue;
                }

                if (flatten)
                {
                    AppendFlat(output, name);
                    continue;
                }

                output.Append("</").Append(name).Append('>');
                CloseInCount(open, name);
                continue;
            }

            // HTML only honours "/>" on elements it knows to be empty. A wiki's own elements
            // (and its dates) are XML, where it really does close the element.
            var closesItself = selfClosing && (name.Contains(':', StringComparison.Ordinal) || name == "time");

            if (RemovedWithContent.Contains(name))
            {
                if (closesItself)
                {
                    continue;
                }

                var afterEndTag = withoutEndTag.Contains(name) ? -1 : FindAfterEndTag(html, position, name);
                if (afterEndTag >= 0)
                {
                    position = afterEndTag;
                }
                else if (RawText.Contains(name))
                {
                    break;
                }
                else
                {
                    // No end tag: only the tag itself goes, and what follows is read as usual.
                    withoutEndTag.Add(name);
                }

                continue;
            }

            if (flatten)
            {
                AppendFlat(output, name);
                continue;
            }

            AppendStartTag(output, name, attributes);
            if (VoidElements.Contains(name))
            {
                continue;
            }

            if (closesItself)
            {
                output.Append("</").Append(name).Append('>');
                continue;
            }

            ForgetWhatTheParserClosesItself(open, name);
            open.Add(name);
            if (open.Count > MaxDepth)
            {
                return null;
            }
        }

        return output.ToString();
    }

    /// <summary>
    /// Mirrors the cases where a new tag closes the element directly above it, such as a second
    /// <c>&lt;li&gt;</c> or <c>&lt;p&gt;</c> with no end tag in between. Only the certain cases:
    /// when in doubt the entry stays, which errs towards flattening.
    /// </summary>
    private static void ForgetWhatTheParserClosesItself(List<string> open, string name)
    {
        if (open.Count == 0)
        {
            return;
        }

        var top = open[^1];
        var closesTop = top switch
        {
            "p" => ClosesParagraph.Contains(name),
            "li" => name == "li",
            "td" or "th" => name is "td" or "th",
            "tr" => name == "tr",
            "dt" or "dd" => name is "dt" or "dd",
            "option" => name == "option",
            _ => false,
        };

        if (closesTop)
        {
            open.RemoveAt(open.Count - 1);
        }
        else if (name == "tr" && top is "td" or "th" && open.Count > 1 && open[^2] == "tr")
        {
            // A new row while a cell is open closes the cell and its row.
            open.RemoveRange(open.Count - 2, 2);
        }
    }

    /// <summary>
    /// Takes an end tag into account. Only removes entries the parser is sure to close as well:
    /// the element on top, or, for block elements, everything up to the nearest one of that name.
    /// </summary>
    private static void CloseInCount(List<string> open, string name)
    {
        if (open.Count == 0)
        {
            return;
        }

        if (open[^1] == name)
        {
            open.RemoveAt(open.Count - 1);
            return;
        }

        if (!EndTagClosesThrough.Contains(name))
        {
            return;
        }

        for (var i = open.Count - 1; i >= 0; i--)
        {
            var entry = open[i];
            if (entry == name)
            {
                var reopened = open.Skip(i + 1).Where(Reopened.Contains).ToList();
                open.RemoveRange(i, open.Count - i);
                open.AddRange(reopened);
                return;
            }

            // A table end tag closes its open rows and cells; other end tags stop at these.
            if (name != "table" && (ScopeBoundaries.Contains(entry) || (name == "li" && entry is "ul" or "ol")))
            {
                return;
            }
        }
    }

    /// <summary>
    /// Reads from the end of the tag name to the closing ">", following the HTML rules for
    /// attributes and quoted values. Returns the index of ">" or -1 when the tag never ends.
    /// </summary>
    private static int ReadAttributes(string html, int position, List<(string Name, string Value)> kept, out bool selfClosing)
    {
        selfClosing = false;
        while (true)
        {
            while (position < html.Length && (IsSpace(html[position]) || html[position] == '/'))
            {
                selfClosing = html[position] == '/';
                position++;
            }

            if (position >= html.Length)
            {
                return -1;
            }

            if (html[position] == '>')
            {
                return position;
            }

            selfClosing = false;
            var nameStart = position;
            position++; // The first character belongs to the name whatever it is, even "=".
            while (position < html.Length && !IsSpace(html[position]) && html[position] is not ('/' or '>' or '='))
            {
                position++;
            }

            var name = html.AsSpan(nameStart, position - nameStart);
            while (position < html.Length && IsSpace(html[position]))
            {
                position++;
            }

            var value = ReadOnlySpan<char>.Empty;
            if (position < html.Length && html[position] == '=')
            {
                position++;
                while (position < html.Length && IsSpace(html[position]))
                {
                    position++;
                }

                if (position >= html.Length)
                {
                    return -1;
                }

                if (html[position] is '"' or '\'')
                {
                    var close = html.IndexOf(html[position], position + 1);
                    if (close < 0)
                    {
                        return -1;
                    }

                    value = html.AsSpan(position + 1, close - position - 1);
                    position = close + 1;
                }
                else
                {
                    var valueStart = position;
                    while (position < html.Length && !IsSpace(html[position]) && html[position] != '>')
                    {
                        position++;
                    }

                    value = html.AsSpan(valueStart, position - valueStart);
                }
            }

            foreach (var keep in KeptAttributes)
            {
                if (name.Equals(keep, StringComparison.OrdinalIgnoreCase))
                {
                    kept.Add((keep, value.ToString()));
                }
            }
        }
    }

    /// <summary>The lower-case tag name, or null for a name with characters no real element has.</summary>
    private static string? TagName(ReadOnlySpan<char> raw)
    {
        if (raw.Length > MaxTagNameLength)
        {
            return null;
        }

        foreach (var c in raw)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not (':' or '-' or '_' or '.'))
            {
                return null;
            }
        }

        return raw.ToString().ToLowerInvariant();
    }

    /// <summary>The position just after the first end tag for this element, or -1 when there is none.</summary>
    private static int FindAfterEndTag(string html, int from, string name)
    {
        var search = from;
        while (true)
        {
            var endTag = html.IndexOf("</" + name, search, StringComparison.OrdinalIgnoreCase);
            var after = endTag + 2 + name.Length;
            if (endTag < 0 || after >= html.Length)
            {
                return -1;
            }

            if (IsSpace(html[after]) || html[after] is '/' or '>')
            {
                var close = html.IndexOf('>', after);
                return close < 0 ? html.Length : close + 1;
            }

            // A longer name that only starts the same, such as </ac:parameters>.
            search = after;
        }
    }

    private static void AppendStartTag(StringBuilder output, string name, List<(string Name, string Value)> attributes)
    {
        output.Append('<').Append(name);
        foreach (var (attribute, value) in attributes)
        {
            output.Append(' ').Append(attribute).Append("=\"").Append(value.Replace("\"", "&quot;", StringComparison.Ordinal)).Append('"');
        }

        output.Append('>');
    }

    private static void AppendFlat(StringBuilder output, string name)
    {
        if (LineMakers.Contains(name))
        {
            output.Append("<br>");
        }
    }

    private static void AppendText(StringBuilder output, ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            switch (c)
            {
                case '&':
                    output.Append("&amp;");
                    break;
                case '<':
                    output.Append("&lt;");
                    break;
                default:
                    output.Append(c);
                    break;
            }
        }
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';
}
