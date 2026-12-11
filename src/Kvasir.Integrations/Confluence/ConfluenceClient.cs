using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kvasir.Integrations;

/// <summary>
/// Reads Confluence Cloud pages and creates new ones over its REST API. Requests only ever go to
/// <c>https://{site}.atlassian.net/wiki/...</c>, where the site name has passed <see cref="SiteNames"/>.
/// </summary>
/// <param name="http">
/// A client built on <see cref="IntegrationHttp.CreateHandler"/>, which never follows redirects.
/// On any other client a redirected answer is still refused, but only after the transport has
/// already sent the redirected request.
/// </param>
public sealed class ConfluenceClient(HttpClient http) : IConfluenceClient
{
    /// <summary>Results asked for per request when searching.</summary>
    internal const int SearchPageSize = 100;

    /// <summary>The most result pages one call will fetch, however many "next" links are offered.</summary>
    internal const int MaxResultPages = 50;

    /// <summary>The most items one call will return, whatever the caller asks for.</summary>
    internal const int MaxTotalItems = 2000;

    private const int MaxCqlLength = 4000;
    private const int MaxTitleLength = 255;
    private const int MaxLabelLength = 100;
    private const int MaxMessageLength = 200;

    /// <summary>The largest file Kvasir attaches to a page.</summary>
    internal const int MaxAttachmentBytes = 2 * 1024 * 1024;

    /// <summary>What Kvasir attaches: pictures it drew, and nothing else.</summary>
    private static readonly string[] AttachmentTypes = ["image/svg+xml", "image/png"];

    private static readonly ProviderProfile Profile = new(
        Name: "Confluence",
        HostSuffix: ConfluenceSite.Suffix.Value,
        NotSetUpMessage: "Confluence isn't set up yet. Enter your Confluence site name, email and API token in Settings.",
        BadSiteMessage: "The Confluence site name isn't right. In Settings, enter the first part of your Confluence address, for example \"acme\" for acme.atlassian.net.",
        UnauthorizedMessage: "Confluence didn't accept the email and API token. Create a new token at id.atlassian.com under Security → API tokens and enter it in Settings.");

    private readonly HttpClient _http = http ?? throw new ArgumentNullException(nameof(http));

    /// <summary>How long one request may take. Shortened in tests.</summary>
    internal TimeSpan RequestTimeout { get; set; } = ProviderHttp.DefaultTimeout;

