using Kvasir.TestSupport;
using Kvasir.Web.Hosting;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// The language of the screens is the person's choice, kept in their browser. The request that
/// sets it takes a language Kvasir knows and goes back only to a page of Kvasir's own.
/// </summary>
public sealed class ScreenLanguageTests : IDisposable
{
    private readonly KvasirHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/settings", "/settings")]
    [InlineData("/features/late-parcels?tab=files", "/features/late-parcels?tab=files")]
    [InlineData("/", "/")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("//example.com/", "/")]
    [InlineData("/\\example.com/", "/")]
    [InlineData("https://example.com/", "/")]
    [InlineData("settings", "/")]
    [InlineData("/settings\r\nSet-Cookie: x=1", "/")]
    public void A_language_choice_goes_back_only_to_a_page_of_Kvasirs_own(string? back, string expected) =>
        ScreenLanguage.Back(back).ShouldBe(expected);

    [Fact]
    public void A_language_link_carries_the_page_to_go_back_to_as_a_value()
    {
        ScreenLanguage.Link("is", "/features/late-parcels?tab=files").ShouldBe("/language/is?back=%2Ffeatures%2Flate-parcels%3Ftab%3Dfiles");
        ScreenLanguage.Link("is", "https://example.com/").ShouldBe("/language/is?back=%2F");
    }

    [Theory]
    [InlineData("is", "is")]
    [InlineData("en", null)]
    [InlineData(null, null)]
    [InlineData("de", null)]
    public async Task A_new_feature_keeps_the_language_chosen_for_its_brief(string? chosen, string? kept)
    {
        var session = await _h.Starter.CreateAsync("Seinir pakkar", null, chosen, Ct);

        session.Language.ShouldBe(kept);
        (await _h.StoredAsync(session.Slug)).Language.ShouldBe(kept);
    }
}
