using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kvasir.Integrations;

/// <summary>
/// Reads work items from Azure DevOps over its REST API. It only ever sends GET requests, and only
/// to <c>https://dev.azure.com/{organisation}</c>, where the organisation has passed
/// <see cref="AdoOrganization"/>. A link found in an answer is never requested: the number of a
/// child work item is read out of it, and the request is built from the organisation and that number.
/// </summary>
/// <param name="http">A client built on <see cref="IntegrationHttp.CreateHandler"/>, which never follows redirects.</param>
public sealed partial class AdoClient(HttpClient http) : IAdoClient
{
    internal const int MaxChildren = 30;

    private const int MaxTokenLength = 512;
    private const string ApiVersion = "7.1";
    private const string HierarchyForward = "System.LinkTypes.Hierarchy-Forward";

    private static readonly string[] Fields =
    [
        "System.Title",
        "System.WorkItemType",
        "System.State",
        "System.Description",
        "Microsoft.VSTS.TCM.ReproSteps",
        "Microsoft.VSTS.Common.AcceptanceCriteria",
    ];

    private static readonly ProviderProfile Profile = new(
        Name: "Azure DevOps",
        HostSuffix: AdoOrganization.Host,
        NotSetUpMessage: "Azure DevOps isn't set up yet. Enter your organisation and a personal access token in Settings.",
        BadSiteMessage: "The Azure DevOps organisation isn't right. In Settings, enter the part after dev.azure.com/, for example \"acme\" for dev.azure.com/acme.",
        UnauthorizedMessage: "Azure DevOps didn't accept the personal access token. Create a new one with Work Items: Read under User settings → Personal access tokens, and enter it in Settings.")
    {
        SignInPageMeansUnauthorized = true,
    };

    private readonly HttpClient _http = http ?? throw new ArgumentNullException(nameof(http));

    /// <summary>How long one request may take. Shortened in tests.</summary>
    internal TimeSpan RequestTimeout { get; set; } = ProviderHttp.DefaultTimeout;