    /// <inheritdoc />
    public async Task<ConfluenceUser> GetCurrentUserAsync(ConfluenceCredential credential, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        using var document = await SendAsync(target, HttpMethod.Get, "/wiki/rest/api/user/current", cancellationToken).ConfigureAwait(false);
        var root = Required(document).RootElement;

        if (Json.String(root, "accountId") is not { Length: > 0 } accountId)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        return new ConfluenceUser(accountId, Json.String(root, "displayName") ?? Json.String(root, "publicName") ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<ConfluencePage?> GetPageAsync(ConfluenceCredential credential, string pageId, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        RequireContentId(pageId);

        using var document = await SendAsync(
            target,
            HttpMethod.Get,
            $"/wiki/api/v2/pages/{pageId}?body-format=storage",
            cancellationToken,
            notFoundAsNull: true).ConfigureAwait(false);

        return document is null ? null : ParsePage(target, document.RootElement, pageId, outcomeUnknown: false);
    }

    /// <inheritdoc />
    public async Task<ConfluenceContainer?> GetContainerAsync(ConfluenceCredential credential, string id, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        RequireContentId(id);

        using var page = await SendAsync(target, HttpMethod.Get, $"/wiki/api/v2/pages/{id}", cancellationToken, notFoundAsNull: true)
            .ConfigureAwait(false);
        if (page is not null)
        {
            return ParseContainer(page.RootElement, id, isFolder: false);
        }

        using var folder = await SendAsync(target, HttpMethod.Get, $"/wiki/api/v2/folders/{id}", cancellationToken, notFoundAsNull: true)
            .ConfigureAwait(false);
        return folder is null ? null : ParseContainer(folder.RootElement, id, isFolder: true);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ConfluencePageRef>> GetDescendantPagesAsync(
        ConfluenceCredential credential,
        string rootId,
        int maxPages,
        CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        RequireContentId(rootId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPages);

        // One search covers every level below a page or a folder, so there is no tree to walk
        // and no depth to run away with. The id is digits only, so it cannot change the query.
        return await SearchPagedAsync(target, $"ancestor = {rootId} and type = page", maxPages, pagesOnly: true, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ConfluencePageRef>> SearchAsync(
        ConfluenceCredential credential,
        string cql,
        int limit,
        CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (string.IsNullOrWhiteSpace(cql) || cql.Length > MaxCqlLength)
        {
            throw new IntegrationException(IntegrationFailure.Failed, "The Confluence search was empty or too long, so it wasn't sent.");
        }

        return await SearchPagedAsync(target, cql, limit, pagesOnly: false, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ConfluencePage> CreatePageAsync(
        ConfluenceCredential credential,
        string spaceId,
        string parentId,
        string title,
        string storageBody,
        CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        ArgumentNullException.ThrowIfNull(storageBody);
        if (!ConfluenceLinks.IsContentId(spaceId) || !ConfluenceLinks.IsContentId(parentId))
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                "Kvasir doesn't know where to put the page. Choose the Confluence page or folder to create it under again.");
        }

        if (string.IsNullOrWhiteSpace(title) || title.Length > MaxTitleLength)
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                $"The page needs a title of at most {MaxTitleLength} characters.");
        }

        var payload = new JsonObject
        {
            ["spaceId"] = spaceId,
            ["status"] = "current",
            ["title"] = title.Trim(),
            ["parentId"] = parentId,
            ["body"] = new JsonObject { ["representation"] = "storage", ["value"] = storageBody },
        };

        // Exactly one POST. Nothing here or below retries; if the outcome is unknown the
        // exception says so and the caller decides what to do.
        using var document = await SendAsync(
            target,
            HttpMethod.Post,
            "/wiki/api/v2/pages",
            cancellationToken,
            jsonBody: payload.ToJsonString(),
            isWrite: true,
            notFoundMessage: "Confluence couldn't find the place to create the page. Check that the page or folder still exists and that your account may add pages there.",
            conflictMessage: "Confluence already has a page with this title in the space, so no page was created. Use a different title.")
            .ConfigureAwait(false);

        if (document is null)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: true);
        }

        return ParsePage(target, document.RootElement, fallbackId: null, outcomeUnknown: true);
    }

    /// <inheritdoc />
    public async Task<ConfluencePage> UpdatePageAsync(
        ConfluenceCredential credential,
        string pageId,
        string title,
        string storageBody,
        int version,
        string? message,
        CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        RequireContentId(pageId);
        ArgumentNullException.ThrowIfNull(storageBody);
        if (string.IsNullOrWhiteSpace(title) || title.Length > MaxTitleLength)
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                $"The page needs a title of at most {MaxTitleLength} characters.");
        }

