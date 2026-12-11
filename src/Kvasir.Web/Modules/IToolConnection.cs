using Kvasir.Core.Settings;
using Microsoft.AspNetCore.Components;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules;

/// <summary>A credential, or the reason there isn't one, in words for the user.</summary>
public sealed record Connection<T>(T? Credential, string? Problem)
    where T : class;

/// <param name="Connected">The user has given what the tool needs to be used.</param>
/// <param name="Note">Something the user should know about the connection, or null.</param>
/// <param name="Label">
/// What the row says instead of "Connected" or "Not connected", for a tool there is nothing to
/// connect to; null for the usual words.
/// </param>
public sealed record ConnectionStatus(bool Connected, string? Note = null, string? Label = null);

/// <summary>
/// A tool's row under Connections in Settings. Before a tool is connected, that row is the only
/// place in Kvasir that names it.
/// </summary>
public interface IToolConnection
{
    string Id { get; }

    string Name { get; }

    /// <summary>One sentence: what connecting the tool lets Kvasir do.</summary>
    string Summary { get; }

    /// <summary>The component that asks for what the tool needs. It derives from <see cref="ConnectionPanelBase"/>.</summary>
    Type Panel { get; }

    /// <summary>The button that opens the panel while the tool is not connected.</summary>
    string OpenLabel => T["Connect"];

    /// <summary>
    /// Reads the user's settings and the secret kept in their browser. Sends nothing to the tool.
    /// Because it reads from the browser, it can only be called once a page is on screen.
    /// </summary>
    Task<ConnectionStatus> StatusAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The base of a tool's panel in Settings. The panel edits the page's one settings object and
/// saves it itself, so what it saves never undoes a change made elsewhere on the page.
/// </summary>
public abstract class ConnectionPanelBase : ComponentBase
{
    /// <summary>The settings object the Settings page holds.</summary>
    [Parameter, EditorRequired]
    public KvasirSettings Settings { get; set; } = default!;

    /// <summary>Raised after the panel connected or disconnected the tool.</summary>
    [Parameter]
    public EventCallback Changed { get; set; }

    /// <summary>
    /// Raised only when the panel's own check reached the tool and it answered: what was saved
    /// works. A module that offers a <see cref="ShareChoice"/> raises it, so the place the user
    /// connected it from moves on only then, and a failed check keeps the panel and its message.
    /// </summary>
    [Parameter]
    public EventCallback Checked { get; set; }
}
