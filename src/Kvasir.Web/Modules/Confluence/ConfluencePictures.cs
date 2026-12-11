using System.Text;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Drawings;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// The pictures on a feature's page. Each accepted drawing is attached to the page as a file, and
/// the page shows it.
/// <list type="bullet">
/// <item>Only as part of the user's own press: creating the page, updating it, or "Attach the drawings".</item>
/// <item>One request a picture, never retried. When one fails the rest are not tried; the page
/// stands, and the tab says which drawings are missing.</item>
/// <item>A file's name holds a hash of the picture, so sending the same picture again changes
/// nothing, and a changed drawing is another file: an earlier version of the page keeps its own.</item>
/// <item>Kvasir attaches only to the feature's own page, and never reads an attachment back.</item>
/// </list>
/// </summary>
public sealed class ConfluencePictures(IConfluenceClient confluence, ConfluenceConnection connection, IFeatureStore store)
{
    /// <summary>Kept with the feature: the page, then the files known to be on it.</summary>
    internal const string SentName = "confluencePictures";

    internal const string Attached = "The drawings are on the page.";
    internal const string OpenAttempt = "Kvasir is still checking something it sent to Confluence. Press “Check again and continue” first.";

    /// <summary>The drawings the feature's page does not have yet. Reads what the feature holds; sends nothing.</summary>
    public static IReadOnlyList<(string FileName, Drawing Drawing)> Missing(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (OwnPage.Of(session) is not { } own)
        {
            return [];
        }

        var sent = Sent(session, own.PageId);
        return [.. ConfluencePageRenderer.Pictures(ConfirmedBrief.From(session)).Where(p => !sent.Contains(p.FileName))];
    }

    /// <summary>Sends the drawings the page does not have yet. Only ever called from the user's own press of "Attach the drawings".</summary>
    public async Task<PublishResult> AttachAsync(FeatureSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (OwnPage.Of(session) is not { } own)
        {
            return new PublishResult(null, T["This feature has no page of its own yet. Create one first."]);
        }

        if (ConfluencePublisher.HasOpenAttempt(session))
        {
            return new PublishResult(null, OpenAttempt, Pending: true);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return new PublishResult(null, connected.Problem ?? T["Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token."]);
        }

        if (!string.Equals(own.Site, credential.Site, StringComparison.OrdinalIgnoreCase))
        {
            return new PublishResult(null, T.Format("This feature's page is on the Confluence site “{0}”, and you are now connected to “{1}”. Connect to “{0}” again in Settings.", own.Site, credential.Site));
        }

        try
        {
            // The page is read first: a file goes only to a page that is there and still holds Kvasir's data.
            var page = await confluence.GetPageAsync(credential, own.PageId, cancellationToken).ConfigureAwait(false);
            var problem = page is null ? ConfluencePageUpdater.Gone
                : !page.IsCurrent ? ConfluencePageUpdater.NotCurrent
                : KvasirFile.TryReadBlock(page.StorageBody) is { Ok: false } read ? (read.NoBlock ? ConfluencePageUpdater.NoData : ConfluencePageUpdater.DamagedData)
                : null;
            if (problem is not null)
            {
                return new PublishResult(null, problem);
            }

            var missing = await SendAsync(session, credential, own.PageId, cancellationToken).ConfigureAwait(false);
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            return new PublishResult(page!.Url.ToString(), missing ?? Attached);
        }
        catch (IntegrationException ex)
        {
            return new PublishResult(null, ex.Message);
        }
    }

    /// <summary>
    /// Sends each picture the page does not have, one request each, and notes on the feature which
    /// are there. The caller saves the feature. Returns what to tell the user when some are still
    /// missing, or null.
    /// </summary>
    internal async Task<string?> SendAsync(FeatureSession session, ConfluenceCredential credential, string pageId, CancellationToken cancellationToken)
    {
        var sent = Sent(session, pageId);
        var missing = ConfluencePageRenderer.Pictures(ConfirmedBrief.From(session)).Where(p => !sent.Contains(p.FileName)).ToList();
        if (missing.Count == 0)
        {
            return null;
        }

        string? why = null;
        var landed = 0;
        foreach (var (name, drawing) in missing)
        {
            try
            {
                await confluence.AttachAsync(
                    credential, pageId, new ConfluenceAttachment(name, "image/svg+xml", Encoding.UTF8.GetBytes(SvgDrawing.Render(drawing)), drawing.Title), cancellationToken).ConfigureAwait(false);
                sent.Add(name);
                landed++;
            }
            catch (IntegrationException ex)
            {
                // Not tried again, and the rest are not tried: whatever stopped this one would stop them too.
                why = ex.Message;
                break;
            }
        }

        session.SetExtra(SentName, string.Join('|', [pageId, .. sent.Order(StringComparer.Ordinal)]));
        var left = missing.Count - landed;
        return why is null
            ? null
            : T.Count(left, "{0} drawing is not on the page yet: {1} The page shows it as a list meanwhile. Press “Attach the drawings” to send it.", "{0} drawings are not on the page yet: {1} The page shows them as a list meanwhile. Press “Attach the drawings” to send them.", T.Message(why));
    }

    private static HashSet<string> Sent(FeatureSession session, string pageId)
    {
        var parts = (session.Extra(SentName) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && string.Equals(parts[0], pageId, StringComparison.Ordinal)
            ? new HashSet<string>(parts.Skip(1), StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
    }
}
