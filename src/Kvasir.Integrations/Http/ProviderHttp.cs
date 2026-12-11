using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Kvasir.Integrations;

/// <summary>The words used when talking about one provider, and the host suffix its sites live under.</summary>
internal sealed record ProviderProfile(
    string Name,
    string HostSuffix,
    string NotSetUpMessage,
    string BadSiteMessage,
    string UnauthorizedMessage)
{
    /// <summary>
    /// The provider answers a token it doesn't accept with its sign-in page (203, or HTML instead
    /// of JSON) rather than with 401. Such an answer is then reported as a refused token.
    /// </summary>
    public bool SignInPageMeansUnauthorized { get; init; }

    /// <summary>
    /// What to say when the provider answers with a redirect, for a provider without site names
    /// where a redirect means the thing moved. Null for the usual words about the site name.
    /// </summary>
    public string? RedirectMessage { get; init; }
}

/// <summary>One request to a provider. The host is the one built from the validated site name.</summary>
internal sealed record ProviderCall(
    HttpMethod Method,
    string Host,
    Uri Uri,
    AuthenticationHeaderValue Authorization,
    IReadOnlyList<string> Secrets)
{
    /// <summary>JSON to send as the body, if any.</summary>
    public string? JsonBody { get; init; }

    /// <summary>A file to send as a form, instead of JSON.</summary>
    public ProviderFile? File { get; init; }

    /// <summary>Return null on 404 instead of throwing.</summary>
    public bool NotFoundAsNull { get; init; }

    /// <summary>What to say on 404 when it is an error.</summary>
    public string? NotFoundMessage { get; init; }

    /// <summary>The request changes something, so a failure after sending leaves the outcome unknown.</summary>
    public bool IsWrite { get; init; }

    /// <summary>
    /// When set, a refusal because the thing already exists (409, or 400 saying the title is
    /// taken) is reported as <see cref="IntegrationFailure.Conflict"/> with this message.
    /// </summary>
    public string? ConflictMessage { get; init; }

    /// <summary>Whether a JSON answer is needed. When false a successful call returns null.</summary>
    public bool ExpectJson { get; init; } = true;

    /// <summary>The media type to ask for instead of <c>application/json</c>, for a provider that wants its own.</summary>
    public string? Accept { get; init; }

    /// <summary>Headers a provider requires on every request, such as a user agent. Never a credential.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Headers { get; init; } = [];
}

/// <summary>One file sent as a form upload, with the form's other fields.</summary>
internal sealed record ProviderFile(
    string FileName,
    string MediaType,
    ReadOnlyMemory<byte> Content,
    IReadOnlyList<KeyValuePair<string, string>> Fields);

