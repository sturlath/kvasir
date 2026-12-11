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

/// <summary>Where a page would be created, shown to the user before they press Create.</summary>
public sealed record PublishPlan(string Title, ConfluenceContainer Parent);

/// <summary>
/// Creates the Confluence page: always a new page, in the user's own name, and never
/// twice for one attempt. Writing to a page that exists is <see cref="ConfluencePageUpdater"/>'s.
/// <list type="bullet">
/// <item>The attempt (id, the exact page text) is saved in the session before anything is sent.</item>
/// <item>The page text carries the attempt's marker, so the page and its marker exist together.</item>
/// <item>The create request is sent once and never retried automatically.</item>
/// <item>While an attempt has no known result, the next press only looks for its page, by marker
/// or label and never by title alone, and adopts it. A new page is created only after the first
/// attempt is known to have failed, or enough time has passed for Confluence's search to have
/// shown the page.</item>
/// </list>
/// </summary>
public sealed class ConfluencePublisher(
    IConfluenceClient confluence,
    ConfluenceConnection connection,
    IUserSettingsStore settings,
    IUserContext user,
    IFeatureStore store,
    TimeProvider clock,
    ConfluencePictures pictures)
{
    internal const string OpenUpdate = "Kvasir is still checking an update it sent to this feature's page. Press “Check again and continue” under “Update the page” first.";

    /// <summary>How long a page can take to appear in Confluence's search. Before this, "not found" proves nothing.</summary>
    internal static readonly TimeSpan SearchLag = TimeSpan.FromMinutes(2);

    public static string Label(string attemptId) => $"kvasir-{attemptId}";

    /// <summary>Checks the connection and the place the page would go, without creating anything.</summary>
    public async Task<(PublishPlan? Plan, string? Problem)> PlanAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var (credential, parent, problem) = await ResolveAsync(cancellationToken).ConfigureAwait(false);
        return credential is null || parent is null
            ? (null, problem)
            : (new PublishPlan(ConfluencePageRenderer.Title(ConfirmedBrief.From(session)), parent), null);
    }

    /// <summary>
    /// True when the user's Confluence site, email and token are all there. Reads the settings and
    /// the token kept in the browser; sends nothing to Confluence.
    /// </summary>
    public async Task<bool> IsSetUpAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    /// <summary>True while a page was sent and Kvasir can't yet tell whether Confluence created it.</summary>
    public static bool HasOpenAttempt(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.PublishAttempts.Exists(a => a.IsFor(ConfluenceConnection.ModuleId) && a.State == PublishState.Started);
    }

    /// <summary>
    /// Changes where pages go. This is the user's own setting, so it applies to all their
    /// features. Returns what is wrong in plain words, or null when it was saved.
    /// It is refused while an earlier page is still being looked for: that page went to the earlier
    /// place, and the next press only finishes it.
    /// </summary>
    public async Task<string?> SetParentAsync(FeatureSession session, string? link, CancellationToken cancellationToken)
    {
        if (HasOpenAttempt(session))
        {
            return T["Kvasir is still looking for a page it sent earlier. Press the button to check again first; you can change where pages go after that."];
        }

        var cleaned = (link ?? "").Trim();
        if (!ConfluenceLinks.TryParseContentId(cleaned, out _))
        {
            return T["Kvasir can't find a page or folder in that link. Open the folder in Confluence and copy the address from the browser. You can also set it in Settings."];
        }

        try
        {
            // Loaded fresh and saved at once: the store replaces the whole settings object.
            var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
            current.Set(ConfluenceSettings.ParentKey, cleaned);
            await settings.SaveAsync(current, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The settings couldn't be saved. Say so; nothing else changed.
            return T.Format("Kvasir couldn't save where pages go: {0}", ex.Message);
        }
    }

    /// <summary>Sets where pages go and checks the new place. Creates nothing.</summary>
    public async Task<(PublishPlan? Plan, string? Problem)> SetParentAndPlanAsync(FeatureSession session, string? link, CancellationToken cancellationToken) =>
        await SetParentAsync(session, link, cancellationToken).ConfigureAwait(false) is { } problem
            ? (null, problem)
            : await PlanAsync(session, cancellationToken).ConfigureAwait(false);

    /// <summary>Creates the page, or finishes an earlier attempt whose result was unknown.</summary>
    public async Task<PublishResult> PublishAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var (credential, parent, problem) = await ResolveAsync(cancellationToken).ConfigureAwait(false);
        if (credential is null || parent is null)
        {
            return new PublishResult(null, problem);
        }

        try
        {
            if (session.PublishAttempts.LastOrDefault(a => a.IsFor(ConfluenceConnection.ModuleId) && a.State == PublishState.Started) is { } open)
            {
                if (open.IsUpdate)
                {
                    // An update is settled by reading its page, never by looking for a new one.
                    return new PublishResult(null, OpenUpdate, Pending: true);
                }

                var settled = await SettleAsync(session, open, credential, cancellationToken).ConfigureAwait(false);
                if (settled is not null)
                {
                    return settled;
                }
            }

            return await CreateAsync(session, credential, parent, cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException ex)
        {
            return new PublishResult(null, ex.Message);
        }
    }

    /// <summary>
    /// Deals with an attempt whose result is unknown. Returns the result to show, or null when the
    /// attempt is now known to have failed and a new page may be created.
    /// </summary>
    private async Task<PublishResult?> SettleAsync(
        FeatureSession session, PublishAttempt attempt, ConfluenceCredential credential, CancellationToken cancellationToken)
    {
        // The page was sent to one site. Looking for it on another would find nothing, and "nothing"
        // would wrongly allow a second page. An attempt from before sites were recorded has no site.
        if (attempt.Site is { } sentTo && !string.Equals(sentTo, credential.Site, StringComparison.OrdinalIgnoreCase))
        {
            return new PublishResult(null,
                T.Format("Kvasir is still looking for a page it sent to the Confluence site “{0}”, and you are now connected to “{1}”. Connect to “{0}” again in Settings and press the button, so Kvasir can find that page first.", sentTo, credential.Site), Pending: true);
        }

        // If Confluence already told this tab which page it created (and only saving that failed), look
        // at that page first: it needs no search, so it works at once.
        var candidates = new List<string>();
        if (attempt.PageId is { } known)
        {
            candidates.Add(known);
        }

        var cql = $"type = page and (label = \"{Label(attempt.Id)}\" or text ~ \"{ConfluencePageRenderer.Marker(attempt.Id)}\")";
        var found = await confluence.SearchAsync(credential, cql, 5, cancellationToken).ConfigureAwait(false);
        candidates.AddRange(found.Select(hit => hit.Id).Where(id => id != attempt.PageId).ToList());

        // A candidate only counts when the page really carries this attempt's marker.
        foreach (var candidate in candidates)
        {
            var page = await confluence.GetPageAsync(credential, candidate, cancellationToken).ConfigureAwait(false);
            if (page?.StorageBody?.Contains(ConfluencePageRenderer.Marker(attempt.Id), StringComparison.Ordinal) != true)
            {
                continue;
            }

            attempt.Title = page.Title;
            if (await RecordPageAsync(session, attempt, page, cancellationToken).ConfigureAwait(false) is { } notSaved)
            {
                return notSaved;
            }

            await LabelAsync(credential, attempt, cancellationToken).ConfigureAwait(false);

            // The page starts with the brief; its history and Kvasir's data come after it.
            var changed = !attempt.Body.StartsWith(ConfluencePageRenderer.Render(ConfirmedBrief.From(session), attempt.Id), StringComparison.Ordinal);
            return new PublishResult(attempt.PageUrl, changed
                ? T["Kvasir found the page it created earlier and kept it. The brief has changed since, so the page holds the earlier text."]
                : null, HoldsEarlierText: changed);
        }

        if (clock.GetUtcNow() - attempt.StartedAt < SearchLag)
        {
            return new PublishResult(null,
                T["Kvasir sent the page to Confluence but got no clear answer, and Confluence's search doesn't show it yet. Wait a minute and press the button again. Kvasir won't create a second page meanwhile."], Pending: true);
        }

        attempt.State = PublishState.Failed;
        attempt.Error = "Confluence never showed the page.";
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        return null;
    }

    private async Task<PublishResult> CreateAsync(
        FeatureSession session, ConfluenceCredential credential, ConfluenceContainer parent, CancellationToken cancellationToken)
    {
        var brief = ConfirmedBrief.From(session);
        var now = clock.GetUtcNow();
        var attemptId = Guid.NewGuid().ToString("N");

        // The page carries the brief as data too, so Kvasir can pick it up and update it later.
        var by = await ConfluencePageData.NameAsync(settings, user, cancellationToken).ConfigureAwait(false);
        var data = SentBrief.From(brief, new SendStamp(by, now, session.Id, session.Revision));
        data.PageVersion = 1;
        data.Updates = BriefChanges.History(null, data, now, by);
        if (!KvasirFile.TryWriteBlock(data, out var block, out var tooLarge))
        {
            return new PublishResult(null, tooLarge);
        }

        var attempt = new PublishAttempt
        {
            Id = attemptId,
            Destination = ConfluenceConnection.ModuleId,
            Site = credential.Site,
            BriefRevision = session.Revision,
            Title = ConfluencePageRenderer.Title(brief),
            ParentId = parent.Id,
            SpaceId = parent.SpaceId,
            Body = ConfluencePageRenderer.Render(brief, attemptId, data.Updates, block),
            StartedAt = now,
        };

        // Saved before anything is sent: if the tab closes mid-call, the next press knows to look first.
        session.PublishAttempts.Add(attempt);
        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);

        ConfluencePage page;
        try
        {
            page = await SendAsync(credential, attempt, cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException ex) when (ex.OutcomeUnknown)
        {
            return new PublishResult(null,
                T["Kvasir sent the page to Confluence but got no clear answer. Wait a minute and press the button again: Kvasir will look for the page first and won't create a second one."], Pending: true);
        }
        catch (IntegrationException ex)
        {
            attempt.State = PublishState.Failed;
            attempt.Error = ex.Message;
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return new PublishResult(null, ex.Message);
        }

        if (await RecordPageAsync(session, attempt, page, cancellationToken).ConfigureAwait(false) is { } notSaved)
        {
            return notSaved;
        }

        await LabelAsync(credential, attempt, cancellationToken).ConfigureAwait(false);

        // The page exists now, so its pictures can be attached to it. A picture that does not land
        // leaves the page as it is: the tab says which is missing.
        var missing = await pictures.SendAsync(session, credential, page.Id, cancellationToken).ConfigureAwait(false);
        if (session.Extra(ConfluencePictures.SentName) is not null)
        {
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        }

        return new PublishResult(attempt.PageUrl, missing);
    }

    /// <summary>
    /// Records that the attempt's page exists, and saves that. Returns null when it was saved. If
    /// the save fails, what is in memory must not say more than what is stored: the attempt goes
    /// back to "result unknown", so the next press finds this page again instead of creating a
    /// second one. The page id is kept in memory for that.
    /// </summary>
    private async Task<PublishResult?> RecordPageAsync(
        FeatureSession session, PublishAttempt attempt, ConfluencePage page, CancellationToken cancellationToken)
    {
        var stageBefore = session.Stage;
        attempt.State = PublishState.Succeeded;
        attempt.PageId = page.Id;
        attempt.PageUrl = page.Url.ToString();
        attempt.PageVersion = page.Version;
        session.Stage = Stage.Ready;
        try
        {
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return null;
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
                T.Format("The page is in Confluence, but Kvasir couldn't save that ({0}). Press the button again: Kvasir will find the page and won't create a second one.", ex.Message), Pending: true);
        }
    }

    /// <summary>
    /// Sends the create request once. If Confluence refuses it because the title is taken, which is a
    /// definite "no page was created", it is sent once more with the date and time added to the title.
    /// </summary>
    private async Task<ConfluencePage> SendAsync(ConfluenceCredential credential, PublishAttempt attempt, CancellationToken cancellationToken)
    {
        try
        {
            return await confluence.CreatePageAsync(credential, attempt.SpaceId, attempt.ParentId, attempt.Title, attempt.Body, cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException ex) when (ex.Failure == IntegrationFailure.Conflict && !ex.OutcomeUnknown)
        {
            attempt.Title = $"{attempt.Title} ({clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)})";
            return await confluence.CreatePageAsync(credential, attempt.SpaceId, attempt.ParentId, attempt.Title, attempt.Body, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The label is a second way to find the page later. The page exists either way, so a failure here is not an error.</summary>
    private async Task LabelAsync(ConfluenceCredential credential, PublishAttempt attempt, CancellationToken cancellationToken)
    {
        if (attempt.PageId is null)
        {
            return;
        }

        try
        {
            await confluence.AddLabelAsync(credential, attempt.PageId, Label(attempt.Id), cancellationToken).ConfigureAwait(false);
        }
        catch (IntegrationException)
        {
            // The marker in the page text still identifies it.
        }
    }

    private async Task<(ConfluenceCredential? Credential, ConfluenceContainer? Parent, string? Problem)> ResolveAsync(CancellationToken cancellationToken)
    {
        var found = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (found.Credential is not { } credential)
        {
            return (null, null, found.Problem);
        }

        var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!ConfluenceLinks.TryParseContentId(ConfluenceSettings.Parent(current), out var parentId))
        {
            return (null, null, T["Kvasir doesn't know where pages go. Open Settings and paste the link to the page or folder that new pages go under."]);
        }

        try
        {
            var parent = await confluence.GetContainerAsync(credential, parentId, cancellationToken).ConfigureAwait(false);
            return parent is null
                ? (null, null, T["The link for where pages go, in Settings, doesn't open a page or folder you can see in Confluence."])
                : (credential, parent, null);
        }
        catch (IntegrationException ex)
        {
            return (null, null, ex.Message);
        }
    }
}
