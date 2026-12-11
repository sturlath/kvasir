namespace Kvasir.Integrations;

/// <summary>
/// What is needed to use one Confluence Cloud site: the site name ("acme" for acme.atlassian.net),
/// the user's Atlassian email and their API token.
/// </summary>
public sealed record ConfluenceCredential(string Site, string Email, string ApiToken);

/// <summary>The Confluence user an API token belongs to.</summary>
public sealed record ConfluenceUser(string AccountId, string DisplayName);

/// <summary>A Confluence page. <see cref="StorageBody"/> is the page content in Confluence storage format, when it was asked for.</summary>
public sealed record ConfluencePage(
    string Id,
    string Title,
    string? SpaceId,
    string? ParentId,
    int Version,
    string? StorageBody,
    Uri Url)
{
    /// <summary>Where the page is, as Confluence names it: <c>current</c> for a page people see, or <c>trashed</c>, <c>draft</c> and others. Null when it was not told.</summary>
    public string? Status { get; init; }

    /// <summary>True for a page people see. A page in the bin or a draft is never written to: writing would bring it back.</summary>
    public bool IsCurrent => string.Equals(Status, "current", StringComparison.Ordinal);
}

/// <summary>A file to attach to a page: a picture Kvasir drew.</summary>
public sealed record ConfluenceAttachment(string FileName, string MediaType, ReadOnlyMemory<byte> Content, string? Comment = null);

/// <summary>Just enough to name a page and fetch it later.</summary>
public sealed record ConfluencePageRef(string Id, string Title);

/// <summary>Something a page can be created under: a page or a folder, and the space it is in.</summary>
public sealed record ConfluenceContainer(string Id, string Title, string SpaceId, bool IsFolder);

/// <summary>
/// Reads pages from Confluence Cloud, creates new ones, and replaces the content of a page the
/// caller names. Which page may be replaced is the caller's rule, not this client's. It never deletes.
/// </summary>
public interface IConfluenceClient
{
    /// <summary>Gets the user the API token belongs to. Used to check that the site name, email and token work.</summary>
    Task<ConfluenceUser> GetCurrentUserAsync(ConfluenceCredential credential, CancellationToken cancellationToken);

    /// <summary>Gets a page with its content in storage format, or null when there is no such page.</summary>
    Task<ConfluencePage?> GetPageAsync(ConfluenceCredential credential, string pageId, CancellationToken cancellationToken);

    /// <summary>Finds the page or folder with this id, or null when it is neither.</summary>
    Task<ConfluenceContainer?> GetContainerAsync(ConfluenceCredential credential, string id, CancellationToken cancellationToken);

    /// <summary>Lists pages anywhere below a page or folder, stopping at <paramref name="maxPages"/>.</summary>
    Task<IReadOnlyList<ConfluencePageRef>> GetDescendantPagesAsync(ConfluenceCredential credential, string rootId, int maxPages, CancellationToken cancellationToken);

    /// <summary>Runs a CQL search and returns up to <paramref name="limit"/> results.</summary>
    Task<IReadOnlyList<ConfluencePageRef>> SearchAsync(ConfluenceCredential credential, string cql, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Creates a page under a page or folder. Sends exactly one request and never retries. When the
    /// error has <see cref="IntegrationException.OutcomeUnknown"/> set, the page may exist: look for it before creating again.
    /// When a page with this title already exists in the space the failure is <see cref="IntegrationFailure.Conflict"/>
    /// and nothing was created.
    /// </summary>
    Task<ConfluencePage> CreatePageAsync(ConfluenceCredential credential, string spaceId, string parentId, string title, string storageBody, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the title and content of a page, as its version <paramref name="version"/>: one more
    /// than the version the caller read. Sends exactly one request and never retries. When the page
    /// has another version by now the failure is <see cref="IntegrationFailure.Conflict"/> and
    /// nothing was changed. When the error has <see cref="IntegrationException.OutcomeUnknown"/>
    /// set, read the page before doing anything else. Neither the space nor the parent is sent, so
    /// a page that was moved stays where it is.
    /// </summary>
    Task<ConfluencePage> UpdatePageAsync(ConfluenceCredential credential, string pageId, string title, string storageBody, int version, string? message, CancellationToken cancellationToken);

    /// <summary>
    /// Attaches a file to a page, or adds a version of the file when the page has one of that name.
    /// Sends exactly one request and never retries.
    /// </summary>
    Task AttachAsync(ConfluenceCredential credential, string pageId, ConfluenceAttachment file, CancellationToken cancellationToken);

    /// <summary>Adds a label (lower-case letters, digits and hyphens) to a page.</summary>
    Task AddLabelAsync(ConfluenceCredential credential, string pageId, string label, CancellationToken cancellationToken);
}
