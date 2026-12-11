using System.Globalization;
using System.Text.Json;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// The page Kvasir made for the developers' design, kept with the feature as one value of this
/// module. <see cref="Version"/> is the page's version when the feature last wrote or read it, and
/// <see cref="Sent"/> says which design it holds.
/// </summary>
public sealed class DesignPageRecord
{
    public const string Name = "confluenceDesignPage";

    public required string AttemptId { get; init; }

    public required string Site { get; init; }

    /// <summary>True while a create or an update was sent and Kvasir can't yet tell whether it landed.</summary>
    public bool Open { get; set; }

    /// <summary>True when the open send is an update of the page, not its creation.</summary>
    public bool IsUpdate { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public string? PageId { get; set; }

    public string? PageUrl { get; set; }

    public string? Title { get; set; }

    public int? Version { get; set; }

    /// <summary>The fingerprint of the design the page holds.</summary>
    public string? Sent { get; set; }

    /// <summary>The fingerprint of the design an open send carries. The page shows it, so a read tells whether it landed.</summary>
    public string? Sending { get; set; }

    /// <summary>
    /// The version the page has once the open send lands. A page found later at a higher version
    /// was changed by someone after that, so it is replaced only on Replace.
    /// </summary>
    public int? Expected { get; set; }

    public static DesignPageRecord? Of(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Extra(Name) is not { Length: > 0 } json)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<DesignPageRecord>(json, SessionJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void SaveTo(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.SetExtra(Name, JsonSerializer.Serialize(this, SessionJson.Options));
    }

    public static void RemoveFrom(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.More?.Remove(Name);
    }
}

/// <summary>What Kvasir found when it read the design page, before anything is written.</summary>
/// <param name="Problem">Why nothing can be sent now, or null.</param>
/// <param name="Page">The design page Kvasir made, when it is there.</param>
/// <param name="Action">What the button does: create the page, update it, replace it, or check an open send. None when there is nothing to do.</param>
/// <param name="Note">What to tell the user beside the button, or null.</param>
public sealed record DesignPageLook(string? Problem, Uri? Page, string? PageTitle, DesignPageAction Action, string? Note);

public enum DesignPageAction
{
    None,
    Create,
    Update,
    Replace,
    Check,
}

/// <summary>
/// Puts the developers' design on a page of its own under the feature's page, on the user's own
/// press, and updates that page when the design changes. Like the brief's page:
/// <list type="bullet">
/// <item>What is sent is saved first. Each press sends one request, never retried. While a send
/// has no known result, the next press only reads, and the page's marker and fingerprint tell.</item>
/// <item>Kvasir writes only to the design page it made, and only while nobody changed it since,
/// unless the user pressed Replace after reading why. It never writes to the brief's page here.</item>
/// <item>The page opens with a note that the developers wrote it, nobody checked it in Kvasir, and
/// it is not part of the brief.</item>
/// </list>
/// </summary>
public sealed class ConfluenceDesignPublisher(
    IConfluenceClient confluence,
    ConfluenceConnection connection,
    IUserSettingsStore settings,
    IUserContext user,
    IFeatureStore store,
    TimeProvider clock)
{
    /// <summary>The id the last send is kept under, beside the brief page's own.</summary>
    public const string SendId = "confluence-design";

    internal const string NoBriefPage = "The design goes on a page under the feature's own Confluence page. Create the brief's page first, under “How do you want to share the brief?”.";
    internal const string OtherSite = "The feature's page is on another Confluence site than the one you are connected to now. Connect to that site again to put the design under it.";
    internal const string BriefPageGone = "Kvasir can't open the feature's own page in Confluence any more, so it has nowhere to put the design. Create the brief's page again first.";
    internal const string Gone = "The design page is gone from Confluence, or you can't open it any more. You can create it again.";
    internal const string NotOurs = "The design page no longer holds Kvasir's mark, so Kvasir won't write to it. You can create a new one.";
    internal const string Edited = "Someone changed the design page in Confluence after Kvasir wrote it. Replacing it loses those changes.";
    internal const string StillOpen = "Kvasir sent the design page and doesn't know yet whether it landed. Press the button to check: Kvasir looks for it first and won't make a second one.";
    internal const string NotFoundYet = "Confluence's search doesn't show the design page yet. Wait a minute and press the button again. Kvasir won't make a second page meanwhile.";
    internal const string NeverFound = "Kvasir can't find the design page it sent earlier, so it most likely didn't land. Look under the feature's page in Confluence. If it isn't there, press the button again to put the design there.";
    internal const string NothingChanged = "The page already holds this design, so Kvasir sent nothing.";

    /// <summary>Reads what is there and says what a press would do. Sends nothing but reads.</summary>
    public async Task<DesignPageLook> LookAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        try
        {
            var (where, problem) = await WhereAsync(session, cancellationToken).ConfigureAwait(false);
            if (where is null)
            {
                return new DesignPageLook(problem, null, null, DesignPageAction.None, null);
            }

            var record = DesignPageRecord.Of(session);
            if (record is null)
            {
                return new DesignPageLook(null, null, null, DesignPageAction.Create, null);
            }

            if (record.Open)
            {
                return new DesignPageLook(null, Url(record.PageUrl), record.Title, DesignPageAction.Check, StillOpen);
            }

            var (page, state) = await ReadOwnAsync(where.Credential, record, cancellationToken).ConfigureAwait(false);
            return state switch
            {
                PageState.Gone => new DesignPageLook(null, null, null, DesignPageAction.Create, Gone),
                PageState.NotOurs => new DesignPageLook(null, page!.Url, page.Title, DesignPageAction.Create, NotOurs),
                PageState.Edited => new DesignPageLook(null, page!.Url, page.Title, DesignPageAction.Replace, Edited),
                _ when record.Sent == ConfluenceDesignPage.Fingerprint(where.Design) => new DesignPageLook(null, page!.Url, page.Title, DesignPageAction.None, null),
                _ => new DesignPageLook(null, page!.Url, page.Title, DesignPageAction.Update, T["The design changed since Kvasir put it on the page."]),
            };
        }
        catch (IntegrationException ex)
        {
            return new DesignPageLook(ex.Message, null, null, DesignPageAction.None, null);
        }
    }

    /// <summary>
    /// Creates the design page, updates it, or settles a send whose result was unknown. Only ever
    /// called from the user's own press. With <paramref name="replace"/> the user read that the page
    /// was changed in Confluence and pressed Replace.
    /// </summary>
    public async Task<PublishResult> PublishAsync(FeatureSession session, bool replace, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        try
        {
            var (where, problem) = await WhereAsync(session, cancellationToken).ConfigureAwait(false);
            if (where is null)
            {
                return new PublishResult(null, problem);
            }

            var record = DesignPageRecord.Of(session);
            if (record is { Open: true })
            {
                var settled = await SettleAsync(session, where, record, cancellationToken).ConfigureAwait(false);
                if (settled is not null)
                {
                    return settled;
                }

                record = DesignPageRecord.Of(session);
            }

            if (record is null)
            {
                return await CreateAsync(session, where, cancellationToken).ConfigureAwait(false);
            }

            var (page, state) = await ReadOwnAsync(where.Credential, record, cancellationToken).ConfigureAwait(false);
            switch (state)
            {
                case PageState.Gone or PageState.NotOurs:
                    return await CreateAsync(session, where, cancellationToken).ConfigureAwait(false);
                case PageState.Edited when !replace:
                    return new PublishResult(null, T.Format("{0} Nothing was written. Look at the page, then press “Replace the design page” if the design from Kvasir should go there.", T.Message(Edited)));
            }

            var fingerprint = ConfluenceDesignPage.Fingerprint(where.Design);
            if (state == PageState.Ours && record.Sent == fingerprint)
            {
                return new PublishResult(page!.Url.ToString(), NothingChanged);
            }

            return await UpdateAsync(session, where, record, page!, cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException ex)
        {
            return new PublishResult(null, ex.Message);
        }
    }

    private sealed record Where(ConfluenceCredential Credential, ReturnedDesign Design, ConfluencePage BriefPage);

    private enum PageState
    {
        Ours,
        Edited,
        NotOurs,
        Gone,
    }

    /// <summary>The design, the connection and the brief's page the design page goes under.</summary>
    private async Task<(Where? Where, string? Problem)> WhereAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        if (session.Design is not { } design)
        {
            return (null, T["There is no design to put on a page. Add the developers' design first."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return (null, connected.Problem ?? T["Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token."]);
        }

        if (OwnPage.Of(session) is not { } own)
        {
            return (null, NoBriefPage);
        }

        if (!string.Equals(own.Site, credential.Site, StringComparison.OrdinalIgnoreCase))
        {
            return (null, OtherSite);
        }

        var briefPage = await confluence.GetPageAsync(credential, own.PageId, cancellationToken).ConfigureAwait(false);
        return briefPage is { IsCurrent: true, SpaceId: { } }
            ? (new Where(credential, design, briefPage), null)
            : (null, BriefPageGone);
    }

    /// <summary>Reads the design page this feature made, and says whether Kvasir may write to it.</summary>
    private async Task<(ConfluencePage? Page, PageState State)> ReadOwnAsync(
        ConfluenceCredential credential, DesignPageRecord record, CancellationToken cancellationToken)
    {
        if (record.PageId is null || !string.Equals(record.Site, credential.Site, StringComparison.OrdinalIgnoreCase))
        {
            return (null, PageState.Gone);
        }

        var page = await confluence.GetPageAsync(credential, record.PageId, cancellationToken).ConfigureAwait(false);
        if (page is null || !page.IsCurrent)
        {
            return (page, PageState.Gone);
        }

        if (!ConfluenceDesignPage.Carries(page.StorageBody, record.AttemptId))
        {
            return (page, PageState.NotOurs);
        }

        return (page, page.Version == record.Version ? PageState.Ours : PageState.Edited);
    }

    private async Task<PublishResult> CreateAsync(FeatureSession session, Where where, CancellationToken cancellationToken)
    {
        var brief = ConfirmedBrief.From(session);
        var now = clock.GetUtcNow();
        var fingerprint = ConfluenceDesignPage.Fingerprint(where.Design);
        var record = new DesignPageRecord
        {
            AttemptId = Guid.NewGuid().ToString("N"),
            Site = where.Credential.Site,
            Open = true,
            StartedAt = now,
            Sending = fingerprint,
            Expected = 1,
            Title = ConfluenceDesignPage.Title(brief),
        };
        var body = await BodyAsync(brief, where.Design, record.AttemptId, fingerprint, now, cancellationToken).ConfigureAwait(false);

        // Saved before anything is sent: if the tab closes mid-call, the next press looks first.
        record.SaveTo(session);
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);

        ConfluencePage page;
        try
        {
            try
            {
                page = await confluence.CreatePageAsync(where.Credential, where.BriefPage.SpaceId!, where.BriefPage.Id, record.Title, body, cancellationToken).ConfigureAwait(false);
            }
            catch (IntegrationException ex) when (ex.Failure == IntegrationFailure.Conflict && !ex.OutcomeUnknown)
            {
                // The title is taken, so nothing was created: once more, with the date and time.
                record.Title = $"{record.Title} ({clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)})";
                record.SaveTo(session);
                await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
                page = await confluence.CreatePageAsync(where.Credential, where.BriefPage.SpaceId!, where.BriefPage.Id, record.Title, body, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (IntegrationException ex) when (ex.OutcomeUnknown)
        {
            return new PublishResult(null, StillOpen, Pending: true);
        }
        catch (IntegrationException ex)
        {
            DesignPageRecord.RemoveFrom(session);
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return new PublishResult(null, ex.Message);
        }

        await LandedAsync(session, record, page, cancellationToken).ConfigureAwait(false);
        try
        {
            await confluence.AddLabelAsync(where.Credential, page.Id, Label(record.AttemptId), cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException)
        {
            // The marker in the page's text still identifies it.
        }

        return new PublishResult(page.Url.ToString());
    }

    private async Task<PublishResult> UpdateAsync(
        FeatureSession session, Where where, DesignPageRecord record, ConfluencePage page, CancellationToken cancellationToken)
    {
        var brief = ConfirmedBrief.From(session);
        var now = clock.GetUtcNow();
        var fingerprint = ConfluenceDesignPage.Fingerprint(where.Design);
        var body = await BodyAsync(brief, where.Design, record.AttemptId, fingerprint, now, cancellationToken).ConfigureAwait(false);
        record.Open = true;
        record.IsUpdate = true;
        record.StartedAt = now;
        record.Sending = fingerprint;
        record.Expected = page.Version + 1;
        record.SaveTo(session);
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);

        ConfluencePage updated;
        try
        {
            // The page keeps its title: someone may have renamed it.
            updated = await confluence.UpdatePageAsync(where.Credential, page.Id, page.Title, body, page.Version + 1, T["Kvasir: the developers' design, as it is now"], cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException ex) when (ex.OutcomeUnknown)
        {
            return new PublishResult(null, StillOpen, Pending: true);
        }
        catch (IntegrationException ex)
        {
            record.Open = false;
            record.IsUpdate = false;
            record.Sending = null;
            record.SaveTo(session);
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return new PublishResult(null, ex.Message);
        }

        await LandedAsync(session, record, updated, cancellationToken).ConfigureAwait(false);
        return new PublishResult(updated.Url.ToString());
    }

    /// <summary>
    /// Deals with a send whose result is unknown. Returns the result to show, or null when the send
    /// is known not to have landed, so a press may send again.
    /// </summary>
    private async Task<PublishResult?> SettleAsync(FeatureSession session, Where where, DesignPageRecord record, CancellationToken cancellationToken)
    {
        if (!string.Equals(record.Site, where.Credential.Site, StringComparison.OrdinalIgnoreCase))
        {
            return new PublishResult(null, OtherSite, Pending: true);
        }

        var candidates = new List<string>();
        if (record.PageId is { } known)
        {
            candidates.Add(known);
        }

        if (!record.IsUpdate)
        {
            var cql = $"type = page and (label = \"{Label(record.AttemptId)}\" or text ~ \"{ConfluenceDesignPage.Marker(record.AttemptId)}\")";
            candidates.AddRange((await confluence.SearchAsync(where.Credential, cql, 5, cancellationToken).ConfigureAwait(false))
                .Select(hit => hit.Id).Where(id => id != record.PageId));
        }

        foreach (var candidate in candidates)
        {
            var page = await confluence.GetPageAsync(where.Credential, candidate, cancellationToken).ConfigureAwait(false);
            if (page is null || !ConfluenceDesignPage.Carries(page.StorageBody, record.AttemptId))
            {
                continue;
            }

            var holdsIt = record.Sending is { } sending && page.StorageBody!.Contains(Sum(sending), StringComparison.Ordinal);
            if (holdsIt || !record.IsUpdate)
            {
                // The page this attempt made is there: the send landed. Its version is the one it had
                // then, so a change someone made since asks for Replace before it is written over.
                var changed = !holdsIt || page.Version != record.Expected;
                if (!holdsIt)
                {
                    record.Sending = null;
                }

                await LandedAsync(session, record, page, cancellationToken, record.Expected).ConfigureAwait(false);
                return new PublishResult(page.Url.ToString(), changed
                    ? T["Kvasir found the design page it sent earlier, but someone changed it since. Kvasir writes to it again only when you press “Replace the design page”."]
                    : T["Kvasir found the design page it sent earlier. It holds the design as it was sent."]);
            }

            if (record.IsUpdate)
            {
                // The page is there but doesn't hold what was sent: the update didn't land.
                record.Open = false;
                record.IsUpdate = false;
                record.Sending = null;
                record.SaveTo(session);
                await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        if (record.IsUpdate)
        {
            // The page itself can't be read any more; what to do next is the look's to say.
            record.Open = false;
            record.IsUpdate = false;
            record.SaveTo(session);
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return null;
        }

        if (clock.GetUtcNow() - record.StartedAt < ConfluencePublisher.SearchLag)
        {
            return new PublishResult(null, NotFoundYet, Pending: true);
        }

        // Not found long after it was sent: most likely it never landed. This press only says so; the
        // user looks in Confluence and decides whether to press again.
        DesignPageRecord.RemoveFrom(session);
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        return new PublishResult(null, NeverFound);
    }

    /// <param name="version">The version the send gave the page, when the page was found later and may have changed since.</param>
    private async Task LandedAsync(FeatureSession session, DesignPageRecord record, ConfluencePage page, CancellationToken cancellationToken, int? version = null)
    {
        record.Open = false;
        record.IsUpdate = false;
        record.PageId = page.Id;
        record.PageUrl = page.Url.ToString();
        record.Title = page.Title;
        record.Version = version ?? page.Version;
        record.Sent = record.Sending;
        record.Sending = null;
        record.Expected = null;
        record.SaveTo(session);
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> BodyAsync(ConfirmedBrief brief, ReturnedDesign design, string attemptId, string fingerprint, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var by = await ConfluencePageData.NameAsync(settings, user, cancellationToken).ConfigureAwait(false);
        return ConfluenceDesignPage.Render(brief, design, attemptId, by, now, Sum(fingerprint));
    }

    /// <summary>The part of a fingerprint the page shows, enough to tell one design from another.</summary>
    private static string Sum(string fingerprint) => fingerprint[..16];

    private static string Label(string attemptId) => $"kvasir-design-{attemptId}";

    private static Uri? Url(string? url) => SafeLinks.HttpsOrNull(url) is { } safe ? new Uri(safe) : null;
}
