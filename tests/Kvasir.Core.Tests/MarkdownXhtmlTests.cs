using System.Xml.Linq;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// Markdown someone else wrote becomes XHTML a page can show, and nothing in it becomes markup,
/// a link or a macro: only the blocks Kvasir knows, with every character as text.
/// </summary>
public sealed class MarkdownXhtmlTests
{
    private const string Attempt = "0123456789abcdef0123456789abcdef";

    [Fact]
    public void The_common_blocks_become_their_elements()
    {
        var markdown = """
            # Design
            Two lines of
            one paragraph.

            ## Steps
            1. Pick up
            2. Pay **€7** with `card`

            - One
            - Two
              goes on

            > A quote

            | Field | Type |
            |---|---|
            | days | int \| null |

            ```
            if (a < b) { }
            ```

            ---
            """;

        var xhtml = MarkdownXhtml.ToXhtml(markdown);

        xhtml.ShouldBe(
            "<h1>Design</h1><p>Two lines of one paragraph.</p><h2>Steps</h2>"
            + "<ol><li>Pick up</li><li>Pay <strong>€7</strong> with <code>card</code></li></ol>"
            + "<ul><li>One</li><li>Two goes on</li></ul>"
            + "<blockquote><p>A quote</p></blockquote>"
            + "<table><tbody><tr><th>Field</th><th>Type</th></tr><tr><td>days</td><td>int | null</td></tr></tbody></table>"
            + "<pre>if (a &lt; b) { }</pre><hr />");
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<ac:structured-macro ac:name=\"html\"><ac:plain-text-body>x</ac:plain-text-body></ac:structured-macro>")]
    [InlineData("[a link](https://example.com) and <a href=\"https://example.com\">one</a>")]
    [InlineData("&amp; &#x3C;b&#x3E; ]]> <![CDATA[x]]>")]
    public void Markup_in_the_text_stays_text(string hostile)
    {
        var xhtml = MarkdownXhtml.ToXhtml($"# {hostile}\n\n{hostile}\n\n- {hostile}\n\n```\n{hostile}\n```");

        var root = XElement.Parse($"<root>{xhtml}</root>");
        root.Elements().Select(e => e.Name.LocalName).ShouldBe(["h1", "p", "ul", "pre"]);
        root.Descendants().Select(e => e.Name.LocalName).ShouldBeSubsetOf(["h1", "p", "ul", "li", "pre"]);
        root.Element("p")!.Value.ShouldBe(hostile);
        root.Element("pre")!.Value.ShouldBe(hostile);
    }

    [Fact]
    public void Characters_XML_cannot_hold_are_left_out_and_emoji_kept()
    {
        var xhtml = MarkdownXhtml.ToXhtml("a\u0001b 😀 c\uD800d");

        xhtml.ShouldBe("<p>ab 😀 cd</p>");
    }

    [Fact]
    public void An_unclosed_fence_holds_the_rest_as_code()
    {
        MarkdownXhtml.ToXhtml("text\n```\n# not a heading").ShouldBe("<p>text</p><pre># not a heading</pre>");
    }

    [Fact]
    public void The_design_page_says_whose_text_it_is_and_carries_its_marker()
    {
        var session = TestData.NewSession("Longer pickup");
        var design = new ReturnedDesign { Name = "pickup <v2>.md", Text = "# Design\n\nFree.", AddedAt = DateTimeOffset.UnixEpoch };

        var body = ConfluenceDesignPage.Render(ConfirmedBrief.From(session), design, Attempt, "Dana <Requester>", new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero), "abcd");

        body.ShouldStartWith("<ac:structured-macro ac:name=\"info\"><ac:rich-text-body><p>This is the developers' design for the feature “Longer pickup”.");
        body.ShouldContain("Nobody checked it in Kvasir, and it is not part of the brief");
        body.ShouldContain("Dana &lt;Requester&gt; put it here from Kvasir on 2026-12-10, from the file “pickup &lt;v2&gt;.md”.");
        body.ShouldContain($"<sub>{ConfluenceDesignPage.Marker(Attempt)} abcd</sub>");
        body.ShouldEndWith("<h1>Design</h1><p>Free.</p>");
        ConfluenceDesignPage.IsDesignPage(body).ShouldBeTrue();
        ConfluenceDesignPage.Carries(body, Attempt).ShouldBeTrue();
        ConfluenceDesignPage.IsDesignPage(ConfluencePageRenderer.Render(ConfirmedBrief.From(session), Attempt)).ShouldBeFalse();
        ConfluenceDesignPage.Title(ConfirmedBrief.From(session)).ShouldBe("Longer pickup: the developers' design");
    }

    [Fact]
    public void An_Icelandic_brief_gets_an_Icelandic_note()
    {
        var session = TestData.NewSession("Lengri afhending");
        session.Language = "is";
        var design = new ReturnedDesign { Name = "d.md", Text = "x", AddedAt = DateTimeOffset.UnixEpoch };

        var body = ConfluenceDesignPage.Render(ConfirmedBrief.From(session), design, Attempt, "Dana", DateTimeOffset.UnixEpoch, "abcd");

        body.ShouldContain("Þetta er hönnun forritaranna fyrir eiginleikann „Lengri afhending“.");
        ConfluenceDesignPage.Title(ConfirmedBrief.From(session)).ShouldBe("Lengri afhending: hönnun forritaranna");
    }
}
