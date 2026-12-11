using FakeItEasy;
using Kvasir.Integrations;
using Kvasir.Integrations.Web;
using Kvasir.Web.Modules;
using Kvasir.Web.Services;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// How what a user gave to pick up a feature is read: by the connected tool whose link it is, as a
/// public web page, or as text. A link to a tool that isn't connected is not read at all.
/// </summary>
public sealed class FeaturePickUpTests
{
    private const string ToolLink = "https://tool.example.com/items/1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IWebPageClient _pages = A.Fake<IWebPageClient>();

    /// <summary>A tool whose site is tool.example.com, which reads <paramref name="recognised"/>.</summary>
    private static IIdeaImport Reader(string recognised = ToolLink, string id = "tool", string name = "Some Tool")
    {
        var reader = A.Fake<IIdeaImport>();
        A.CallTo(() => reader.Id).Returns(id);
        A.CallTo(() => reader.Name).Returns(name);
        A.CallTo(() => reader.Recognises(A<string>._)).ReturnsLazily((string s) => s == recognised);
        A.CallTo(() => reader.IsOnSite(A<string>._)).ReturnsLazily((string s) => s.StartsWith("https://tool.example.com/", StringComparison.Ordinal));
        A.CallTo(() => reader.ReadAsync(A<string>._, A<CancellationToken>._))
            .ReturnsLazily((string s, CancellationToken _) => s == recognised
                ? new IdeaRead(new ImportedIdea("From the tool", "X-1 from a tool", [new ImportedText("Name", "X-1", "From the tool")]), null)
                : IdeaRead.Failed("The tool's own words: that isn't an item."));
        return reader;
    }

    private WebPageImport Web() => new(_pages);

    private static HashSet<string> On(params string[] ids) => new(ids, StringComparer.Ordinal);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    public async Task Nothing_pasted_is_a_problem(string? input) =>
        (await FeaturePickUp.ReadAsync(input, [], On(), Ct)).Problem.ShouldBe("Paste a link to the feature, or its text.");

