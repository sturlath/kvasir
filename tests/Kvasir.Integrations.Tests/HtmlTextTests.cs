using System.Diagnostics;
using System.Text;
using Shouldly;

namespace Kvasir.Integrations.Tests;

public class HtmlTextTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n ")]
    [InlineData("<p></p><div> </div>")]
    public void Nothing_in_gives_nothing_out(string? html) => HtmlText.ToPlainText(html).ShouldBeEmpty();

    [Fact]
    public void Paragraphs_and_line_breaks_become_lines() =>
        HtmlText.ToPlainText("<p>First   paragraph.</p><p>Second<br>line<br/>three</p><div>A div</div>")
            .ShouldBe("First paragraph.\nSecond\nline\nthree\nA div");

    [Fact]
    public void Headings_stand_on_their_own_line() =>
        HtmlText.ToPlainText("intro<h1>Title</h1>text <h2>Sub <em>title</em></h2>more")
            .ShouldBe("intro\nTitle\ntext\nSub title\nmore");

    [Fact]
    public void Inline_markup_does_not_break_words_or_lines() =>
        HtmlText.ToPlainText("<p>Some <b>bold</b>, <i>italic</i> and <a href=\"https://example.com/x\">a link</a>.</p>")
            .ShouldBe("Some bold, italic and a link.");

    [Fact]
    public void List_items_get_a_dash_and_nested_lists_are_indented() =>
        HtmlText.ToPlainText("<ul><li>One</li><li><p>Two</p><ol><li>Two A</li><li>Two B</li></ol></li><li>Three</li></ul><p>After</p>")
            .ShouldBe("- One\n- Two\n  - Two A\n  - Two B\n- Three\nAfter");

    [Fact]
    public void Table_rows_become_lines_with_cells_joined_by_a_bar() =>
        HtmlText.ToPlainText(
                "<table><thead><tr><th>Name</th><th>Value</th></tr></thead>" +
                "<tbody><tr><td><p>Limit</p></td><td><p>10</p><p>per day</p></td></tr>" +
                "<tr><td>Empty</td><td></td></tr></tbody></table><p>After</p>")
            .ShouldBe("Name | Value\nLimit | 10 per day\nEmpty |\nAfter");

    [Fact]
    public void Entities_are_decoded_and_whitespace_is_collapsed() =>
        HtmlText.ToPlainText("<p>Fish &amp; chips &lt;now&gt;&nbsp;&nbsp;for &#8364;5 \t\n  only &eacute;</p>")
            .ShouldBe("Fish & chips <now> for €5 only é");

    [Fact]
    public void Scripts_styles_and_comments_are_dropped() =>
        HtmlText.ToPlainText(
                "<p>Before</p><script>alert('secret')</script><style>p { color: red }</style>" +
                "<!-- a comment --><noscript>no script</noscript><p>After</p>")
            .ShouldBe("Before\nAfter");

    [Fact]
    public void A_full_document_gives_only_the_body_text() =>
        HtmlText.ToPlainText("<!doctype html><html><head><title>Tab title</title><style>x{}</style></head><body><p>Body</p></body></html>")
            .ShouldBe("Body");

    [Fact]
    public void Preformatted_text_keeps_its_lines() =>
        HtmlText.ToPlainText("<pre>line one\n  line two\nline three</pre>")
            .ShouldBe("line one\nline two\nline three");

    [Fact]
    public void A_confluence_macro_keeps_its_body_and_drops_its_settings() =>
        HtmlText.ToPlainText(
                """
                <p>Intro</p>
                <ac:structured-macro ac:name="info" ac:schema-version="1" ac:macro-id="abc-123">
                  <ac:parameter ac:name="title">SETTING-TITLE</ac:parameter>
                  <ac:parameter ac:name="icon">false</ac:parameter>
                  <ac:rich-text-body><p>Remember the <strong>deadline</strong>.</p><ul><li>Friday</li></ul></ac:rich-text-body>
                </ac:structured-macro>
                <p>Outro</p>
                """)
            .ShouldBe("Intro\nRemember the deadline.\n- Friday\nOutro");

    [Fact]
    public void A_confluence_code_macro_keeps_the_code_from_its_cdata_body() =>
        HtmlText.ToPlainText(
                "<ac:structured-macro ac:name=\"code\"><ac:parameter ac:name=\"language\">sql</ac:parameter>" +
                "<ac:plain-text-body><![CDATA[SELECT *\nFROM t WHERE a < 5 && b > 2;]]></ac:plain-text-body></ac:structured-macro><p>After</p>")
            .ShouldBe("SELECT *\nFROM t WHERE a < 5 && b > 2;\nAfter");

    [Fact]
    public void A_self_closed_confluence_element_does_not_swallow_what_follows() =>
        HtmlText.ToPlainText(
                "<p>Before</p><ac:structured-macro ac:name=\"toc\" ac:schema-version=\"1\" />" +
                "<p>Status <ac:structured-macro ac:name=\"status\"><ac:parameter ac:name=\"title\" /></ac:structured-macro> shown</p>" +
                "<p>Smile <ac:emoticon ac:name=\"tick\" /> done</p><p>After <ac:image><ri:attachment ri:filename=\"a.png\" /></ac:image> image</p>")
            .ShouldBe("Before\nStatus shown\nSmile done\nAfter image");

    [Fact]
    public void A_confluence_page_link_shows_its_text_or_else_the_page_title() =>
        HtmlText.ToPlainText(
                "<p>See <ac:link><ri:page ri:content-title=\"Release plan\" ri:space-key=\"OPS\" /></ac:link> and " +
                "<ac:link><ri:page ri:content-title=\"Hidden title\" /><ac:plain-text-link-body><![CDATA[the notes]]></ac:plain-text-link-body></ac:link> and " +
                "<ac:link><ri:page ri:content-title=\"Other title\" /><ac:link-body>rich <b>text</b></ac:link-body></ac:link> and " +
                "<ac:link><ri:attachment ri:filename=\"spec.pdf\" /></ac:link>.</p>")
            .ShouldBe("See Release plan and the notes and rich text and spec.pdf.");

    [Fact]
    public void Confluence_tasks_and_dates_read_as_a_list() =>
        HtmlText.ToPlainText(
                "<ac:task-list><ac:task><ac:task-id>1</ac:task-id><ac:task-status>incomplete</ac:task-status>" +
                "<ac:task-body>Write the brief by <time datetime=\"2026-01-31\" /></ac:task-body></ac:task>" +
                "<ac:task><ac:task-id>2</ac:task-id><ac:task-status>complete</ac:task-status><ac:task-body>Review</ac:task-body></ac:task></ac:task-list>")
            .ShouldBe("- Write the brief by 2026-01-31\n- Review");

    [Theory]
    [InlineData("<p>Unclosed <b>bold <i>and italic", "Unclosed bold and italic")]
    [InlineData("<div><p>One<p>Two</div></span></p>Three", "One\nTwo\nThree")]
    [InlineData("<ul><li>One<li>Two</ul", "- One\n- Two")]
    [InlineData("just text, no tags & a stray < sign", "just text, no tags & a stray < sign")]
    [InlineData("<table><td>loose cell<tr><td>a<td>b", "loose cell\na | b")]
    [InlineData("<![CDATA[never closed", "never closed")]
    [InlineData("<ac:link><ri:page ri:content-title=\"T\"", "")]
    [InlineData("<ac:x a=\"unclosed quote /><p>text</p>", "")]
    [InlineData("<p>a</p><!-- never closed <p>b</p>", "a")]
    [InlineData("<<<>>> <p <p>x</p>", "<<<>>>\nx")]
    public void Broken_markup_still_gives_text_and_does_not_throw(string html, string expected) =>
        HtmlText.ToPlainText(html).ShouldBe(expected);

    [Fact]
    public void Nesting_as_deep_as_a_real_page_keeps_its_structure()
    {
        var html = new StringBuilder();
        for (var i = 0; i < 40; i++)
        {
            html.Append("<div><ul><li>");
        }

        html.Append("bottom");
        for (var i = 0; i < 40; i++)
        {
            html.Append("</li></ul></div>");
        }

        html.Append("<p>after</p>");

        var text = HtmlText.ToPlainText(html.ToString());

        text.ShouldEndWith("- bottom\nafter");
    }

    [Fact]
    public void Absurdly_deep_nesting_is_flattened_and_keeps_its_text()
    {
        // Left alone, an HTML parser needs minutes for this and a recursive walk overflows the stack.
        var html = new StringBuilder("<p>top</p>");
        for (var i = 0; i < 200_000; i++)
        {
            html.Append("<div><ul><li>");
        }

        html.Append("bottom<table><tr><td>cell</td></tr></table><script>alert(1)</script>");
        html.Append("<ac:structured-macro><ac:parameter ac:name=\"a\">SETTING</ac:parameter></ac:structured-macro>");
        var watch = Stopwatch.StartNew();

        var text = HtmlText.ToPlainText(html.ToString());

        text.ShouldBe("top\nbottom\ncell");
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Theory]
    // Plain piles of unclosed tags.
    [InlineData("<div>")]
    [InlineData("<b><i><a href=x>")]
    [InlineData("<ac:x><ri:y>")]
    [InlineData("<table><td>")]
    [InlineData("<a><table>")]
    // Tricks that make a careless counter see less nesting than the parser does.
    [InlineData("<div><!--</div>-->")]
    [InlineData("<!--><div>")]
    [InlineData("<div><script></div></script>")]
    [InlineData("<div><style></div></style>")]
    [InlineData("<div><textarea></div></textarea>")]
    [InlineData("<ac:a><div></ac:a>")]
    [InlineData("<div a=\"'></div>\">")]
    [InlineData("<div a='></div>'>")]
    [InlineData("<div \"></div><div \">")]
    [InlineData("<div/>")]
    [InlineData("<svg><g></svg><div>")]
    [InlineData("<math><mi><div>")]
    [InlineData("<template><div></template><div>")]
    [InlineData("<select><div></select><div>")]
    [InlineData("<div><![CDATA[</div>]]>")]
    [InlineData("<DIV></div ><Div>")]
    // Tags the parser re-opens by itself after a block closes.
    [InlineData("<p><b></p>x")]
    [InlineData("<p><b class=a><i></p>x")]
    public void Hostile_repetition_finishes_quickly_and_keeps_the_text_after_it(string unit)
    {
        var html = string.Concat(Enumerable.Repeat(unit, 100_000)) + "<p>the end</p>";
        var watch = Stopwatch.StartNew();

        var text = HtmlText.ToPlainText(html);

        text.ShouldEndWith("the end");
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Random_tag_soup_never_throws_and_never_takes_long(int seed)
    {
        // Every kind of piece that changes how a parser nests things, in no sensible order.
        string[] pieces =
        [
            "<div>", "</div>", "<p>", "</p>", "<b>", "</b>", "<i class=x>", "</i>", "<a href=y>", "</a>",
            "<ul>", "</ul>", "<li>", "</li>", "<table>", "</table>", "<tr>", "<td>", "</td>", "</tr>",
            "<caption>", "<button>", "</button>", "<form>", "</form>", "<h1>", "</h2>", "<pre>", "</pre>",
            "<ac:x>", "</ac:x>", "<ac:y />", "<ri:z a=\"<div>\">", "<span>", "</span>", "<nobr>", "<font size=1>",
            "<!--", "-->", "<!-->", "<![CDATA[", "]]>", "<script></div>", "</script>", "<style></p></style>", "<textarea></li></textarea>",
            "<svg>", "</svg>", "<math>", "<select>", "<option>", "<template>", "</template>", "<object>",
            "<marquee>", "<applet>", "</applet>", "<dl>", "<dt>", "<dd>", "</dl>", "<br>", "</br>", "<hr/>",
            "<", ">", "\"", "'", "=", "/", " ", "text ", "&amp;", "&", "</", "<p <p>", "<div a='>'>", "<body>", "</html>",
        ];
        var random = new Random(seed);
        var html = new StringBuilder();
        for (var i = 0; i < 60_000; i++)
        {
            html.Append(pieces[random.Next(pieces.Length)]);
        }

        var watch = Stopwatch.StartNew();

        Should.NotThrow(() => HtmlText.ToPlainText(html.ToString()));

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Theory]
    [InlineData("<li>item", "- item")]
    [InlineData("<p>para", "para")]
    [InlineData("<tr><td>a<td>b", "a | b")]
    [InlineData("<dt>term<dd>meaning", "term\nmeaning")]
    [InlineData("<p>para<ul><li>item</ul>", "para\n- item")]
    public void Long_runs_of_tags_without_end_tags_are_not_mistaken_for_deep_nesting(string unit, string expectedLines)
    {
        const int Count = 2_000;
        var html = "<table>" + string.Concat(Enumerable.Repeat(unit, Count)) + "</table>";
        if (!unit.StartsWith("<tr>", StringComparison.Ordinal))
        {
            html = string.Concat(Enumerable.Repeat(unit, Count));
        }

        var text = HtmlText.ToPlainText(html);

        text.ShouldBe(string.Join("\n", Enumerable.Repeat(expectedLines, Count)));
    }

    [Fact]
    public void Only_the_attributes_the_text_needs_reach_the_parser()
    {
        var cleaned = MarkupCleaner.Clean(
            "<p onclick=\"steal()\" style=\"x\">A <a href=\"https://evil.example/\">link</a> " +
            "<img src=\"http://169.254.169.254/\" onerror=\"x()\"> <time datetime=\"2026-01-31\" class=\"d\" /> " +
            "<ac:link><ri:page ri:content-title=\"Say &quot;hi&quot;\" ri:space-key=\"S\" /></ac:link></p><!-- note -->");

        cleaned.ShouldBe(
            "<!DOCTYPE html><p>A <a>link</a> <img> <time datetime=\"2026-01-31\"></time> " +
            "<ac:link><ri:page ri:content-title=\"Say &quot;hi&quot;\"></ri:page></ac:link></p>");
    }

    [Fact]
    public void Markup_that_refers_to_remote_things_is_only_read_as_text() =>
        HtmlText.ToPlainText(
                "<p>Text</p><img src=\"http://169.254.169.254/latest/meta-data/\" alt=\"pic\">" +
                "<link rel=\"stylesheet\" href=\"https://evil.example/x.css\"><iframe src=\"https://evil.example/\">frame</iframe>" +
                "<object data=\"https://evil.example/o\">obj</object><p>More</p>")
            .ShouldBe("Text\nMore");
}