    /// <summary>The web address of a work item: <c>https://dev.azure.com/{organisation}/_workitems/edit/{id}</c>.</summary>
    /// <exception cref="ArgumentException">The organisation or the number is not valid.</exception>
    public static Uri WorkItemLink(string organization, int id)
    {
        if (!AdoOrganization.TryNormalize(organization, out var name))
        {
            throw new ArgumentException("This is not an Azure DevOps organisation.", nameof(organization));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        return new Uri($"https://{AdoOrganization.Host}/{name}/_workitems/edit/{id.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <inheritdoc />
    public async Task<AdoUser> GetCurrentUserAsync(AdoCredential credential, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        using var document = await GetAsync(target, $"/{target.Organization}/_apis/connectionData", null, cancellationToken).ConfigureAwait(false);

        if (!Json.TryObject(document.RootElement, "authenticatedUser", out var user)
            || (Json.String(user, "providerDisplayName") ?? Json.String(user, "customDisplayName")) is not { Length: > 0 } name)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        return new AdoUser(name);
    }

    /// <inheritdoc />
    public async Task<AdoWorkItem> GetWorkItemAsync(AdoCredential credential, int id, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        if (id <= 0)
        {
            throw new IntegrationException(IntegrationFailure.Failed, "That doesn't look like a work item number.");
        }

        var number = id.ToString(CultureInfo.InvariantCulture);
        using var document = await GetAsync(
            target,
            $"/{target.Organization}/_apis/wit/workitems/{number}?$expand=all&api-version={ApiVersion}",
            $"Azure DevOps couldn't find work item {number}. Check the number, and that your account can see it.",
            cancellationToken).ConfigureAwait(false);

        var root = document.RootElement;
        if (!Json.TryObject(root, "fields", out _))
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        var childIds = Json.Items(root, "relations")
            .Where(r => Json.String(r, "rel") == HierarchyForward)
            .Select(r => ChildId(Json.String(r, "url")))
            .OfType<int>()
            .Distinct()
            .Take(MaxChildren)
            .ToList();

        var children = childIds.Count == 0 ? [] : await GetChildrenAsync(target, childIds, cancellationToken).ConfigureAwait(false);
        return Read(target, root, id, children);
    }

    /// <summary>
    /// The number at the end of a relation's link, such as <c>…/_apis/wit/workItems/13</c>. Only
    /// the number is taken; the link itself is never requested.
    /// </summary>
    internal static int? ChildId(string? url)
    {
        if (url is null)
        {
            return null;
        }

        var match = RelationUrl().Match(url);
        return match.Success && AdoLinks.TryId(match.Groups[1].Value, out var id) ? id : null;
    }

    [GeneratedRegex(@"/_apis/wit/workItems/([0-9]{1,10})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RelationUrl();

    private async Task<IReadOnlyList<AdoWorkItem>> GetChildrenAsync(Target target, IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        var list = string.Join(',', ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        using var document = await GetAsync(
            target,
            $"/{target.Organization}/_apis/wit/workitems?ids={list}&fields={string.Join(',', Fields)}&errorPolicy=omit&api-version={ApiVersion}",
            null,
            cancellationToken).ConfigureAwait(false);

        // With errorPolicy=omit a child the user can't see comes back as null, and is left out.
        var children = new List<AdoWorkItem>();
        foreach (var item in Json.Items(document.RootElement, "value"))
        {
            if (Json.String(item, "id") is { } text && AdoLinks.TryId(text, out var childId) && ids.Contains(childId))
            {
                children.Add(Read(target, item, childId, []));
            }
        }

        return children;
    }

    private static AdoWorkItem Read(Target target, JsonElement item, int id, IReadOnlyList<AdoWorkItem> children)
    {
        Json.TryObject(item, "fields", out var fields);
        var description = Html(fields, "System.Description");
        return new AdoWorkItem(
            id,
            Json.String(fields, "System.WorkItemType") ?? string.Empty,
            Json.String(fields, "System.State") ?? string.Empty,
            Json.String(fields, "System.Title") ?? string.Empty,
            description.Length > 0 ? description : Html(fields, "Microsoft.VSTS.TCM.ReproSteps"),
            Html(fields, "Microsoft.VSTS.Common.AcceptanceCriteria"),
            ItemUrl(target, item, id),
            children);
    }

    private static string Html(JsonElement fields, string name) => HtmlText.ToPlainText(Json.String(fields, name));

    /// <summary>Uses Azure DevOps' own link only when it is in the organisation we asked; otherwise builds it.</summary>
    private static Uri ItemUrl(Target target, JsonElement item, int id)
    {
        if (Json.TryObject(item, "_links", out var links)
            && Json.TryObject(links, "html", out var html)
            && Json.String(html, "href") is { } href
            && Uri.TryCreate(href, UriKind.Absolute, out var parsed)
            && ProviderHttp.IsOnHost(parsed, AdoOrganization.Host)
            && parsed.AbsolutePath.StartsWith($"/{target.Organization}/", StringComparison.OrdinalIgnoreCase))
        {
            return parsed;
        }

        return WorkItemLink(target.Organization, id);
    }

    private static Target Resolve(AdoCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        if (string.IsNullOrWhiteSpace(credential.Organization) || string.IsNullOrWhiteSpace(credential.Token))
        {
            throw new IntegrationException(IntegrationFailure.NotConfigured, Profile.NotSetUpMessage);
        }

        if (!AdoOrganization.TryNormalize(credential.Organization, out var organization))
        {
            throw new IntegrationException(IntegrationFailure.NotConfigured, Profile.BadSiteMessage);
        }

        var token = credential.Token.Trim();
        if (token.Length > MaxTokenLength || token.Any(c => c <= ' ' || c >= 0x7F))
        {
            throw new IntegrationException(
                IntegrationFailure.NotConfigured,
                "The Azure DevOps personal access token doesn't look right. Copy it again from Azure DevOps and enter it in Settings.");
        }

        // A personal access token goes as the password of Basic auth, with an empty user name.
        var encoded = Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + token));
        return new Target(organization, new AuthenticationHeaderValue("Basic", encoded), [token, encoded]);
    }

    private async Task<JsonDocument> GetAsync(Target target, string pathAndQuery, string? notFoundMessage, CancellationToken cancellationToken)
    {
        var call = new ProviderCall(
            HttpMethod.Get,
            AdoOrganization.Host,
            ProviderHttp.BuildUri(Profile, AdoOrganization.Host, pathAndQuery),
            target.Authorization,
            target.Secrets)
        {
            NotFoundMessage = notFoundMessage,
        };

        var document = await ProviderHttp.SendAsync(_http, Profile, call, RequestTimeout, cancellationToken).ConfigureAwait(false);
        return document ?? throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
    }

    private sealed record Target(string Organization, AuthenticationHeaderValue Authorization, IReadOnlyList<string> Secrets);
}