        if (version < 1)
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                "Kvasir doesn't know which version of the page it read. Open the Export step again.");
        }

        var number = new JsonObject { ["number"] = version };
        if (!string.IsNullOrWhiteSpace(message))
        {
            var said = new string([.. message.Trim().Where(c => !char.IsControl(c))]);
            number["message"] = said.Length <= MaxMessageLength ? said : said[..MaxMessageLength];
        }

        // No space and no parent: a page someone moved stays where they put it.
        var payload = new JsonObject
        {
            ["id"] = pageId,
            ["status"] = "current",
            ["title"] = title.Trim(),
            ["body"] = new JsonObject { ["representation"] = "storage", ["value"] = storageBody },
            ["version"] = number,
        };

        // Exactly one PUT. Nothing here or below retries.
        using var document = await SendAsync(
            target,
            HttpMethod.Put,
            $"/wiki/api/v2/pages/{pageId}",
            cancellationToken,
            jsonBody: payload.ToJsonString(),
            isWrite: true,
            notFoundMessage: "Confluence couldn't find the page to update. Check that it still exists and that your account can edit it.",
            conflictMessage: "Confluence did not take the update, because the page has changed since Kvasir read it. Nothing was changed.")
            .ConfigureAwait(false);

        if (document is null)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: true);
        }

        return ParsePage(target, document.RootElement, fallbackId: pageId, outcomeUnknown: true);
    }

    /// <inheritdoc />
    public async Task AttachAsync(ConfluenceCredential credential, string pageId, ConfluenceAttachment file, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        RequireContentId(pageId);
        ArgumentNullException.ThrowIfNull(file);
        if (!IsFileName(file.FileName)
            || !AttachmentTypes.Contains(file.MediaType, StringComparer.Ordinal)
            || file.Content.Length is 0 or > MaxAttachmentBytes)
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                $"Kvasir attaches only pictures it drew, of at most {MaxAttachmentBytes / (1024 * 1024)} MB each.");
        }

        var comment = new string([.. (file.Comment ?? string.Empty).Trim().Where(c => !char.IsControl(c))]);
        var form = new ProviderFile(
            file.FileName,
            file.MediaType,
            file.Content,
            [
                // A new version of a file is not shown as an edit of the page in people's feeds.
                new("minorEdit", "true"),
                new("comment", comment.Length <= MaxMessageLength ? comment : comment[..MaxMessageLength]),
            ]);

        // Exactly one PUT: it adds the file, or a version of it when the page has one of this name.
        var call = new ProviderCall(
            HttpMethod.Put,
            target.Host,
            ProviderHttp.BuildUri(Profile, target.Host, $"/wiki/rest/api/content/{pageId}/child/attachment"),
            target.Authorization,
            target.Secrets)
        {
            File = form,
            IsWrite = true,
            ExpectJson = false,
            NotFoundMessage = "Confluence couldn't find the page to attach the picture to. Check that it still exists and that your account can edit it.",
            // Confluence refuses a form upload without this header.
            Headers = [new("X-Atlassian-Token", "nocheck")],
        };

        var answer = await ProviderHttp.SendAsync(_http, Profile, call, RequestTimeout, cancellationToken).ConfigureAwait(false);
        answer?.Dispose();
    }

    /// <summary>True for a file name Kvasir gives a picture: letters, digits, dot, hyphen and underscore, starting with a letter or digit.</summary>
    internal static bool IsFileName(string? name) =>
        name is { Length: > 0 and <= 100 }
        && char.IsAsciiLetterOrDigit(name[0])
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    /// <inheritdoc />
    public async Task AddLabelAsync(ConfluenceCredential credential, string pageId, string label, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        RequireContentId(pageId);
        if (!IsLabel(label))
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                "A Confluence label can only have lower-case letters, digits and hyphens.");
        }

        var payload = new JsonArray(new JsonObject { ["prefix"] = "global", ["name"] = label });
        var answer = await SendAsync(
            target,
            HttpMethod.Post,
            $"/wiki/rest/api/content/{pageId}/label",
            cancellationToken,
            jsonBody: payload.ToJsonString(),
            isWrite: true,
            expectJson: false,
            notFoundMessage: "Confluence couldn't find the page to label. Check that it still exists and that your account can edit it.")
            .ConfigureAwait(false);
        answer?.Dispose();
    }

    /// <summary>
    /// Decides where a "next" link from Confluence may lead. A relative link under <c>/wiki/</c> is
    /// rebuilt on the host we chose; v1 links are relative to the site's <c>/wiki</c> base, so
    /// <c>/rest/api/...</c> gets that prefix. An absolute link must be https on exactly that host.
    /// Anything else stops the call.
    /// </summary>
    internal static Uri? ResolveNextLink(string host, string? next)
    {
        if (string.IsNullOrEmpty(next))
        {
            return null;
        }

        string? pathAndQuery = null;
        if (next.StartsWith("/wiki/", StringComparison.Ordinal))
        {
            pathAndQuery = next;
        }
        else if (next.StartsWith("/rest/api/", StringComparison.Ordinal))
        {
            pathAndQuery = "/wiki" + next;
        }
        else if (next.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(next, UriKind.Absolute, out var absolute)
            && ProviderHttp.IsOnHost(absolute, host)
            && absolute.AbsolutePath.StartsWith("/wiki/", StringComparison.Ordinal))
        {
            pathAndQuery = absolute.PathAndQuery;
        }

        if (pathAndQuery is null || !ProviderHttp.TryBuildUri(host, pathAndQuery, out var uri))
        {
            throw new IntegrationException(
                IntegrationFailure.Blocked,
                "Confluence pointed somewhere unexpected for more results, so Kvasir stopped. Check the Confluence site name in Settings.");
        }

        return uri;
    }

    internal static bool IsLabel(string? label)
    {
        if (label is null || label.Length is 0 or > MaxLabelLength)
        {
            return false;
        }

        foreach (var c in label)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<IReadOnlyList<ConfluencePageRef>> SearchPagedAsync(
        Target target,
        string cql,
        int maxItems,
        bool pagesOnly,
        CancellationToken cancellationToken)
    {
        maxItems = Math.Min(maxItems, MaxTotalItems);
        var pageSize = Math.Min(maxItems, SearchPageSize).ToString(CultureInfo.InvariantCulture);
        Uri? uri = ProviderHttp.BuildUri(
            Profile,
            target.Host,
            $"/wiki/rest/api/search?limit={pageSize}&cql={Uri.EscapeDataString(cql)}");

        var found = new List<ConfluencePageRef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var resultPage = 0; resultPage < MaxResultPages && uri is not null; resultPage++)
        {
            using var document = await SendAsync(target, HttpMethod.Get, uri, cancellationToken).ConfigureAwait(false);
            var root = Required(document).RootElement;

            foreach (var result in Json.Items(root, "results"))
            {
                if (!Json.TryObject(result, "content", out var content)
                    || Json.String(content, "id") is not { } id
                    || !ConfluenceLinks.IsContentId(id)
                    || (pagesOnly && Json.String(content, "type") != "page")
                    || !seen.Add(id))
                {
                    continue;
                }

                found.Add(new ConfluencePageRef(id, Json.String(content, "title") ?? Json.String(result, "title") ?? string.Empty));
                if (found.Count >= maxItems)
                {
                    return found;
                }
            }

            uri = ResolveNextLink(target.Host, Json.TryObject(root, "_links", out var links) ? Json.String(links, "next") : null);
        }

        return found;
    }

    private static ConfluencePage ParsePage(Target target, JsonElement root, string? fallbackId, bool outcomeUnknown)
    {
        var id = Json.String(root, "id");
        if (!ConfluenceLinks.IsContentId(id))
        {
            id = fallbackId ?? throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown);
        }

        var version = 0;
        if (Json.TryObject(root, "version", out var versionElement)
            && versionElement.TryGetProperty("number", out var number)
            && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32(out var parsed))
        {
            version = parsed;
        }

        string? body = null;
        if (Json.TryObject(root, "body", out var bodyElement) && Json.TryObject(bodyElement, "storage", out var storage))
        {
            body = Json.String(storage, "value");
        }

        // The web link is Confluence's own path placed on the host we chose. If the path is
        // missing or odd, fall back to the address that always works for a page id.
        var webUi = Json.TryObject(root, "_links", out var links) ? Json.String(links, "webui") : null;
        if (webUi is null
            || !webUi.StartsWith('/')
            || webUi.StartsWith("//", StringComparison.Ordinal)
            || !ProviderHttp.TryBuildUri(target.Host, "/wiki" + webUi, out var url))
        {
            url = new Uri($"https://{target.Host}/wiki/pages/viewpage.action?pageId={id}");
        }

        return new ConfluencePage(
            id,
            Json.String(root, "title") ?? string.Empty,
            Json.String(root, "spaceId"),
            Json.String(root, "parentId"),
            version,
            body,
            url)
        {
            Status = Json.String(root, "status"),
        };
    }

    private static ConfluenceContainer ParseContainer(JsonElement root, string id, bool isFolder)
    {
        // Without a space id nothing can be created under it, so treat that as an unreadable answer.
        if (Json.String(root, "spaceId") is not { } spaceId || !ConfluenceLinks.IsContentId(spaceId))
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        return new ConfluenceContainer(id, Json.String(root, "title") ?? string.Empty, spaceId, isFolder);
    }

    private static JsonDocument Required(JsonDocument? document) =>
        document ?? throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);

    private static void RequireContentId(string? id)
    {
        if (!ConfluenceLinks.IsContentId(id))
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                "That isn't a Confluence page number. Paste the link to the page or folder instead.");
        }
    }

    private static Target Resolve(ConfluenceCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        if (string.IsNullOrWhiteSpace(credential.Site)
            || string.IsNullOrWhiteSpace(credential.Email)
            || string.IsNullOrWhiteSpace(credential.ApiToken))
        {
            throw new IntegrationException(IntegrationFailure.NotConfigured, Profile.NotSetUpMessage);
        }

        if (!SiteNames.TryNormalize(credential.Site, ConfluenceSite.Suffix, out var site))
        {
            throw new IntegrationException(IntegrationFailure.NotConfigured, Profile.BadSiteMessage);
        }

        var email = credential.Email.Trim();
        var token = credential.ApiToken.Trim();
        if (email.Contains(':', StringComparison.Ordinal) || email.Any(char.IsControl) || token.Any(char.IsControl))
        {
            throw new IntegrationException(
                IntegrationFailure.NotConfigured,
                "The Confluence email or API token doesn't look right. Enter them again in Settings.");
        }

        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{email}:{token}"));
        return new Target($"{site}.{Profile.HostSuffix}", new AuthenticationHeaderValue("Basic", basic), [token, basic]);
    }

    private Task<JsonDocument?> SendAsync(
        Target target,
        HttpMethod method,
        string pathAndQuery,
        CancellationToken cancellationToken,
        string? jsonBody = null,
        bool notFoundAsNull = false,
        bool isWrite = false,
        bool expectJson = true,
        string? notFoundMessage = null,
        string? conflictMessage = null) =>
        SendAsync(
            target,
            method,
            ProviderHttp.BuildUri(Profile, target.Host, pathAndQuery),
            cancellationToken,
            jsonBody,
            notFoundAsNull,
            isWrite,
            expectJson,
            notFoundMessage,
            conflictMessage);

    private Task<JsonDocument?> SendAsync(
        Target target,
        HttpMethod method,
        Uri uri,
        CancellationToken cancellationToken,
        string? jsonBody = null,
        bool notFoundAsNull = false,
        bool isWrite = false,
        bool expectJson = true,
        string? notFoundMessage = null,
        string? conflictMessage = null)
    {
        var call = new ProviderCall(method, target.Host, uri, target.Authorization, target.Secrets)
        {
            JsonBody = jsonBody,
            NotFoundAsNull = notFoundAsNull,
            NotFoundMessage = notFoundMessage
                ?? "Confluence couldn't find that page or folder. Check the link, and that your account can see it.",
            ConflictMessage = conflictMessage,
            IsWrite = isWrite,
            ExpectJson = expectJson,
        };

        return ProviderHttp.SendAsync(_http, Profile, call, RequestTimeout, cancellationToken);
    }

    private sealed record Target(string Host, AuthenticationHeaderValue Authorization, IReadOnlyList<string> Secrets);
}
