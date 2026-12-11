using Kvasir.Core.Context;
using Kvasir.Integrations;
using Kvasir.Integrations.Web;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>
/// Public web pages as context. It needs no tool: any https link a connected tool doesn't claim
/// is read as a page, once, when the user presses Add or Refresh (and <see cref="WebPageImport"/> reads one on Read, to pick up a feature). The reader refuses pages on
/// this computer or on a private network (<see cref="WebAddress"/>). What it reads is unreviewed
/// material, like an uploaded file.
/// </summary>
public sealed class WebContextProvider(IWebPageClient pages) : ILinkContextProvider
{
    public const string ProviderId = "web";

    public const string PageKind = "web-page";

    public string Id => ProviderId;

    public string Name => T["the web"];

    public string LinkLabel => T["Link to a public web page"];

    public string? ChildrenLabel => null;

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    public bool Owns(string kind) => kind == PageKind;

    public string KindName(string kind) => T["Web page"];

    public bool WithChildren(SourceItem item) => false;

    public Task<LinkReading> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(link) || !link.TrimStart().Contains("://", StringComparison.Ordinal))
        {
            return Task.FromResult(LinkReading.NotMine);
        }

        return Task.FromResult(WebAddress.TryNormalize(link, out var address, out var problem)
            ? new LinkReading(new LinkTarget(PageKind, address.ToString(), null, address.ToString()), null)
            : new LinkReading(null, problem));
    }

    public async Task<FetchOutcome> FetchAsync(SourceItem item, IReadOnlyList<string> knownOrigins, int maxDocuments, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!Owns(item.Kind) || !WebAddress.TryNormalize(item.Reference, out var address, out _))
        {
            return FetchOutcome.Failed(T["Kvasir can't read that link again. Remove it and add it once more."]);
        }

        try
        {
            var page = await pages.ReadAsync(address, maxChars, cancellationToken).ConfigureAwait(false);
            return new FetchOutcome([new FetchedDocument(page.Title, address.ToString(), page.Text, page.Truncated)], Label: page.Title);
        }
        catch (IntegrationException ex)
        {
            return FetchOutcome.Failed(ex.Message);
        }
    }

    public string? ShareLink(SourceItem item, IReadOnlyList<string> knownOrigins)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Owns(item.Kind) && WebAddress.TryNormalize(item.Reference, out var address, out _) ? address.ToString() : null;
    }
}
