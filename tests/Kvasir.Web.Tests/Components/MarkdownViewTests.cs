using Bunit;
using Kvasir.Core.Publish;
using Kvasir.Web.Components.Shared;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

public sealed class MarkdownViewTests : ComponentTestBase
{
    [Fact]
    public void Named_values_are_shown_as_text_even_when_they_look_like_markup()
    {
        var document = new MarkdownDocument().Fields(new MarkdownField("Author", "<b>Quality</b> **manager**"));

        var cut = Context.Render<MarkdownView>(p => p.Add(x => x.Document, document));

        var item = cut.Find("ul.md-fields li");
        item.QuerySelector("strong")!.TextContent.ShouldBe("Author:");
        item.TextContent.ShouldBe("Author: <b>Quality</b> **manager**");
        item.QuerySelectorAll("b").ShouldBeEmpty();
    }
}
