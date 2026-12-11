namespace Kvasir.Web.Modules;

/// <summary>
/// A way to share a whole brief that is offered next to files, by name, also before its tool is
/// connected: in the Export step (how the requester wants to share it) and on the Features page
/// (how a brief someone shared reached them). Choosing it before the tool is connected shows that
/// tool's own connect panel in place. A module that is switched off registers nothing, so it offers
/// no choice.
/// </summary>
/// <param name="ConnectionId">The <see cref="IToolConnection.Id"/> whose panel connects the tool.</param>
/// <param name="Label">What the choice is called, such as "As a page in the tool".</param>
/// <param name="Blurb">One or two sentences on what the choice does.</param>
public sealed record ShareChoice(string ConnectionId, string Label, string Blurb);
