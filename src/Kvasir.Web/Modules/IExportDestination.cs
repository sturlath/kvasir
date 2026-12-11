using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules;

/// <summary>
/// A place the finished brief can go: a tab in the Export step. Everything it shows or sends is
/// built from a <see cref="ConfirmedBrief"/>, and nothing is sent except on the user's own press
/// of a button.
/// </summary>
public interface IExportDestination
{
    string Id { get; }

    string Name { get; }

    string TabTitle { get; }

    /// <summary>One or two sentences shown at the top of the tab: what this place gets, and how.</summary>
    string Intro { get; }

    /// <summary>The component shown in the tab. It derives from <see cref="ExportTabBase"/>.</summary>
    Type Tab { get; }

    /// <summary>
    /// True when the user can use this place. A tool's destination is available once the tool is
    /// connected. Reads settings and, when needed, the browser; sends nothing.
    /// </summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The places this destination has for text, and which part of the brief fills each. The Export
    /// step shows the empty ones and offers to ask about them; a destination never asks itself.
    /// </summary>
    IReadOnlyList<ExportNeed> Needs(ConfirmedBrief brief);

    /// <summary>
    /// A link to what this destination created, for the other destinations to show, or null.
    /// </summary>
    /// <param name="succeeded">This destination's own attempts that created something, oldest first.</param>
    FeatureLink? Link(IReadOnlyList<PublishAttempt> succeeded);

    /// <summary>
    /// Set when this place is one of the ways to share the whole brief, offered next to files
    /// whether or not its tool is connected yet. Null for a place that shows only once its tool is
    /// connected.
    /// </summary>
    ShareChoice? Choice => null;

    /// <summary>
    /// True when the feature already has something of its own in this place, such as a page it
    /// created or was picked up from. The Export step then opens on this place.
    /// </summary>
    bool HasOwnPlace(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.PublishAttempts.Exists(a => a.IsFor(Id) && a.State == PublishState.Succeeded);
    }
}

/// <summary>The base of a destination's tab.</summary>
public abstract class ExportTabBase : ComponentBase
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Parameter, EditorRequired]
    public IOpenFeature Feature { get; set; } = default!;

    /// <summary>Links to what the other destinations created.</summary>
    [Parameter]
    public IReadOnlyList<FeatureLink> Links { get; set; } = [];

    /// <summary>What to tell the user about the last copy or download, for a moment; null otherwise.</summary>
    protected string? Notice { get; private set; }

    protected Task CopyAsync(string text) => ClipboardAsync("kvasir.copyText", null, text);

    /// <summary>Copies text, and runs <paramref name="copied"/> only when the browser allowed it.</summary>
    protected Task CopyAsync(string text, Func<Task> copied) => ClipboardAsync("kvasir.copyText", copied, text);

    /// <summary>Copies rich text, with plain text for places that don't take it.</summary>
    protected Task CopyRichAsync(string html, string text) => ClipboardAsync("kvasir.copyHtml", null, html, text);

    /// <summary>Downloads the text as a file. False when the tab closed before it could.</summary>
    protected Task<bool> DownloadAsync(string fileName, string text) => DownloadAsync(fileName, text, "text/markdown");

    /// <summary>Downloads the text as a file of the given type. False when the tab closed before it could.</summary>
    protected async Task<bool> DownloadAsync(string fileName, string text, string type)
    {
        try
        {
            await JS.InvokeVoidAsync("kvasir.download", fileName, text, type);
            return true;
        }
        catch (JSDisconnectedException)
        {
            // The tab closed.
            return false;
        }
    }

    private async Task ClipboardAsync(string function, Func<Task>? copied, params object[] args)
    {
        try
        {
            await JS.InvokeVoidAsync(function, args);
            Notice = T["Copied."];
        }
        catch (JSException)
        {
            Notice = T["Your browser didn't allow copying. Select the text and copy it by hand."];
            copied = null;
        }
        catch (JSDisconnectedException)
        {
            return;
        }

        if (copied is not null)
        {
            await copied();
        }

        StateHasChanged();
        await Task.Delay(TimeSpan.FromSeconds(2));
        Notice = null;
    }
}
