using System.Globalization;
using Bunit;
using Bunit.TestDoubles;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.Core.Settings;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Hosting;
using Kvasir.Web.Tests.Support;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>The first-start setup, and the Features page sending a first-time user to it.</summary>
public sealed class WelcomeTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly IModelProviderFactory _providers = A.Fake<IModelProviderFactory>();

    /// <summary>A user who has never started Kvasir: no settings yet, kept as a file keeps them.</summary>
    private void FirstStart()
    {
        H.Settings.Current = new KvasirSettings();
        H.Settings.HandsOutCopies = true;
    }

    private void Wire(KvasirMode mode = KvasirMode.Local, Microsoft.Extensions.Configuration.IConfiguration? modules = null)
    {
        H.UseModules(Context.Services, modules);
        Context.Services.AddSingleton(_providers);
        Context.Services.AddSingleton(new KvasirRuntime(mode));
    }

    private IRenderedComponent<Welcome> Render(KvasirMode mode = KvasirMode.Local, int? step = null)
    {
        Wire(mode);
        if (step is { } at)
        {
            Nav.NavigateTo($"/welcome?step={at}");
        }

        var cut = Context.Render<Welcome>();
        cut.WaitForAssertion(() => cut.FindAll("#welcome-step").ShouldHaveSingleItem(), Patience);
        return cut;
    }

    private BunitNavigationManager Nav => (BunitNavigationManager)Context.Services.GetRequiredService<NavigationManager>();

    private static string StepTitle(IRenderedComponent<Welcome> cut) => cut.Find("section h2").TextContent;

    private static Task NextAsync(IRenderedComponent<Welcome> cut) => ClickAsync(cut.Find("#welcome-next"));

    private static Task BackAsync(IRenderedComponent<Welcome> cut) => ClickAsync(cut.Find("#welcome-back"));

    [Fact]
    public void A_first_start_on_the_features_page_goes_to_the_setup()
    {
        FirstStart();
        Wire();

        Context.Render<Board>();

        Nav.Uri.ShouldEndWith("/welcome");
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(null, ProviderKind.ClaudeCode)]
    public void Someone_who_went_through_it_or_chose_an_AI_before_it_existed_sees_their_features(bool? welcomed, ProviderKind? provider)
    {
        H.Settings.Current = new KvasirSettings { Welcomed = welcomed, Provider = provider };
        Wire();

        var cut = Context.Render<Board>();

        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Loading…"), Patience);
        Nav.Uri.ShouldNotContain("welcome");
    }

    [Fact]
    public void A_hosted_user_is_set_up_once_even_though_the_AI_is_not_theirs_to_choose()
    {
        H.Settings.Current = new KvasirSettings { Provider = ProviderKind.Foundry };
        Wire(KvasirMode.Hosted);

        Context.Render<Board>();

        Nav.Uri.ShouldEndWith("/welcome");
    }

    [Fact]
    public async Task On_this_computer_it_asks_language_look_AI_folder_and_tools()
    {
        FirstStart();
        var cut = Render();

        var titles = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            cut.Find("#welcome-step").TextContent.ShouldBe($"Step {i + 1} of 5");
            titles.Add(StepTitle(cut));
            if (i < 4)
            {
                await NextAsync(cut);
            }
        }

        titles.ShouldBe([
            "Which language should Kvasir's screens use?",
            "Light or dark?",
            "Which AI should ask the questions?",
            "Where should your work be kept?",
            "Do you use any of these tools?",
        ]);
        ButtonTexts(cut.Find(".welcome-actions")).ShouldBe(["Back", "Done", "No tools, just files"]);
    }

    [Fact]
    public async Task A_hosted_user_is_asked_no_AI_and_no_folder()
    {
        FirstStart();
        var cut = Render(KvasirMode.Hosted);

        cut.Find("#welcome-step").TextContent.ShouldBe("Step 1 of 3");
        await NextAsync(cut);
        StepTitle(cut).ShouldBe("Light or dark?");
        await NextAsync(cut);
        StepTitle(cut).ShouldBe("Do you use any of these tools?");
        cut.FindAll(".provider-card").ShouldBeEmpty();
    }

    [Fact]
    public async Task Choosing_a_language_opens_the_setup_again_at_the_next_step()
    {
        FirstStart();
        var cut = Render();

        cut.Find("[aria-current=true]").TextContent.ShouldBe("English");
        await ClickAsync(cut.FindAll(".language-choice button").ShouldHaveSingleItem());

        Nav.Uri.ShouldEndWith("/language/is?back=%2Fwelcome%3Fstep%3D2");
        Nav.History.First().Options.ForceLoad.ShouldBeTrue();
    }

    [Fact]
    public async Task It_comes_back_at_the_look_and_applies_a_choice_at_once()
    {
        FirstStart();
        var cut = Render(step: 2);

        StepTitle(cut).ShouldBe("Light or dark?");
        await cut.Find(".theme-choice input[value=dark]").ChangeAsync(new ChangeEventArgs { Value = "dark" });

        Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.theme.set").Arguments.ShouldBe(["dark"]);
    }

    [Fact]
    public async Task The_AI_is_saved_and_checked_like_in_settings()
    {
        FirstStart();
        A.CallTo(() => _providers.CheckAsync(ProviderKind.ClaudeCode, A<CancellationToken>._))
            .Returns(new ProviderStatus(ProviderKind.ClaudeCode, true, "Claude Code answered.", null));
        var cut = Render(step: 3);

        await cut.Find(".provider-card input[type=radio]").ChangeAsync(new ChangeEventArgs { Value = "on" });
        await ClickAsync(cut.Find(".provider-card .provider-check button"));

        cut.WaitForAssertion(() => cut.Find(".check-result").TextContent.ShouldContain("Works."), Patience);
        H.Settings.Current.Provider.ShouldBe(ProviderKind.ClaudeCode);
    }

    [Fact]
    public async Task What_a_step_changed_is_saved_before_moving_on_or_back()
    {
        FirstStart();
        var cut = Render(step: 4);

        cut.Find(".field input").Change(@"C:\Work\Features");
        await BackAsync(cut);

        H.Settings.Current.FeaturesFolder.ShouldBe(@"C:\Work\Features");
        H.Settings.Current.Welcomed.ShouldBeNull("going back doesn't end the setup");
        await NextAsync(cut);
        cut.Find(".field input").GetAttribute("value").ShouldBe(@"C:\Work\Features");
    }

    [Fact]
    public async Task A_save_that_fails_keeps_the_step_and_says_why()
    {
        FirstStart();
        var cut = Render(step: 4);
        H.Settings.FailNextSaveWith = new IOException("The disk is full.");

        await NextAsync(cut);

        StepTitle(cut).ShouldBe("Where should your work be kept?");
        cut.Find("[role=alert]").TextContent.ShouldContain("The disk is full.");
    }

    [Fact]
    public void Settings_that_cant_be_read_are_never_saved_over()
    {
        var store = A.Fake<IUserSettingsStore>();
        A.CallTo(() => store.LoadAsync(A<CancellationToken>._)).ThrowsAsync(new IOException("The file is locked."));
        Wire();
        Context.Services.AddSingleton(store);

        var cut = Context.Render<Welcome>();

        cut.Find("[role=alert]").TextContent.ShouldContain("The file is locked.");
        cut.FindAll("#welcome-next, #welcome-skip, #welcome-finish").ShouldBeEmpty();
        A.CallTo(() => store.SaveAsync(A<KvasirSettings>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_tools_step_opens_a_tools_own_panel_in_place_and_sends_nothing()
    {
        FirstStart();
        var cut = Render(step: 5);

        cut.WaitForAssertion(() => cut.Find("#connection-gitlab").TextContent.ShouldContain("Not connected"), Patience);
        await ClickAsync(cut.Find("#connection-gitlab .connection-head button"));

        cut.Find("#connection-gitlab").TextContent.ShouldContain("Save and check");
        A.CallTo(H.GitLab).MustNotHaveHappened();
        A.CallTo(H.GitHub).MustNotHaveHappened();
        A.CallTo(H.Confluence).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(1, "#welcome-skip")]
    [InlineData(5, "#welcome-files")]
    [InlineData(5, "#welcome-finish")]
    public async Task Skipping_or_finishing_ends_the_setup_for_good(int step, string button)
    {
        FirstStart();
        var cut = Render(step: step);

        await ClickAsync(cut.Find(button));

        H.Settings.Current.Welcomed.ShouldBe(true);
        Nav.Uri.ShouldBe(Nav.BaseUri);
    }

    [Fact]
    public void A_copy_with_every_tool_off_asks_about_no_tools()
    {
        FirstStart();
        Wire(modules: ModuleSwitchTests.EveryModuleOff());

        var cut = Context.Render<Welcome>();

        cut.Find("#welcome-step").TextContent.ShouldBe("Step 1 of 4");
        ShouldNameNoTool(cut.Markup, "The setup");
    }

    [Fact]
    public void In_Icelandic_every_text_of_the_first_step_is_Icelandic()
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("is");
        try
        {
            FirstStart();
            var cut = Render();

            StepTitle(cut).ShouldBe("Á hvaða tungumáli eiga skjámyndir Kvasis að vera?");
            cut.Find("#welcome-step").TextContent.ShouldBe("Skref 1 af 5");
            ButtonTexts(cut.Find(".welcome-actions")).ShouldBe(["Áfram", "Sleppa uppsetningu"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
