using Bunit;
using FakeItEasy;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>The help page explains Kvasir on its own, and adds a tool only for someone who connected it.</summary>
public sealed class HowItWorksTests : ComponentTestBase
{
    private IRenderedComponent<HowItWorks> Render(KvasirMode mode = KvasirMode.Local)
    {
        H.UseModules(Context.Services);
        Context.Services.AddSingleton(new KvasirRuntime(mode));
        return Context.Render<HowItWorks>();
    }

    [Theory]
    [InlineData(KvasirMode.Local)]
    [InlineData(KvasirMode.Hosted)]
    public void With_no_tool_connected_the_page_names_no_tool_but_the_page_it_offers_to_share_to(KvasirMode mode)
    {
        var cut = Render(mode);

        var text = cut.Find("article.help").TextContent;
        text.ShouldContain("As files: the brief as Markdown files that you can read in Kvasir, copy or download:");
        text.ShouldContain("To send the brief to another tool, connect that tool in Settings.");
        var choice = cut.FindAll(".help-choice").ShouldHaveSingleItem().TextContent.Trim();
        choice.ShouldStartWith("As a Confluence page: Kvasir creates a page from the brief");
        choice.ShouldEndWith("If it isn't connected yet, Kvasir asks for what it needs right there.");
        cut.FindAll(".help-place").ShouldBeEmpty();
        cut.FindAll(".help-import").ShouldBeEmpty();
        ShouldNameNoTool(text.Replace(cut.Find(".help-choice").TextContent, "", StringComparison.Ordinal), "How it works");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public void A_connected_tool_is_explained_where_it_shows_up()
    {
        H.ConnectAha().ConnectConfluence();

        var cut = Render();

        cut.WaitForAssertion(() => cut.FindAll(".help-place").Count.ShouldBe(1), TimeSpan.FromSeconds(10));
        cut.Find(".help-place").TextContent.Trim().ShouldStartWith("To Aha: Kvasir fills the fields of an Aha feature from your brief.");
        cut.Find(".help-choice").TextContent.Trim().ShouldStartWith("As a Confluence page:", Case.Sensitive, "a way to share the brief is a choice, not a place to also send to");
        string.Join(" ", cut.Find(".help-import").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ShouldContain("paste a link to a feature in Aha");
        cut.Find("article.help").TextContent.ShouldNotContain("To send the brief to another tool, connect that tool");
        A.CallTo(H.Aha).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Fact]
    public void Aha_without_a_key_is_explained_as_a_place_to_export_to_but_not_as_an_import()
    {
        H.ConnectAha(withKey: false);

        var cut = Render();

        cut.WaitForAssertion(() => cut.FindAll(".help-place").Count.ShouldBe(1), TimeSpan.FromSeconds(10));
        cut.FindAll(".help-import").ShouldBeEmpty();
    }
}
