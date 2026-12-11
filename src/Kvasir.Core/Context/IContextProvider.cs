namespace Kvasir.Core.Context;

/// <summary>The text of one document a provider read.</summary>
/// <param name="Title">The document's own title.</param>
/// <param name="Origin">Where it is, for display: a link or a file name.</param>
/// <param name="Text">Plain text. Never markup, and never more than the caller's limit.</param>
/// <param name="Truncated">True when the document was longer than what was kept.</param>
public sealed record FetchedDocument(string Title, string Origin, string Text, bool Truncated = false);

/// <summary>What a provider made of a link the user pasted.</summary>
/// <param name="Kind">One of the provider's own kinds.</param>
/// <param name="Reference">
/// What the provider needs to find the item again. Never a link, except for a public web page:
/// its reference is its address, checked again before every read.
/// </param>
/// <param name="Site">The site the link is on, when the tool has sites.</param>
/// <param name="Link">The link in a form a teammate can paste.</param>
public sealed record LinkTarget(string Kind, string Reference, string? Site, string Link);

/// <summary>The answer to "is this link yours, and can you read it?".</summary>
/// <param name="Target">Set when the provider can read the link.</param>
/// <param name="Problem">Set when the link is for this provider but cannot be used, in plain words.</param>
public sealed record LinkReading(LinkTarget? Target, string? Problem)
{
    /// <summary>The link is not for this provider.</summary>
    public static LinkReading NotMine { get; } = new(null, null);

    public bool IsMine => Target is not null || Problem is not null;
}

/// <summary>What reading an item gave.</summary>
/// <param name="Documents">The documents read. Empty when there is a problem.</param>
/// <param name="Label">A better label for the item, now that it has been read, or null.</param>
/// <param name="Capped">True when the item has more documents than were read.</param>
/// <param name="Problem">Why nothing could be read, in plain words.</param>
/// <param name="Site">The site the item was read from, for an item that was stored without it.</param>
/// <param name="Link">A link to share for the item, for an item that was stored without one.</param>
public sealed record FetchOutcome(
    IReadOnlyList<FetchedDocument> Documents,
    string? Label = null,
    bool Capped = false,
    string? Problem = null,
    string? Site = null,
    string? Link = null)
{
    public static FetchOutcome Failed(string problem) => new([], Problem: problem);
}

/// <summary>
/// Something that turns a pasted link into documents for a context source. A tool module brings
/// one for its tool. The provider reads with the user's own access to that tool, only from the
/// site the user connected, and only when the user asks: on Add and on Refresh. It never builds
/// a request from the pasted link itself; it takes an id out of it.
/// </summary>
public interface ILinkContextProvider
{
    /// <summary>The id of the module the provider belongs to.</summary>
    string Id { get; }

    /// <summary>The tool's name, for the screen.</summary>
    string Name { get; }

    /// <summary>What can be pasted, as the label of the input: "Link to a page or folder".</summary>
    string LinkLabel { get; }

    /// <summary>What "with everything under it" means for this tool, or null when a link is always one document.</summary>
    string? ChildrenLabel { get; }

    /// <summary>True when the user connected the tool, so links can be added.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>True when an item of this kind is the provider's to read.</summary>
    bool Owns(string kind);

    /// <summary>The words for an item of one of the provider's kinds, such as "page".</summary>
    string KindName(string kind);

    /// <summary>Looks at a pasted link. Sends nothing.</summary>
    Task<LinkReading> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the documents of an item again. Refuses an item of another site than the connected one.
    /// </summary>
    /// <param name="item">The item to read.</param>
    /// <param name="knownOrigins">Where the item's documents were last read from, for an item stored without its site.</param>
    /// <param name="maxDocuments">The most documents to return.</param>
    /// <param name="maxChars">The most text to keep of one document.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    Task<FetchOutcome> FetchAsync(SourceItem item, IReadOnlyList<string> knownOrigins, int maxDocuments, int maxChars, CancellationToken cancellationToken);

    /// <summary>A link a teammate can paste to add the same item, or null when there is none.</summary>
    string? ShareLink(SourceItem item, IReadOnlyList<string> knownOrigins);

    /// <summary>True when the item was added with everything under it.</summary>
    bool WithChildren(SourceItem item);
}

/// <summary>Turns an uploaded file into text. Only the text is kept.</summary>
public interface IUploadContextProvider
{
    /// <summary>The file types that can be read, for the file picker: ".md,.txt,.pdf,.docx".</summary>
    string Accept { get; }

    /// <summary>Reads the text of a file, or says in plain words why it could not.</summary>
    Task<FetchOutcome> ReadAsync(string fileName, Stream content, long maxBytes, int maxChars, CancellationToken cancellationToken);
}
