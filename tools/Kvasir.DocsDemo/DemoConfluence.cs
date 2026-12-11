using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Kvasir.Integrations;

namespace Kvasir.DocsDemo;

/// <summary>A page of the made-up Confluence, as it is kept in its file.</summary>
public sealed class DemoPage
{
    public required string Id { get; init; }

    public required string Title { get; set; }

    public required string SpaceId { get; init; }

    public required string ParentId { get; init; }

    public int Version { get; set; } = 1;

    public required string Body { get; set; }

    public string By { get; set; } = "Dana Requester";

    public DateTimeOffset Changed { get; set; }

    public List<string> Labels { get; init; } = [];

    public Dictionary<string, DemoFile> Files { get; init; } = [];
}

public sealed record DemoFile(string MediaType, byte[] Content);

/// <summary>
/// A Confluence site that lives in one file on this computer: one space, one folder for new pages,
/// and the pages Kvasir writes. It answers the calls Kvasir makes the way a real site does,
/// including a title that is taken and a version that moved on, so every screen can be shown.
/// </summary>
public sealed partial class DemoConfluence : IConfluenceClient
{
    public const string SpaceId = "9001";
    public const string SpaceName = "Planning";
    public const string FolderId = "4242";
    public const string FolderName = "Plans 2027";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string _file;
    private readonly Lock _gate = new();
    private readonly ConcurrentDictionary<string, DemoPage> _pages;
    private int _next;

    public DemoConfluence(string file)
    {
        _file = file;
        _pages = File.Exists(file)
            ? new(JsonSerializer.Deserialize<List<DemoPage>>(File.ReadAllText(file))!.ToDictionary(p => p.Id))
            : new();
        _next = _pages.Keys.Select(int.Parse).DefaultIfEmpty(1000).Max() + 1;
    }

    public IReadOnlyCollection<DemoPage> Pages => [.. _pages.Values.OrderBy(p => int.Parse(p.Id, CultureInfo.InvariantCulture))];

    public DemoPage? Page(string id) => _pages.GetValueOrDefault(id);

    public static Uri UrlOf(string site, string id) => new(ConfluenceLinks.LinkFor(site, id));

    public Task<ConfluenceUser> GetCurrentUserAsync(ConfluenceCredential credential, CancellationToken cancellationToken) =>
        Task.FromResult(new ConfluenceUser("demo-user", "Dana Requester"));

    public Task<ConfluencePage?> GetPageAsync(ConfluenceCredential credential, string pageId, CancellationToken cancellationToken) =>
        Task.FromResult(_pages.TryGetValue(pageId, out var page) ? ToPage(credential.Site, page) : null);

    public Task<ConfluenceContainer?> GetContainerAsync(ConfluenceCredential credential, string id, CancellationToken cancellationToken)
    {
        if (id == FolderId)
        {
            return Task.FromResult<ConfluenceContainer?>(new ConfluenceContainer(FolderId, FolderName, SpaceId, IsFolder: true));
        }

        return Task.FromResult(_pages.TryGetValue(id, out var page)
            ? new ConfluenceContainer(page.Id, page.Title, page.SpaceId, IsFolder: false)
            : null);
    }

    public Task<IReadOnlyList<ConfluencePageRef>> GetDescendantPagesAsync(ConfluenceCredential credential, string rootId, int maxPages, CancellationToken cancellationToken)
    {
        var found = new List<ConfluencePageRef>();
        var queue = new Queue<string>([rootId]);
        while (queue.Count > 0 && found.Count < maxPages)
        {
            foreach (var child in Pages.Where(p => p.ParentId == queue.Peek()))
            {
                found.Add(new ConfluencePageRef(child.Id, child.Title));
                queue.Enqueue(child.Id);
            }

            queue.Dequeue();
        }

        return Task.FromResult<IReadOnlyList<ConfluencePageRef>>([.. found.Take(maxPages)]);
    }