/// <summary>
/// The one place requests leave this library. It enforces the outbound policy: HTTPS to the
/// built host only, credentials on the request and nowhere else, no redirects, a time limit,
/// a size limit, and errors turned into plain messages without secrets.
/// </summary>
internal static class ProviderHttp
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private const int MaxResponseBytes = 16 * 1024 * 1024;
    private const int MaxErrorBytes = 64 * 1024;
    private const int MaxExcerptChars = 160;

    /// <summary>True when the URI is https, on exactly this host, on the default port, with no user-info.</summary>
    internal static bool IsOnHost(Uri uri, string host) =>
        uri.IsAbsoluteUri
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase)
        && uri.IsDefaultPort
        && uri.UserInfo.Length == 0;

    /// <summary>Builds <c>https://{host}{pathAndQuery}</c> and checks the result is still on that host.</summary>
    internal static bool TryBuildUri(string host, string pathAndQuery, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        if (pathAndQuery.Length == 0 || pathAndQuery[0] != '/' || pathAndQuery.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var c in pathAndQuery)
        {
            if (c <= ' ' || c == '\\' || c == 0x7F)
            {
                return false;
            }
        }

        if (!Uri.TryCreate($"https://{host}{pathAndQuery}", UriKind.Absolute, out var built) || !IsOnHost(built, host))
        {
            return false;
        }

        uri = built;
        return true;
    }

    internal static Uri BuildUri(ProviderProfile provider, string host, string pathAndQuery) =>
        TryBuildUri(host, pathAndQuery, out var uri) ? uri : throw Blocked(provider, outcomeUnknown: false);

    /// <summary>
    /// Sends one request, exactly once. Returns the JSON answer, or null for a 404 the caller
    /// asked to treat as "not there" and for calls that need no answer.
    /// </summary>
    internal static async Task<JsonDocument?> SendAsync(
        HttpClient http,
        ProviderProfile provider,
        ProviderCall call,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (!IsOnHost(call.Uri, call.Host))
        {
            throw Blocked(provider, outcomeUnknown: false);
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        var token = timeoutSource.Token;

        try
        {
            using var request = new HttpRequestMessage(call.Method, call.Uri);
            // The credential travels on this one request, never on the shared HttpClient, so it
            // can only reach the host built from the validated site name.
            request.Headers.Authorization = call.Authorization;
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(call.Accept ?? "application/json"));
            foreach (var (name, value) in call.Headers)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            if (call.JsonBody is not null)
            {
                request.Content = new StringContent(call.JsonBody, Encoding.UTF8, "application/json");
            }
            else if (call.File is { } file)
            {
                request.Content = Form(file);
            }

            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);

            // If the HttpClient we were given follows redirects, the answer comes from another
            // address than the one we asked. Refuse it rather than trust it.
            var answeredBy = response.RequestMessage?.RequestUri ?? request.RequestUri;
            if (answeredBy is null || answeredBy != call.Uri || request.RequestUri != call.Uri)
            {
                throw Blocked(provider, call.IsWrite);
            }

            var status = (int)response.StatusCode;
            if (status is >= 300 and < 400)
            {
                throw provider.RedirectMessage is { } moved
                    ? new IntegrationException(IntegrationFailure.Blocked, moved)
                    : Blocked(provider, outcomeUnknown: false);
            }

            if (provider.SignInPageMeansUnauthorized
                && (status == 203 || (status is >= 200 and < 300 && response.Content.Headers.ContentType?.MediaType is "text/html")))
            {
                throw FromStatus(provider, call, 401, providerText: null);
            }

            if (status is >= 200 and < 300)
            {
                if (!call.ExpectJson)
                {
                    return null;
                }

                var body = await ReadBodyAsync(provider, call, response.Content, MaxResponseBytes, failWhenLarger: true, token)
                    .ConfigureAwait(false);
                try
                {
                    return JsonDocument.Parse(body);
                }
                catch (JsonException ex)
                {
                    throw UnreadableAnswer(provider, call.IsWrite, ex);
                }
            }

            if (status == 404 && call.NotFoundAsNull)
            {
                return null;
            }

            var errorBody = await ReadBodyAsync(provider, call, response.Content, MaxErrorBytes, failWhenLarger: false, token)
                .ConfigureAwait(false);
            if (call.ConflictMessage is not null && (status == 409 || (status == 400 && SaysTitleExists(errorBody))))
            {
                // The service answered and said no, so the outcome is known: nothing was created.
                throw new IntegrationException(IntegrationFailure.Conflict, call.ConflictMessage) { Status = status };
            }

            throw FromStatus(provider, call, status, ProviderErrorText(errorBody, call.Secrets));
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Our own time limit (or the HttpClient's), not the caller giving up.
            var message = call.IsWrite
                ? $"{provider.Name} took too long to answer, so it isn't clear whether the change was saved. Check in {provider.Name} before you try again."
                : $"{provider.Name} took too long to answer. Try again in a moment.";
            throw new IntegrationException(IntegrationFailure.Timeout, message, ex) { OutcomeUnknown = call.IsWrite };
        }
        catch (HttpRequestException ex)
        {
            throw Network(provider, call.IsWrite, ex);
        }
        catch (IOException ex)
        {
            throw Network(provider, call.IsWrite, ex);
        }
    }

    /// <summary>
    /// The form for a file upload. Names are quoted by hand: the caller has checked the file name is
    /// plain letters, digits, dots, hyphens and underscores, and the field names are our own.
    /// </summary>
    private static MultipartFormDataContent Form(ProviderFile file)
    {
        var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(file.Content.ToArray());
        part.Headers.ContentType = new MediaTypeHeaderValue(file.MediaType);
        part.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data")
        {
            Name = "\"file\"",
            FileName = $"\"{file.FileName}\"",
        };
        form.Add(part);

        foreach (var (name, value) in file.Fields)
        {
            var field = new StringContent(value, Encoding.UTF8);
            field.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = $"\"{name}\"" };
            form.Add(field);
        }

        return form;
    }

    internal static IntegrationException UnreadableAnswer(ProviderProfile provider, bool outcomeUnknown, Exception? inner = null) =>
        new(
            IntegrationFailure.Failed,
            outcomeUnknown
                ? $"{provider.Name} sent an answer Kvasir couldn't read, so it isn't clear whether the change was saved. Check in {provider.Name} before you try again."
                : $"{provider.Name} sent an answer Kvasir couldn't read. Try again in a moment.",
            inner)
        { OutcomeUnknown = outcomeUnknown };

    internal static IntegrationException Blocked(ProviderProfile provider, bool outcomeUnknown) =>
        new(
            IntegrationFailure.Blocked,
            $"{provider.Name} redirected somewhere unexpected, so Kvasir stopped. Check the {provider.Name} site name in Settings.")
        { OutcomeUnknown = outcomeUnknown };

    /// <summary>Replaces any secret found in the text, so a provider echoing a header back cannot leak it.</summary>
    internal static string Redact(string text, IReadOnlyList<string> secrets)
    {
        foreach (var secret in secrets)
        {
            if (secret.Length > 0)
            {
                text = text.Replace(secret, "[hidden]", StringComparison.Ordinal);
            }
        }

        return text;
    }

    private static IntegrationException Network(ProviderProfile provider, bool outcomeUnknown, Exception inner)
    {
        var message = outcomeUnknown
            ? $"The connection to {provider.Name} failed, so it isn't clear whether the change was saved. Check in {provider.Name} before you try again."
            : $"Kvasir couldn't reach {provider.Name}. Check your connection and the {provider.Name} site name in Settings, then try again.";
        return new IntegrationException(IntegrationFailure.Network, message, inner) { OutcomeUnknown = outcomeUnknown };
    }

    private static IntegrationException FromStatus(ProviderProfile provider, ProviderCall call, int status, string? providerText)
    {
        var said = Describe(provider, call, status, providerText);
        return new IntegrationException(said.Failure, said.Message) { OutcomeUnknown = said.OutcomeUnknown, Status = status };
    }

    private static IntegrationException Describe(ProviderProfile provider, ProviderCall call, int status, string? providerText)
    {
        switch (status)
        {
            case 401:
                return new IntegrationException(IntegrationFailure.Unauthorized, provider.UnauthorizedMessage);
            case 403:
                return new IntegrationException(
                    IntegrationFailure.Forbidden,
                    $"Your {provider.Name} account isn't allowed to do this. Ask someone who manages {provider.Name} to give you access.");
            case 404:
                return new IntegrationException(
                    IntegrationFailure.NotFound,
                    call.NotFoundMessage
                        ?? $"{provider.Name} couldn't find that. Check the link or number, and that your account can see it.");
            case 429:
                return new IntegrationException(
                    IntegrationFailure.RateLimited,
                    $"{provider.Name} is getting too many requests right now. Wait a minute and try again.");
        }

        var said = providerText is null ? string.Empty : $" {provider.Name} said: \"{providerText}\"";
        if (status >= 500)
        {
            // A gateway can fail after the service did the work, so a write may have happened.
            var message = call.IsWrite
                ? $"{provider.Name} had a problem (error {status}), so it isn't clear whether the change was saved. Check in {provider.Name} before you try again.{said}"
                : $"{provider.Name} had a problem (error {status}). Try again in a moment.{said}";
            return new IntegrationException(IntegrationFailure.Failed, message) { OutcomeUnknown = call.IsWrite };
        }

        return new IntegrationException(
            IntegrationFailure.Failed,
            $"{provider.Name} didn't accept the request (error {status}).{said}");
    }

    /// <summary>
    /// True when an error body says a title already exists. Some services report a duplicate page
    /// title as a plain 400, so the wording is the only way to tell it from other bad requests.
    /// The body is only searched, never shown.
    /// </summary>
    private static bool SaysTitleExists(byte[] errorBody)
    {
        var text = Encoding.UTF8.GetString(errorBody);
        // For example: "A page with this title already exists: A page already exists with the same TITLE in this space".
        return text.Contains("title already exists", StringComparison.OrdinalIgnoreCase)
            || text.Contains("with the same title", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<byte[]> ReadBodyAsync(
        ProviderProfile provider,
        ProviderCall call,
        HttpContent content,
        int maxBytes,
        bool failWhenLarger,
        CancellationToken cancellationToken)
    {
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                var room = maxBytes - (int)buffer.Length;
                if (read > room)
                {
                    if (failWhenLarger)
                    {
                        throw new IntegrationException(
                            IntegrationFailure.Failed,
                            $"{provider.Name} sent more data than Kvasir can take in one go.")
                        { OutcomeUnknown = call.IsWrite };
                    }

                    buffer.Write(chunk, 0, room);
                    break;
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
    }

    /// <summary>
    /// Picks the provider's own error sentence out of a JSON error body. Raw bodies are never
    /// passed on: only a short, cleaned-up message field, with secrets removed.
    /// </summary>
    private static string? ProviderErrorText(byte[] body, IReadOnlyList<string> secrets)
    {
        if (body.Length == 0)
        {
            return null;
        }

        string? text;
        try
        {
            using var document = JsonDocument.Parse(body);
            text = FindMessage(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var cleaned = new StringBuilder(MaxExcerptChars + 1);
        var pendingSpace = false;
        foreach (var c in Redact(text, secrets))
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                pendingSpace = cleaned.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                cleaned.Append(' ');
                pendingSpace = false;
            }

            // Keep the excerpt from breaking out of the quotes it is shown in.
            cleaned.Append(c == '"' ? '\'' : c);
            if (cleaned.Length >= MaxExcerptChars)
            {
                cleaned.Append('…');
                break;
            }
        }

        return cleaned.Length == 0 ? null : cleaned.ToString();
    }

    private static string? FindMessage(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        // Two shapes seen in the wild: {"message": "..."} and {"error": "..."}.
        if (Json.String(root, "message") is { Length: > 0 } message)
        {
            return message;
        }

        if (Json.String(root, "error") is { Length: > 0 } error)
        {
            return error;
        }

        if (!root.TryGetProperty("errors", out var errors))
        {
            return null;
        }

        // Two more: {"errors": [{"title": "..."}]} and {"errors": {"message": "..."}}.
        if (errors.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in errors.EnumerateArray())
            {
                return item.ValueKind == JsonValueKind.String
                    ? item.GetString()
                    : Json.String(item, "title") ?? Json.String(item, "message") ?? Json.String(item, "detail");
            }

            return null;
        }

        return Json.String(errors, "message");
    }
}

/// <summary>Small helpers for reading provider JSON without trusting its shape.</summary>
internal static class Json
{
    /// <summary>The named property as text (strings and numbers), or null.</summary>
    internal static string? String(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    /// <summary>The named property when it is an object.</summary>
    internal static bool TryObject(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(name, out value)
            && value.ValueKind == JsonValueKind.Object)
        {
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>The items of the named array property, or nothing.</summary>
    internal static IEnumerable<JsonElement> Items(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                yield return item;
            }
        }
    }
}
