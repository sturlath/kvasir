using AngleSharp.Dom;
using Bunit;
using Kvasir.Core.Model;
using Kvasir.Web.Modules;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Text.RegularExpressions;

namespace Kvasir.Web.Tests.Components;

/// <summary>A bUnit context over the same wiring the service tests use.</summary>
public abstract class ComponentTestBase : IDisposable
{
    protected ComponentTestBase()
    {
        Context.JSInterop.Mode = JSRuntimeMode.Loose;
        Context.Services.AddSingleton(H.Content);
        Context.Services.AddSingleton(TestBuild);
    }

    /// <summary>What About shows in a test: a made-up build, with nowhere to link to.</summary>
    internal static readonly Kvasir.Web.Hosting.AppInfo TestBuild = new("9.8.7", "abc1234", null);

    internal KvasirHarness H { get; } = new();

    protected BunitContext Context { get; } = new();

    protected static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    /// <summary>Creates a feature and opens it, as the feature page does.</summary>
    protected async Task<FeatureWorkspace> OpenAsync(Action<FeatureSession>? setup = null)
    {
        var feature = await H.NewFeatureAsync(setup: setup);
        var workspace = H.NewWorkspace();
        (await workspace.LoadAsync(feature.Slug)).ShouldBeTrue();
        return workspace;
    }

    /// <summary>
    /// Fails when the text names a tool: any word of any module in the catalog. This is what someone
    /// who connected no tool must never see outside Settings.
    /// </summary>
    protected static void ShouldNameNoTool(string text, string where)
    {
        foreach (var module in ModuleCatalog.All)
        {
            foreach (var word in module.Words)
            {
                var match = Regex.Match(text, word, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
                match.Success.ShouldBeFalse($"{where} names {module.Name}: “…{Around(text, match)}…”");
            }
        }
    }

    private static string Around(string text, Match match)
    {
        if (!match.Success)
        {
            return "";
        }

        var start = Math.Max(0, match.Index - 40);
        return text[start..Math.Min(text.Length, match.Index + match.Length + 40)];
    }

    protected static List<string> ButtonTexts(IElement element) => [.. element.QuerySelectorAll("button").Select(b => b.TextContent.Trim())];

    protected static IElement Button<TComponent>(IRenderedComponent<TComponent> cut, string text)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    /// <summary>Waits until the context step has read the user's sources, then presses one of its buttons.</summary>
    protected static async Task NewContextButtonAsync<TComponent>(IRenderedComponent<TComponent> cut, string text)
        where TComponent : Microsoft.AspNetCore.Components.IComponent
    {
        cut.WaitForAssertion(() => Button(cut, text).HasAttribute("disabled").ShouldBeFalse(), TimeSpan.FromSeconds(10));
        await ClickAsync(Button(cut, text));
    }

    /// <summary>Creates the feature with the context the step has ticked.</summary>
    protected static Task CreateFeatureAsync<TComponent>(IRenderedComponent<TComponent> cut)
        where TComponent : Microsoft.AspNetCore.Components.IComponent => NewContextButtonAsync(cut, "Create feature");

    /// <summary>A button in the row of one brief file in the Files tab.</summary>
    protected static IElement FileButton<TComponent>(IRenderedComponent<TComponent> cut, string fileName, string text)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        FileRow(cut, fileName).QuerySelectorAll("button").Single(b => b.TextContent.Trim() == text);

    protected static IElement FileRow<TComponent>(IRenderedComponent<TComponent> cut, string fileName)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        cut.FindAll("li.brief-file").Single(li => li.QuerySelector("code")?.TextContent == fileName);

    protected static Task ClickAsync(IElement element) => element.ClickAsync(new MouseEventArgs());

    /// <summary>
    /// Clicks what <paramref name="find"/> finds, finding it again when the page drew itself anew
    /// between the find and the click (a status read in the background, for example).
    /// </summary>
    protected static async Task ClickFreshAsync(Func<IElement> find)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ClickAsync(find());
                return;
            }
            catch (Bunit.Rendering.UnknownEventHandlerIdException) when (attempt < 5)
            {
                // The element was drawn again; find the new one.
            }
        }
    }

    /// <summary>The id of the files in the Export step's choice of how to share the brief.</summary>
    protected const string FilesPlace = DownloadDestination.DestinationId;

    /// <summary>
    /// Chooses how to share the brief in the Export step, by the place's id. Waits until the step has
    /// looked up what the user has. With files the only way there is no choice, and they are shown.
    /// </summary>
    protected static async Task ShareAsAsync<TComponent>(IRenderedComponent<TComponent> cut, string place)
        where TComponent : Microsoft.AspNetCore.Components.IComponent
    {
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Looking at what you have connected"), TimeSpan.FromSeconds(10));
        var radios = cut.FindAll("input[name=share-as]");
        if (radios.Count == 0 && place == FilesPlace)
        {
            return;
        }

        await radios.Single(r => r.GetAttribute("value") == place).ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });
    }

    /// <summary>
    /// Opens "or open a brief someone shared" on the Features page and says it came as a file. With no
    /// tool that offers another way, there is nothing to choose.
    /// </summary>
    protected static async Task OpenSharedFileAsync<TComponent>(IRenderedComponent<TComponent> cut)
        where TComponent : Microsoft.AspNetCore.Components.IComponent
    {
        await ClickAsync(Button(cut, "or open a brief someone shared"));
        if (cut.FindAll("input[name=received-as]").FirstOrDefault(r => r.GetAttribute("value") == "file") is { } file)
        {
            await file.ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });
        }
    }

    /// <summary>Shows the files in the Export step: chooses them when there is a choice. See <see cref="ShareAsAsync"/>.</summary>
    protected static void ShowFiles<TComponent>(IRenderedComponent<TComponent> cut)
        where TComponent : Microsoft.AspNetCore.Components.IComponent
    {
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Looking at what you have connected"), TimeSpan.FromSeconds(10));
        cut.FindAll("input[name=share-as]").FirstOrDefault(r => r.GetAttribute("value") == FilesPlace)?.Change(true);
    }

    /// <summary>How the Export step shares the brief now, or null while none is chosen.</summary>
    protected static string? SharedAs<TComponent>(IRenderedComponent<TComponent> cut)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        cut.FindAll("input[name=share-as]").SingleOrDefault(r => r.HasAttribute("checked"))?.GetAttribute("value");

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            Context.Dispose();
            H.Dispose();
        }
    }
}
