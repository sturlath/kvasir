using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>The brief as a new Confluence page, created in the user's own name on their press of the button.</summary>
public sealed class ConfluenceDestination(ConfluenceConnection connection) : IExportDestination
{
    public string Id => ConfluenceConnection.ModuleId;

    public string Name => "Confluence";

    public string TabTitle => T["To Confluence"];

    public string Intro => T["Kvasir creates a new Confluence page from your brief, in your name, and can update a page it wrote. It never changes any other page."];

    public Type Tab => typeof(ConfluenceExportTab);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => connection.HasSiteAsync(cancellationToken);

    public IReadOnlyList<ExportNeed> Needs(ConfirmedBrief brief) => ConfluenceExportNeeds.For(brief);

    public ShareChoice? Choice => new(
        ConfluenceConnection.ModuleId,
        T["As a Confluence page"],
        T["Kvasir creates a page from the brief and updates it when the brief changes. Anyone with access can read it, and someone who uses Kvasir can open the brief from it."]);

    /// <summary>A page Kvasir created for the feature, or the page the feature was picked up from.</summary>
    public bool HasOwnPlace(FeatureSession session) => OwnPage.Of(session) is not null;

    /// <summary>The newest page Kvasir created for the feature.</summary>
    public FeatureLink? Link(IReadOnlyList<PublishAttempt> succeeded)
    {
        ArgumentNullException.ThrowIfNull(succeeded);
        return succeeded.Count > 0 && SafeLinks.HttpsOrNull(succeeded[^1].PageUrl) is { } url
            ? new FeatureLink(T["Confluence page"], url)
            : null;
    }
}
