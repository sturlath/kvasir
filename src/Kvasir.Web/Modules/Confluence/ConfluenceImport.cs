using Kvasir.Core.Publish;
using Kvasir.Core.Sharing;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// Reads an existing Confluence page, by a link to it, to start a Kvasir feature from. What it read
/// is handed over as text to cite, never as brief lines. The one exception is a page Kvasir wrote:
/// its data is offered like a Kvasir file, for the user to take as it is or go through again. It reads only from the site the user
/// connected, with their own token, and never requests the link that was pasted.
/// </summary>
public sealed class ConfluenceImport(IConfluenceClient confluence, ConfluenceConnection connection) : IIdeaImport
{
    public string Id => ConfluenceConnection.ModuleId;

    public string Name => "Confluence";

    /// <summary>Reading needs the site, the email and a readable token.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    /// <summary>A link to a page on a Confluence site. A bare number is not taken for a page id here: it is more likely text.</summary>
    public bool Recognises(string input) => ConfluenceLinks.TryParse(input, out var link) && link.Site is not null;

    public bool IsOnSite(string input) => IdeaLinks.IsOnSuffix(input, ConfluenceSite.Suffix);

    public ShareChoice? Choice => new(
        ConfluenceConnection.ModuleId,
        T["As a Confluence page"],
        T["Paste the link to a page Kvasir wrote. Kvasir reads the brief from the page's own data."]);

    public async Task<IdeaRead> ReadAsync(string input, CancellationToken cancellationToken)
    {
        if (!ConfluenceLinks.TryParse(input, out var link) || link.Site is null)
        {
            return IdeaRead.Failed(T["That doesn't look like a link to a page. Open the page in Confluence and copy the link from the address bar."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return IdeaRead.Failed(connected.Problem ?? T["Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token."]);
        }

        // An id means a different page on every site, so a page is only read from the site the user connected.
        if (link.Site != credential.Site)
        {
            return IdeaRead.Failed(ConfluenceContextProvider.OtherSite(link.Site, credential.Site));
        }

        try
        {
            if (await confluence.GetPageAsync(credential, link.Id, cancellationToken).ConfigureAwait(false) is not { } page)
            {
                return IdeaRead.Failed(T["Confluence has no page there that you can open."]);
            }

            // The developers' design is never read back: it would reach the interviewer as text.
            if (ConfluenceDesignPage.IsDesignPage(page.StorageBody))
            {
                return IdeaRead.Failed(T.Message(DesignPage));
            }

            // A page Kvasir wrote holds the brief as data. Data that is there but can't be read is
            // refused: the page may hold a developer's part, and Kvasir can no longer tell where.
            var data = KvasirFile.TryReadBlock(page.StorageBody);
            return data.Ok ? new IdeaRead(null, null) { Offer = ToOffer(page, credential.Site, data.Brief!, data.Checksum!) }
                : data.NoBlock ? new IdeaRead(ToIdea(page), null)
                : IdeaRead.Failed(T.Message(DamagedData));
        }
        catch (IntegrationException ex)
        {
            return IdeaRead.Failed(ex.Message);
        }
    }

    internal const string DesignPage = "This page holds a developers' design that Kvasir put in Confluence. Kvasir doesn't start a feature from it. Paste the link to the feature's own page, the one above it.";

    internal const string DamagedData = "This page was written with Kvasir, but Kvasir's data on it was changed or damaged, so Kvasir can't read the brief from it. Ask whoever wrote it to update the page from Kvasir, or paste the text you need in the field below.";

    internal const string EditedNote = "This page was changed in Confluence after Kvasir wrote it. Kvasir reads its own data, not the changed text, so the brief can only be gone through again.";
    internal const string EditedWithText = " The page as it reads now comes along as text Kvasir may cite. Nothing in it counts until you accept a line.";
    internal const string EditedWithPlan = " The page holds a developer's part, so none of the changed text is taken along.";
    internal const string EditedNoText = " Kvasir can't tell the brief from its own parts on the page any more, so none of the changed text is taken along.";

    /// <summary>
    /// The brief on a page Kvasir wrote, as an offer. When someone changed the page in Confluence,
    /// its version is above the one its data says: the data then no longer says everything the
    /// page does, so the brief can only be gone through again, with the page's text as material.
    /// That text is never taken from a page with a developer's part, so no word of a plan can
    /// reach the interviewer, and never from below the page's history.
    /// </summary>
    public static ReceivedOffer ToOffer(ConfluencePage page, string site, SentBrief brief, string checksum)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(brief);
        var title = string.IsNullOrWhiteSpace(page.Title) ? $"Confluence page {page.Id}" : page.Title.Trim();
        var what = $"the page “{title}” from Confluence";
        var keep = OwnPage.Keep(site, page);
        if (brief.PageVersion == page.Version)
        {
            return new ReceivedOffer(brief, checksum, what, keep);
        }

        if (brief.HasPlan)
        {
            return new ReceivedOffer(brief, checksum, what, keep, OnlyReview: true, Note: T.Message(EditedNote) + T.Message(EditedWithPlan));
        }

        return ConfluencePageRenderer.AboveUpdates(page.StorageBody) is { } above
            ? new ReceivedOffer(brief, checksum, what, keep, OnlyReview: true, Note: T.Message(EditedNote) + T.Message(EditedWithText),
                Texts: [new ImportedText("The page as it reads now", $"Confluence page {title}", HtmlText.ToPlainText(above))])
            : new ReceivedOffer(brief, checksum, what, keep, OnlyReview: true, Note: T.Message(EditedNote) + T.Message(EditedNoText));
    }

    /// <summary>
    /// What Kvasir starts the feature from: the page's title and its text. Of a page Kvasir wrote
    /// that holds no data, only the brief is taken: never the developer's part or the history.
    /// </summary>
    public static ImportedIdea ToIdea(ConfluencePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var title = string.IsNullOrWhiteSpace(page.Title) ? $"Confluence page {page.Id}" : page.Title.Trim();
        var origin = $"Confluence page {title}";
        return new ImportedIdea(
            title,
            $"the page “{title}” from Confluence",
            [new ImportedText("Page", origin, HtmlText.ToPlainText(ConfluencePageRenderer.BriefPart(page.StorageBody) ?? page.StorageBody))],
            page.Url.ToString());
    }
}