    public Task<IReadOnlyList<ConfluencePageRef>> SearchAsync(ConfluenceCredential credential, string cql, int limit, CancellationToken cancellationToken)
    {
        var words = Quoted().Matches(cql).Select(m => m.Groups[1].Value).ToList();
        var hits = Pages
            .Where(p => words.Any(w => p.Labels.Contains(w) || p.Body.Contains(w, StringComparison.Ordinal)))
            .Take(limit)
            .Select(p => new ConfluencePageRef(p.Id, p.Title));
        return Task.FromResult<IReadOnlyList<ConfluencePageRef>>([.. hits]);
    }

    public Task<ConfluencePage> CreatePageAsync(ConfluenceCredential credential, string spaceId, string parentId, string title, string storageBody, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_pages.Values.Any(p => p.SpaceId == spaceId && string.Equals(p.Title, title, StringComparison.OrdinalIgnoreCase)))
            {
                throw new IntegrationException(IntegrationFailure.Conflict, "A page with this title already exists in the space.");
            }

            var page = new DemoPage
            {
                Id = (_next++).ToString(CultureInfo.InvariantCulture),
                Title = title,
                SpaceId = spaceId,
                ParentId = parentId,
                Body = storageBody,
                Changed = DateTimeOffset.Now,
            };
            _pages[page.Id] = page;
            Save();
            return Task.FromResult(ToPage(credential.Site, page));
        }
    }

    public Task<ConfluencePage> UpdatePageAsync(ConfluenceCredential credential, string pageId, string title, string storageBody, int version, string? message, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_pages.TryGetValue(pageId, out var page))
            {
                throw new IntegrationException(IntegrationFailure.NotFound, "Confluence has no page there that you can open.");
            }

            if (version != page.Version + 1)
            {
                throw new IntegrationException(IntegrationFailure.Conflict, "Someone else changed the page in the meantime.");
            }

            page.Title = title;
            page.Body = storageBody;
            page.Version = version;
            page.By = "Dana Requester";
            page.Changed = DateTimeOffset.Now;
            Save();
            return Task.FromResult(ToPage(credential.Site, page));
        }
    }

    public Task AttachAsync(ConfluenceCredential credential, string pageId, ConfluenceAttachment file, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _pages[pageId].Files[file.FileName] = new DemoFile(file.MediaType, file.Content.ToArray());
            Save();
        }

        return Task.CompletedTask;
    }

    public Task AddLabelAsync(ConfluenceCredential credential, string pageId, string label, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_pages[pageId].Labels.Contains(label))
            {
                _pages[pageId].Labels.Add(label);
                Save();
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>What a teammate does in Confluence: adds a paragraph, which makes a new version.</summary>
    public bool EditAsTeammate(string pageId, string name, string paragraph)
    {
        lock (_gate)
        {
            if (!_pages.TryGetValue(pageId, out var page))
            {
                return false;
            }

            var at = page.Body.IndexOf("<h2>", StringComparison.Ordinal);
            var added = $"<p>{System.Security.SecurityElement.Escape(paragraph)}</p>";
            page.Body = at < 0 ? page.Body + added : page.Body.Insert(at, added);
            page.Version++;
            page.By = name;
            page.Changed = DateTimeOffset.Now;
            Save();
            return true;
        }
    }

    /// <summary>A page someone wrote in Confluence by hand, which Kvasir can pick up as an idea.</summary>
    public DemoPage AddHandWritten(string title, string body, string by)
    {
        lock (_gate)
        {
            var page = new DemoPage
            {
                Id = (_next++).ToString(CultureInfo.InvariantCulture),
                Title = title,
                SpaceId = SpaceId,
                ParentId = FolderId,
                Body = body,
                By = by,
                Changed = DateTimeOffset.Now,
            };
            _pages[page.Id] = page;
            Save();
            return page;
        }
    }

    private static ConfluencePage ToPage(string site, DemoPage page) =>
        new(page.Id, page.Title, page.SpaceId, page.ParentId, page.Version, page.Body, UrlOf(site, page.Id)) { Status = "current" };

    private void Save() =>
        File.WriteAllText(_file, JsonSerializer.Serialize(Pages, Indented));

    [GeneratedRegex("\"([^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();
}
