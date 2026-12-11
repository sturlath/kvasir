using System.Globalization;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// The page a feature has in Confluence: the one it created or last updated, or the one it was
/// picked up from. <see cref="Version"/> is the page's version when this feature last wrote or
/// read it.
/// </summary>
public sealed record OwnPage(string Site, string PageId, int? Version, string? Url, string? Title)
{
    public const string IdName = "confluencePageId";
    public const string SiteName = "confluencePageSite";
    public const string VersionName = "confluencePageVersion";
    public const string UrlName = "confluencePageUrl";
    public const string TitleName = "confluencePageTitle";

    /// <summary>The feature's page, or null when it has none. A page Kvasir wrote counts before the one the feature was picked up from.</summary>
    public static OwnPage? Of(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var attempt = session.PublishAttempts.LastOrDefault(a => a.IsFor(ConfluenceConnection.ModuleId) && a.State == PublishState.Succeeded && a.PageId is not null);
        if (attempt is not null)
        {
            // An attempt from before sites were recorded names no site, and its page holds no data to update.
            return attempt.Site is { } site ? new OwnPage(site, attempt.PageId!, attempt.PageVersion, attempt.PageUrl, attempt.Title) : null;
        }

        return session.Extra(IdName) is { Length: > 0 } id && session.Extra(SiteName) is { Length: > 0 } pickedUpOn
            ? new OwnPage(
                pickedUpOn,
                id,
                int.TryParse(session.Extra(VersionName), NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : null,
                session.Extra(UrlName),
                session.Extra(TitleName))
            : null;
    }

    /// <summary>What is kept with a feature that is picked up from a page, so the feature can update that page later.</summary>
    public static IReadOnlyDictionary<string, string> Keep(string site, ConfluencePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [IdName] = page.Id,
            [SiteName] = site,
            [VersionName] = page.Version.ToString(CultureInfo.InvariantCulture),
            [UrlName] = page.Url.ToString(),
            [TitleName] = page.Title,
        };
    }
}

/// <summary>What Kvasir found when it read the feature's page, before anything is written.</summary>
/// <param name="Page">The page.</param>
/// <param name="Problem">Why the page can't be updated, or null.</param>
/// <param name="Elsewhere">Set when the page changed since this feature last wrote or read it: an update would write over that.</param>
/// <param name="NothingToWrite">True when the page already holds this brief.</param>
/// <param name="Changes">What an update would write, one line a change.</param>
public sealed record PageLook(OwnPage Page, string? Problem, string? Elsewhere, bool NothingToWrite, IReadOnlyList<string> Changes);

/// <summary>What goes on a page beside the brief: who wrote it, and the data Kvasir reads back.</summary>
public static class ConfluencePageData
{
    /// <summary>The name in the page's history when the user gave none.</summary>
    public const string NoName = "A Kvasir user";

    /// <summary>The user's name as they typed it for what they send, or the name they are signed in with.</summary>
    public static async Task<string> NameAsync(IUserSettingsStore settings, IUserContext user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(user);
        var name = (await settings.LoadAsync(cancellationToken).ConfigureAwait(false)).YourName;
        if (string.IsNullOrWhiteSpace(name))
        {
            try
            {
                name = (await user.GetAsync(cancellationToken).ConfigureAwait(false)).DisplayName;
            }
            catch (InvalidOperationException)
            {
                name = null;
            }
        }

        return string.IsNullOrWhiteSpace(name) ? NoName : SentBrief.OneLine(name);
    }
}