    [Fact]
    public async Task A_link_a_connected_tool_recognises_is_read_by_that_tool()
    {
        var reader = Reader();

        var read = await FeaturePickUp.ReadAsync($"  {ToolLink} ", [reader, Web()], On("tool", "web"), Ct);

        read.Idea.ShouldNotBeNull().What.ShouldBe("X-1 from a tool");
        A.CallTo(() => reader.ReadAsync(ToolLink, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(_pages).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_link_to_a_tool_that_is_not_connected_says_how_to_connect_it_and_reads_nothing()
    {
        var reader = Reader();

        var read = await FeaturePickUp.ReadAsync(ToolLink, [reader, Web()], On("web"), Ct);

        read.Idea.ShouldBeNull();
        read.Problem.ShouldBe("That is a link to Some Tool. Connect Some Tool in Settings to read it, or paste the feature's text.");
        A.CallTo(() => reader.ReadAsync(A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
        A.CallTo(_pages).MustNotHaveHappened();
    }

    [Fact]
    public async Task Another_link_on_a_connected_tools_site_gets_the_tools_own_answer_and_is_never_read_as_a_web_page()
    {
        var reader = Reader();

        var read = await FeaturePickUp.ReadAsync("https://tool.example.com/settings", [reader, Web()], On("tool", "web"), Ct);

        read.Problem.ShouldBe("The tool's own words: that isn't an item.");
        A.CallTo(_pages).MustNotHaveHappened();
    }

    [Fact]
    public async Task Any_other_https_link_is_read_as_a_public_web_page()
    {
        A.CallTo(() => _pages.ReadAsync(new Uri("https://example.org/ideas/lockers"), A<int>._, A<CancellationToken>._))
            .Returns(new WebPage("Parcel lockers", "Recipients forget their parcels.", false));

        var read = await FeaturePickUp.ReadAsync("https://example.org/ideas/lockers#top", [Reader(), Web()], On("web"), Ct);

        var idea = read.Idea.ShouldNotBeNull();
        idea.Title.ShouldBe("Parcel lockers");
        idea.Link.ShouldBe("https://example.org/ideas/lockers");
        idea.Texts.ShouldHaveSingleItem().Text.ShouldBe("Recipients forget their parcels.");
        A.CallTo(() => _pages.ReadAsync(A<Uri>._, A<int>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Theory]
    [InlineData("http://example.org/ideas", "Kvasir reads links that start with https://")]
    [InlineData("https://localhost/ideas", "Kvasir only reads public web pages")]
    [InlineData("https://10.0.0.5/ideas", "Kvasir only reads public web pages")]
    public async Task A_web_link_Kvasir_will_not_read_says_why_and_nothing_is_sent(string link, string start)
    {
        var read = await FeaturePickUp.ReadAsync(link, [Web()], On("web"), Ct);

        read.Idea.ShouldBeNull();
        read.Problem.ShouldNotBeNull().ShouldStartWith(start);
        A.CallTo(_pages).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_page_that_cannot_be_read_says_why()
    {
        A.CallTo(() => _pages.ReadAsync(A<Uri>._, A<int>._, A<CancellationToken>._)).Throws(new IntegrationException(IntegrationFailure.Timeout, "That page took too long to answer."));

        var read = await FeaturePickUp.ReadAsync("https://example.org/ideas", [Web()], On("web"), Ct);

        read.Problem.ShouldBe("That page took too long to answer.");
    }

    [Theory]
    [InlineData("https://tracker.example.com/items/42")]
    [InlineData("http://tracker.example.com/items/42")]
    [InlineData("www.tracker.example.com/items/42")]
    public async Task With_web_pages_switched_off_a_link_no_tool_reads_is_refused_and_not_taken_as_text(string link)
    {
        var reader = Reader();

        var read = await FeaturePickUp.ReadAsync(link, [reader], On("tool"), Ct);

        read.Idea.ShouldBeNull();
        read.Problem.ShouldBe(FeaturePickUp.UnknownLink);
        A.CallTo(() => reader.ReadAsync(A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task Text_with_a_link_in_it_is_text_and_nothing_reads_anything()
    {
        var reader = Reader();

        var read = await FeaturePickUp.ReadAsync($"Reminder texts\nSee {ToolLink} for the old notes.", [reader, Web()], On("tool", "web"), Ct);

        var idea = read.Idea.ShouldNotBeNull();
        idea.Title.ShouldBe("Reminder texts");
        idea.Link.ShouldBeNull("a link inside pasted text is never taken as the feature's link");
        idea.Texts.ShouldHaveSingleItem().Text!.ShouldContain($"See {ToolLink}");
        A.CallTo(() => reader.ReadAsync(A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
        A.CallTo(_pages).MustNotHaveHappened();
    }

    [Fact]
    public async Task One_line_that_is_no_link_is_text_even_when_no_tool_is_connected()
    {
        var read = await FeaturePickUp.ReadAsync("Parcel reminders", [Reader(), Web()], On("web"), Ct);

        read.Idea.ShouldNotBeNull().Title.ShouldBe("Parcel reminders");
        A.CallTo(_pages).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("APP-123")]
    [InlineData("Reminder texts\nSee https://tool.example.com/items/1")]
    public void What_is_given_as_text_is_taken_as_text_and_nothing_is_read(string input)
    {
        var read = FeaturePickUp.ReadText(input);

        read.Idea.ShouldNotBeNull().Texts.ShouldHaveSingleItem().Text.ShouldBe(input);
        A.CallTo(_pages).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(ToolLink)]
    [InlineData("www.example.org/ideas")]
    public void A_lone_link_given_as_text_is_sent_to_the_link_field(string input) =>
        FeaturePickUp.ReadText(input).Problem.ShouldBe(FeaturePickUp.LinkAsText);

    [Theory]
    [InlineData("https://acme.example.com/features/Ændring", "acme.example.com")]
    [InlineData("HTTPS://Acme.Example.com/x", "acme.example.com")]
    [InlineData("Parcel reminders", null)]
    [InlineData("acme.example.com/x", null)]
    public void The_host_of_a_link_is_found_whatever_its_path_holds(string input, string? host) =>
        IdeaLinks.HostOf(input).ShouldBe(host);

    [Theory]
    [InlineData("## Reminder texts for parcels\nBody.", "Reminder texts for parcels")]
    [InlineData("**Reminder** texts", "Reminder** texts")]
    [InlineData("One line only", "One line only")]
    public void The_title_is_the_first_line_without_heading_marks(string text, string title) =>
        FeaturePickUp.Pasted(text).Title.ShouldBe(title);

    [Fact]
    public void A_long_first_line_is_cut_at_a_word_and_a_long_text_at_the_limit()
    {
        var idea = FeaturePickUp.Pasted(string.Join(' ', Enumerable.Repeat("word", 40)) + "\n" + new string('x', FeaturePickUp.MaxPastedChars));

        idea.Title.Length.ShouldBeLessThanOrEqualTo(81);
        idea.Title.ShouldEndWith("word…");
        idea.Texts.ShouldHaveSingleItem().Text!.Length.ShouldBe(FeaturePickUp.MaxPastedChars);
    }
}
