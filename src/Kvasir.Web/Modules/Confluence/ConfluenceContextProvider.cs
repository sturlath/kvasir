using Kvasir.Core.Context;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// Confluence pages as context: one page, or a page or folder with everything under it. Pages are
/// read with the user's own token, only from the site they are connected to, and only when they
/// press Add or Refresh. A link on another site is refused, because the same id is a different
/// page there.
/// </summary>
public sealed class ConfluenceContextProvider(IConfluenceClient confluence, ConfluenceConnection connection, IUserSettingsStore settings)
    : ILinkContextProvider
{
    /// <summary>One page. The name is the one Kvasir has always stored.</summary>
    public const string PageKind = "confluence-page";

    /// <summary>A page or folder with everything under it.</summary>
    public const string TreeKind = "confluence-tree";

    public string Id => ConfluenceConnection.ModuleId;

    public string Name => "Confluence";

    public string LinkLabel => T["Link to a Confluence page or folder"];

    public string? ChildrenLabel => T["with every page under it"];

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => connection.HasSiteAsync(cancellationToken);

    public bool Owns(string kind) => kind is PageKind or TreeKind;

    public string KindName(string kind) => kind == TreeKind ? T["Confluence pages"] : T["Confluence page"];

    public bool WithChildren(SourceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Kind == TreeKind;
    }

    public async Task<LinkReading> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken)
    {
        if (!ConfluenceLinks.TryParse(link, out var parsed))
        {
            // On a Confluence site, but with no page or folder in it: ours to explain.
            return SiteNames.TryNormalize(link, ConfluenceSite.Suffix, out _) && link!.Contains('/', StringComparison.Ordinal)
                ? new LinkReading(null, T["Kvasir can't find a page or folder in that link. Open it in Confluence and copy the address from the browser."])
                : LinkReading.NotMine;
        }

        var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!SiteNames.TryNormalize(ConfluenceSettings.Site(current), ConfluenceSite.Suffix, out var site))
        {
            return new LinkReading(null, T["Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token."]);
        }

        if (parsed.Site is not null && parsed.Site != site)
        {
            return new LinkReading(null, OtherSite(parsed.Site, site));
        }

        return new LinkReading(
            new LinkTarget(withChildren ? TreeKind : PageKind, parsed.Id, site, parsed.Link ?? ConfluenceLinks.LinkFor(site, parsed.Id)),
            null);
    }

    public string? ShareLink(SourceItem item, IReadOnlyList<string> knownOrigins)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Link is not null && ConfluenceLinks.TryParse(item.Link, out var stored) && stored.Link is not null)
        {
            return stored.Link;
        }

        return SiteOf(item, knownOrigins) is { } site && ConfluenceLinks.TryParseContentId(item.Reference, out var id)
            ? ConfluenceLinks.LinkFor(site, id)
            : null;
    }

    public async Task<FetchOutcome> FetchAsync(
        SourceItem item, IReadOnlyList<string> knownOrigins, int maxDocuments, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!Owns(item.Kind) || !ConfluenceLinks.TryParseContentId(item.Reference, out var id) || id != item.Reference)
        {
            return FetchOutcome.Failed(T["Kvasir can't read this item from Confluence."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return FetchOutcome.Failed(connected.Problem ?? T["Confluence isn't connected yet."]);
        }

        // An id means a different page on every site, so the item is only read from the site it came from.
        if (SiteOf(item, knownOrigins) is not { } site)
        {
            return FetchOutcome.Failed(T["Kvasir doesn't know which Confluence site this came from. Remove it and add it again."]);
        }

        if (site != credential.Site)
        {
            return FetchOutcome.Failed(OtherSite(site, credential.Site));
        }

        try
        {
            var pages = new List<ConfluencePageRef>();
            string? label = null;
            if (item.Kind == TreeKind)
            {
                var root = await confluence.GetContainerAsync(credential, id, cancellationToken).ConfigureAwait(false);
                if (root is null)
                {
                    return FetchOutcome.Failed(T["Confluence has no page or folder there that you can open."]);
                }

                label = $"{root.Title} and everything under it";
                if (!root.IsFolder)
                {
                    pages.Add(new ConfluencePageRef(root.Id, root.Title));
                }

                // One more than the limit, to know whether there were more.
                pages.AddRange(await confluence.GetDescendantPagesAsync(credential, id, ContextLimits.MaxTreePages + 1, cancellationToken).ConfigureAwait(false));
            }
            else
            {
                pages.Add(new ConfluencePageRef(id, item.Label));
            }

            var limit = Math.Max(Math.Min(ContextLimits.MaxTreePages, maxDocuments), 0);
            var documents = new List<FetchedDocument>();
            var designs = 0;
            foreach (var reference in pages.Take(limit))
            {
                // The developers' design that Kvasir put in Confluence is never read back as context.
                if (await confluence.GetPageAsync(credential, reference.Id, cancellationToken).ConfigureAwait(false) is not { } page)
                {
                    continue;
                }

                if (ConfluenceDesignPage.IsDesignPage(page.StorageBody))
                {
                    designs++;
                }
                else
                {
                    var text = HtmlText.ToPlainText(page.StorageBody);
                    var cut = text.Length > maxChars;
                    documents.Add(new FetchedDocument(page.Title, page.Url.ToString(), cut ? text[..maxChars] : text, cut));
                }
            }

            if (documents.Count == 0 && designs > 0)
            {
                return FetchOutcome.Failed(T["That page holds a developers' design that Kvasir put in Confluence. Kvasir doesn't read it as context."]);
            }

            if (documents.Count == 0)
            {
                return FetchOutcome.Failed(limit == 0
                    ? T["This source has no room for more documents."]
                    : T["Confluence has no page there that you can open."]);
            }

            return new FetchOutcome(
                documents,
                label ?? documents[0].Title,
                Capped: pages.Count > limit,
                Site: site,
                Link: item.Link ?? ConfluenceLinks.LinkFor(site, id));
        }
        catch (IntegrationException ex)
        {
            return FetchOutcome.Failed(ex.Message);
        }
    }

    /// <summary>
    /// The site an item belongs to: the one stored with it, or, for an item stored before sites
    /// were kept, the site its pages were last read from. Null when neither says.
    /// </summary>
    private static string? SiteOf(SourceItem item, IReadOnlyList<string> knownOrigins)
    {
        if (item.Site is not null)
        {
            return SiteNames.TryNormalize(item.Site, ConfluenceSite.Suffix, out var stored) ? stored : null;
        }

        string? found = null;
        foreach (var origin in knownOrigins)
        {
            // Only a whole link counts: a bare word is a site name when a user types it, not here.
            if (!origin.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || !SiteNames.TryNormalize(origin, ConfluenceSite.Suffix, out var site))
            {
                continue;
            }

            if (found is not null && found != site)
            {
                return null;
            }

            found = site;
        }

        return found;
    }

    internal static string OtherSite(string theirs, string mine) =>
        T.Format("That is on {0}.{1}, but you are connected to {2}.{1}. Kvasir only reads Confluence pages from the site you are connected to.", theirs, ConfluenceSite.Suffix, mine);
}