/// <summary>
/// Writes the brief again to a page Kvasir wrote before, and adds a row to the page's history.
/// <list type="bullet">
/// <item>Only on the user's own press, and one request a press, never retried.</item>
/// <item>The page is read first. Kvasir writes only to a page that holds its own data, and it
/// refuses a page that changed since this feature last wrote or read it, unless the user pressed
/// Replace after reading why.</item>
/// <item>The attempt is saved before the request. When the answer is unknown, the next press only
/// reads the page: its data tells whether the update landed.</item>
/// </list>
/// </summary>
public sealed class ConfluencePageUpdater(
    IConfluenceClient confluence,
    ConfluenceConnection connection,
    IUserSettingsStore settings,
    IUserContext user,
    IFeatureStore store,
    TimeProvider clock,
    ConfluencePictures pictures)
{
    internal const string Gone = "The page is gone from Confluence, or you can no longer open it. You can create another page.";
    internal const string NotCurrent = "The page is in the bin or is a draft, so Kvasir doesn't write to it. Restore it in Confluence, or create another page.";
    internal const string NoData = "The page no longer holds Kvasir's data, so Kvasir can't tell what is on it and won't overwrite it. You can create another page.";
    internal const string DamagedData = "Kvasir's data on the page was changed or damaged, so Kvasir can't tell what is on it and won't overwrite it. You can create another page.";
    internal const string NothingChanged = "Nothing has changed since the page was written, so Kvasir sent nothing.";
    internal const string EditedNote = "The page was changed in Confluence after Kvasir wrote it. Those changes are not in Kvasir's data, so replacing the page loses them.";
    internal const string ForkedNote = "The page was updated from another Kvasir feature after this one last read it. Replacing the page writes this feature's brief over that update.";
    internal const string OpenCreate = "Kvasir is still looking for a page it sent earlier. Press “Check again and continue” first.";

    /// <summary>Reads the feature's page and says what an update would do. Sends nothing but the read. Null when the feature has no page.</summary>
    public async Task<PageLook?> LookAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (OwnPage.Of(session) is not { } own)
        {
            return null;
        }

        var (found, problem) = await FindAsync(session, own, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return new PageLook(own, problem, null, false, []);
        }

        var changes = BriefChanges.Between(found.OnPage, found.Now, byKey: !found.Forked);
        return new PageLook(
            own with { Title = found.Page.Title, Url = found.Page.Url.ToString() },
            null,
            found.Elsewhere,
            BriefChanges.Same(found.OnPage, found.Now),
            [.. changes.Select(c => ConfluencePageRenderer.ChangeText(new SentChange { Kind = c.Kind, Part = c.Part, Text = c.Text, Before = c.Before }, Kvasir.Web.Text.Ui.Screen))]);
    }

    /// <summary>
    /// Updates the page. With <paramref name="replace"/> the user has read that the page changed
    /// elsewhere and pressed Replace; without it such a page is refused.
    /// </summary>
    public async Task<PublishResult> UpdateAsync(FeatureSession session, bool replace, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        try
        {
            if (session.PublishAttempts.LastOrDefault(a => a.IsFor(ConfluenceConnection.ModuleId) && a.State == PublishState.Started) is { } open)
            {
                if (!open.IsUpdate)
                {
                    return new PublishResult(null, OpenCreate, Pending: true);
                }

                if (await SettleAsync(session, open, cancellationToken).ConfigureAwait(false) is { } settled)
                {
                    return settled;
                }
            }

            if (OwnPage.Of(session) is not { } own)
            {
                return new PublishResult(null, T["This feature has no page of its own yet. Create one first."]);
            }

            var (found, problem) = await FindAsync(session, own, cancellationToken).ConfigureAwait(false);
            if (found is null)
            {
                return new PublishResult(null, problem);
            }

            if (found.Elsewhere is { } elsewhere && !replace)
            {
                return new PublishResult(null, T.Format("{0} Nothing was written. Look at the page, then press “Replace the page” if this feature's brief should go there.", T.Message(elsewhere)));
            }

            if (found.Elsewhere is null && BriefChanges.Same(found.OnPage, found.Now))
            {
                return new PublishResult(found.Page.Url.ToString(), NothingChanged);
            }

            // The pictures first, so the page never shows one that is not there. They are saved with
            // the attempt. A picture that does not land does not stop the update.
            var missing = await pictures.SendAsync(session, found.Credential, found.Page.Id, cancellationToken).ConfigureAwait(false);
            var result = await SendAsync(session, found, cancellationToken).ConfigureAwait(false);
            return result.Succeeded && missing is not null ? result with { Problem = missing } : result;
        }
        catch (IntegrationException ex)
        {
            return new PublishResult(null, ex.Message);
        }
    }

    private sealed record Found(ConfluenceCredential Credential, ConfluencePage Page, SentBrief OnPage, SentBrief Now, string By, bool Forked, string? Elsewhere);

    private async Task<(Found? Found, string? Problem)> FindAsync(FeatureSession session, OwnPage own, CancellationToken cancellationToken)
    {
        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return (null, connected.Problem ?? T["Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token."]);
        }

        // An id means a different page on every site, so the page is only read and written on the site it is on.
        if (!string.Equals(own.Site, credential.Site, StringComparison.OrdinalIgnoreCase))
        {
            return (null, T.Format("This feature's page is on the Confluence site “{0}”, and you are now connected to “{1}”. Connect to “{0}” again in Settings to update it.", own.Site, credential.Site));
        }

        ConfluencePage? page;
        try
        {
            page = await confluence.GetPageAsync(credential, own.PageId, cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException ex)
        {
            return (null, ex.Message);
        }

        if (page is null)
        {
            return (null, Gone);
        }

        if (!page.IsCurrent)
        {
            return (null, NotCurrent);
        }

        var read = KvasirFile.TryReadBlock(page.StorageBody);
        if (read.Brief is not { } onPage)
        {
            return (null, read.NoBlock ? NoData : DamagedData);
        }

        var by = await ConfluencePageData.NameAsync(settings, user, cancellationToken).ConfigureAwait(false);
        var now = SentBrief.From(ConfirmedBrief.From(session), new SendStamp(by, clock.GetUtcNow(), session.Id, session.Revision));

        // Two different things can have happened to the page. Someone changed it in Confluence: its
        // version is then above the one its data says. Or another feature updated it: its data is
        // then not what this feature last wrote or read.
        var edited = onPage.PageVersion != page.Version;
        var forked = onPage.PageVersion != own.Version;
        return (new Found(credential, page, onPage, now, by, forked, edited ? EditedNote : forked ? ForkedNote : null), null);
    }

    private async Task<PublishResult> SendAsync(FeatureSession session, Found found, CancellationToken cancellationToken)
    {
        var brief = ConfirmedBrief.From(session);
        var now = clock.GetUtcNow();
        var version = found.Page.Version + 1;
        var data = found.Now;
        data.PageVersion = version;
        data.Updates = BriefChanges.History(found.OnPage, data, now, found.By, replaced: found.Elsewhere is not null, byKey: !found.Forked);
        if (!KvasirFile.TryWriteBlock(data, out var block, out var error))
        {
            return new PublishResult(null, error);
        }

        var attemptId = Guid.NewGuid().ToString("N");
        var attempt = new PublishAttempt
        {
            Id = attemptId,
            Kind = PublishKind.Update,
            Destination = ConfluenceConnection.ModuleId,
            Site = found.Credential.Site,
            BriefRevision = session.Revision,

            // The page keeps the title and the place it has now: someone may have renamed or moved it.
            Title = found.Page.Title,
            ParentId = found.Page.ParentId ?? "",
            SpaceId = found.Page.SpaceId ?? "",
            Body = ConfluencePageRenderer.Render(brief, ConfluencePageRenderer.MarkerId(found.Page.StorageBody) ?? attemptId, data.Updates, block),
            StartedAt = now,
            PageId = found.Page.Id,
            PageVersion = version,
        };

        // Saved before anything is sent: if the tab closes mid-call, the next press knows to read the page first.
        session.PublishAttempts.Add(attempt);
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);

        ConfluencePage page;
        try
        {
            page = await confluence.UpdatePageAsync(
                found.Credential, found.Page.Id, attempt.Title, attempt.Body, version, "Kvasir: " + ConfluencePageRenderer.Counts(data.Updates[0]), cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException ex) when (ex.OutcomeUnknown)
        {
            return new PublishResult(null,
                T["Kvasir sent the update to Confluence but got no clear answer. Wait a minute and press the button again: Kvasir will read the page first and won't write it twice."], Pending: true);
        }
        catch (IntegrationException ex)
        {
            attempt.State = PublishState.Failed;
            attempt.Error = ex.Message;
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return new PublishResult(null, ex.Failure == IntegrationFailure.Conflict
                ? T["The page changed while Kvasir was writing, so nothing was written. Open this tab again to see what changed."]
                : ex.Message);
        }

        return await RecordAsync(session, attempt, page, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Deals with an update whose result is unknown, by reading the page and nothing else. Returns
    /// the result to show, or null when the update is known not to be on the page, so the press goes on.
    /// </summary>
    private async Task<PublishResult?> SettleAsync(FeatureSession session, PublishAttempt attempt, CancellationToken cancellationToken)
    {
        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return new PublishResult(null, connected.Problem ?? T["Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token."], Pending: true);
        }

        if (attempt.Site is { } sentTo && !string.Equals(sentTo, credential.Site, StringComparison.OrdinalIgnoreCase))
        {
            return new PublishResult(null,
                T.Format("Kvasir is still checking an update it sent to the Confluence site “{0}”, and you are now connected to “{1}”. Connect to “{0}” again in Settings and press the button.", sentTo, credential.Site), Pending: true);
        }

        var page = attempt.PageId is { } id ? await confluence.GetPageAsync(credential, id, cancellationToken).ConfigureAwait(false) : null;
        var sent = KvasirFile.TryReadBlock(attempt.Body);
        if (page is not null && sent.Ok && string.Equals(KvasirFile.TryReadBlock(page.StorageBody).Checksum, sent.Checksum, StringComparison.Ordinal))
        {
            // The data this attempt sent is on the page: the update landed.
            return await RecordAsync(session, attempt, page, cancellationToken).ConfigureAwait(false);
        }

        attempt.State = PublishState.Failed;
        attempt.Error = page is null ? "The page was gone." : "The update is not on the page.";
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        return page is null ? new PublishResult(null, Gone) : null;
    }

    /// <summary>
    /// Records that the update is on the page, and saves that. If the save fails, the attempt goes
    /// back to "result unknown", so the next press reads the page and finds the update there.
    /// </summary>
    private async Task<PublishResult> RecordAsync(FeatureSession session, PublishAttempt attempt, ConfluencePage page, CancellationToken cancellationToken)
    {
        var stageBefore = session.Stage;
        attempt.State = PublishState.Succeeded;
        attempt.PageUrl = page.Url.ToString();
        session.Stage = Stage.Ready;
        try
        {
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return new PublishResult(attempt.PageUrl);
        }
        catch (Exception ex)
        {
            attempt.State = PublishState.Started;
            session.Stage = stageBefore;
            if (ex is OperationCanceledException)
            {
                throw;
            }

            return new PublishResult(null,
                T.Format("The page is updated, but Kvasir couldn't save that ({0}). Press the button again: Kvasir will read the page and won't write it twice.", ex.Message), Pending: true);
        }
    }
}
