using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Shouldly;

namespace Kvasir.Integrations.Tests;

public class MarkupCleanerTests
{
    // Pieces that change how a parser nests things: blocks, tags it closes or re-opens by itself,
    // tables, Confluence elements, and the constructs a tag counter could read differently.
    private static readonly string[] Pieces =
    [
        "<div>", "<div>", "</div>", "<p>", "</p>", "<b>", "</b>", "<i class=x>", "</i>", "<a href=y>", "</a>",
        "<ul>", "</ul>", "<ol>", "<li>", "</li>", "<table>", "</table>", "<tr>", "<td>", "<th>", "</td>", "</tr>",
        "<tbody>", "<caption>", "</caption>", "<button>", "</button>", "<form>", "</form>", "<h1>", "</h2>",
        "<pre>", "</pre>", "<blockquote>", "</blockquote>", "<section>", "</section>",
        "<ac:x>", "</ac:x>", "<ac:y />", "<ri:z a=\"<div>\">", "</ri:z>", "<span>", "</span>", "<nobr>", "<font size=1>", "</font>",
        "<!--", "-->", "<!-->", "<![CDATA[", "]]>", "<script></div>", "</script>", "<style></p></style>",
        "<textarea></li></textarea>", "<svg>", "</svg>", "<math>", "</math>", "<select>", "</select>", "<option>",
        "<template>", "</template>", "<object>", "</object>", "<marquee>", "</marquee>", "<applet>", "</applet>",
        "<dl>", "<dt>", "<dd>", "</dl>", "<br>", "</br>", "<hr/>", "<div/>", "<time datetime=1 />",
        "<", ">", "\"", "'", "=", "/", " ", "text ", "&amp;", "</", "<p <p>", "<div a='>'>", "<body>", "</body>", "</html>",
        "<frameset>", "<head>", "<title>t</title>", "<colgroup>", "<col>", "<input>", "<image>", "<noscript>", "</noscript>",
    ];

    [Fact]
    public void The_parser_never_nests_much_deeper_than_the_cleaner_allowed()
    {
        // The cleaner promises the parser a bounded depth. If its count could be fooled, some
        // mix of these pieces would give a tree far deeper than the limit.
        var parser = new HtmlParser(new HtmlParserOptions { IsScripting = false });
        var deepest = 0;

        for (var seed = 0; seed < 400; seed++)
        {
            var random = new Random(seed);
            var html = new StringBuilder();
            var count = 200 + (seed * 13 % 2500);
            for (var i = 0; i < count; i++)
            {
                html.Append(Pieces[random.Next(Pieces.Length)]);
            }

            using var document = parser.ParseDocument(MarkupCleaner.Clean(html.ToString()));
            deepest = Math.Max(deepest, Depth(document));
        }

        // Implied table parts (tbody, tr, td) can add a few levels per table on top of the count.
        deepest.ShouldBeLessThan(4 * MarkupCleaner.MaxDepth);
    }

    [Theory]
    [InlineData("<div>")]
    [InlineData("<div><span>")]
    [InlineData("<ul><li>")]
    [InlineData("<table><tr><td>")]
    [InlineData("<b class=a><div>")]
    [InlineData("<p><b class=a></p>x")]
    [InlineData("<ac:a><div></ac:a>")]
    [InlineData("<div><!--</div>-->")]
    [InlineData("<!--><div>")]
    [InlineData("<div><script></div></script>")]
    [InlineData("<svg><div></svg><div>")]
    [InlineData("<div a=\"'></div>\">")]
    public void Repeating_one_pattern_never_gets_the_parser_past_the_limit(string unit)
    {
        var parser = new HtmlParser(new HtmlParserOptions { IsScripting = false });

        foreach (var repeats in new[] { 50, 150, 199, 200, 201, 400, 5_000 })
        {
            using var document = parser.ParseDocument(MarkupCleaner.Clean(string.Concat(Enumerable.Repeat(unit, repeats))));

            Depth(document).ShouldBeLessThan(4 * MarkupCleaner.MaxDepth, $"{unit} x {repeats}");
        }
    }

    [Fact]
    public void Text_survives_cleaning_whether_or_not_the_markup_is_flattened()
    {
        const string Inner = "<p>alpha &amp; beta</p><ul><li>gamma</li></ul><![CDATA[delta < epsilon]]>";
        var shallow = "<div>" + Inner + "</div>";
        var deep = string.Concat(Enumerable.Repeat("<div>", MarkupCleaner.MaxDepth + 1)) + Inner;

        HtmlText.ToPlainText(shallow).ShouldBe("alpha & beta\n- gamma\ndelta < epsilon");
        HtmlText.ToPlainText(deep).ShouldBe("alpha & beta\ngamma\ndelta < epsilon");
    }

    private static int Depth(INode root)
    {
        var deepest = 0;
        var pending = new Stack<(INode Node, int Depth)>();
        pending.Push((root, 0));
        while (pending.TryPop(out var item))
        {
            deepest = Math.Max(deepest, item.Depth);
            foreach (var child in item.Node.ChildNodes)
            {
                pending.Push((child, item.Depth + 1));
            }
        }

        return deepest;
    }
}
