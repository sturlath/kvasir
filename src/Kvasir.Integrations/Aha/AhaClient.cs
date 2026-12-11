using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Kvasir.Integrations;

/// <summary>
/// Reads features from Aha over its REST API. It only ever sends GET requests, and only to
/// <c>https://{site}.aha.io</c>, where the site name has passed <see cref="SiteNames"/>.
/// </summary>
/// <param name="http">
/// A client built on <see cref="IntegrationHttp.CreateHandler"/>, which never follows redirects.
/// On any other client a redirected answer is still refused, but only after the transport has
/// already sent the redirected request.
/// </param>
public sealed class AhaClient(HttpClient http) : IAhaClient
{
    private const int MaxKeyPrefixLength = 20;
    private const int MaxKeyNumberLength = 9;
    private const int MaxApiKeyLength = 512;

    private static readonly ProviderProfile Profile = new(
        Name: "Aha",
        HostSuffix: AhaSite.Suffix.Value,
        NotSetUpMessage: "Aha isn't set up yet. Enter your Aha site name and API key in Settings.",
        BadSiteMessage: "The Aha site name isn't right. In Settings, enter the first part of your Aha address, for example \"acme\" for acme.aha.io.",
        UnauthorizedMessage: "Aha didn't accept the API key. Create a new key in Aha under Settings → Personal → Developer and enter it in Settings.");

    private readonly HttpClient _http = http ?? throw new ArgumentNullException(nameof(http));

    /// <summary>How long one request may take. Shortened in tests.</summary>
    internal TimeSpan RequestTimeout { get; set; } = ProviderHttp.DefaultTimeout;

    /// <summary>
    /// True for an Aha feature key such as "APP-123" or "app-1234": letters and digits, a hyphen,
    /// then a number. Anything that could change the URL path is refused.
    /// </summary>
    public static bool IsFeatureKey(string? key) => TryNormalizeFeatureKey(key, out _);

    /// <summary>The web address of a feature: <c>https://{site}.aha.io/features/{KEY}</c>.</summary>
    /// <exception cref="ArgumentException">The site name or the key is not valid.</exception>
    public static Uri FeatureLink(string site, string key)
    {
        if (!SiteNames.TryNormalize(site, AhaSite.Suffix, out var normalizedSite))
        {
            throw new ArgumentException("This is not an Aha site name.", nameof(site));
        }

        if (!TryNormalizeFeatureKey(key, out var featureKey))
        {
            throw new ArgumentException("This is not an Aha feature key.", nameof(key));
        }

        return new Uri($"https://{normalizedSite}.{AhaSite.Suffix}/features/{featureKey}");
    }

    /// <inheritdoc />
    public async Task<AhaUser> GetCurrentUserAsync(AhaCredential credential, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        using var document = await GetAsync(target, "/api/v1/me", notFoundMessage: null, cancellationToken).ConfigureAwait(false);

        if (!Json.TryObject(document.RootElement, "user", out var user) || Json.String(user, "name") is not { Length: > 0 } name)
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        return new AhaUser(name, Json.String(user, "email"));
    }

    /// <inheritdoc />
    public async Task<AhaFeature> GetFeatureAsync(AhaCredential credential, string key, CancellationToken cancellationToken)
    {
        var target = Resolve(credential);
        if (!TryNormalizeFeatureKey(key, out var featureKey))
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                "That doesn't look like an Aha feature number. It should look like APP-123.");
        }

        using var document = await GetAsync(
            target,
            $"/api/v1/features/{featureKey}",
            $"Aha couldn't find feature {featureKey}. Check the number, and that your Aha account can see it.",
            cancellationToken).ConfigureAwait(false);

        if (!Json.TryObject(document.RootElement, "feature", out var feature))
        {
            throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
        }

        var requirements = new List<AhaRequirement>();
        foreach (var item in Json.Items(feature, "requirements"))
        {
            requirements.Add(new AhaRequirement(
                Json.String(item, "reference_num") ?? string.Empty,
                Json.String(item, "name") ?? string.Empty,
                DescriptionText(item)));
        }

        return new AhaFeature(
            Json.String(feature, "reference_num") ?? featureKey,
            Json.String(feature, "name") ?? string.Empty,
            DescriptionText(feature),
            FeatureUrl(target, feature, featureKey),
            requirements);
    }

    internal static bool TryNormalizeFeatureKey(string? key, [NotNullWhen(true)] out string? featureKey)
    {
        featureKey = null;
        if (key is null)
        {
            return false;
        }

        // Checked as plain ASCII before upper-casing, so no look-alike letter can slip through.
        var text = key.Trim();
        var hyphen = text.IndexOf('-', StringComparison.Ordinal);
        if (hyphen is < 1 or > MaxKeyPrefixLength || !char.IsAsciiLetter(text[0]))
        {
            return false;
        }

        var number = text.AsSpan(hyphen + 1);
        if (number.Length is 0 or > MaxKeyNumberLength)
        {
            return false;
        }

        foreach (var c in text.AsSpan(0, hyphen))
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        foreach (var c in number)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        featureKey = text.ToUpperInvariant();
        return true;
    }

    private static string DescriptionText(JsonElement item) =>
        Json.TryObject(item, "description", out var description)
            ? HtmlText.ToPlainText(Json.String(description, "body"))
            : string.Empty;

    /// <summary>Uses Aha's own link only when it points at the site we asked; otherwise builds it.</summary>
    private static Uri FeatureUrl(Target target, JsonElement feature, string featureKey)
    {
        if (Json.String(feature, "url") is { } url
            && Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            && ProviderHttp.IsOnHost(parsed, target.Host))
        {
            return parsed;
        }

        return new Uri($"https://{target.Host}/features/{featureKey}");
    }

    private static Target Resolve(AhaCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        if (string.IsNullOrWhiteSpace(credential.Site) || string.IsNullOrWhiteSpace(credential.ApiKey))
        {
            throw new IntegrationException(IntegrationFailure.NotConfigured, Profile.NotSetUpMessage);
        }

        if (!SiteNames.TryNormalize(credential.Site, AhaSite.Suffix, out var site))
        {
            throw new IntegrationException(IntegrationFailure.NotConfigured, Profile.BadSiteMessage);
        }

        var apiKey = credential.ApiKey.Trim();
        if (apiKey.Length > MaxApiKeyLength || apiKey.Any(c => c <= ' ' || c >= 0x7F))
        {
            throw new IntegrationException(
                IntegrationFailure.NotConfigured,
                "The Aha API key doesn't look right. Copy it again from Aha under Settings → Personal → Developer and enter it in Settings.");
        }

        return new Target($"{site}.{Profile.HostSuffix}", new AuthenticationHeaderValue("Bearer", apiKey), [apiKey]);
    }

    private async Task<JsonDocument> GetAsync(Target target, string pathAndQuery, string? notFoundMessage, CancellationToken cancellationToken)
    {
        var call = new ProviderCall(
            HttpMethod.Get,
            target.Host,
            ProviderHttp.BuildUri(Profile, target.Host, pathAndQuery),
            target.Authorization,
            target.Secrets)
        {
            NotFoundMessage = notFoundMessage,
        };

        var document = await ProviderHttp.SendAsync(_http, Profile, call, RequestTimeout, cancellationToken).ConfigureAwait(false);
        return document ?? throw ProviderHttp.UnreadableAnswer(Profile, outcomeUnknown: false);
    }

    private sealed record Target(string Host, AuthenticationHeaderValue Authorization, IReadOnlyList<string> Secrets);
}
