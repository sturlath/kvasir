using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using AngleSharp.Html.Parser;

namespace Kvasir.Integrations.Web;

/// <summary>A public web page as text.</summary>
/// <param name="Title">The page's own title, or its address when it has none.</param>
/// <param name="Text">Plain text, never markup.</param>
/// <param name="Truncated">True when the page was longer than what was kept.</param>
public sealed record WebPage(string Title, string Text, bool Truncated);

/// <summary>Reads a public web page a user pasted a link to.</summary>
public interface IWebPageClient
{
    /// <summary>
    /// Reads the page once. Throws <see cref="IntegrationException"/> with a message for the user
    /// when it can't, and sends nothing for a link <see cref="WebAddress"/> refuses.
    /// </summary>
    Task<WebPage> ReadAsync(Uri address, int maxChars, CancellationToken cancellationToken);
}

/// <summary>
/// The one reader in Kvasir that builds a request from a link the user pasted. It only reads
/// public https pages: no redirects, no cookies, no credentials, a size and a time limit, and a
/// connection only to an address on the public internet (checked when it is made).
/// </summary>
public sealed class WebPageClient(HttpClient http) : IWebPageClient
{
    /// <summary>The most a page may weigh, in bytes.</summary>
    public const int MaxBytes = 2 * 1024 * 1024;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly HashSet<string> TextTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/html", "application/xhtml+xml", "text/plain", "text/markdown",
    };

    public async Task<WebPage> ReadAsync(Uri address, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!WebAddress.TryNormalize(address.OriginalString, out var checkedAddress, out var problem))
        {
            throw new IntegrationException(IntegrationFailure.Blocked, problem);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, checkedAddress);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Kvasir", "1.0"));
        request.Headers.Accept.ParseAdd("text/html, text/plain;q=0.9, text/markdown;q=0.9");
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            if (status is >= 300 and < 400)
            {
                var moved = response.Headers.Location is { } location ? new Uri(checkedAddress, location).ToString() : null;
                throw new IntegrationException(IntegrationFailure.Blocked, moved is null
                    ? "That page sends visitors somewhere else, and Kvasir doesn't follow that. Open it in your browser and paste the link you end up on."
                    : $"That page moved to {moved}. Paste that link instead.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new IntegrationException(Failure(response.StatusCode), status switch
                {
                    401 or 403 => "That page needs a sign-in, so Kvasir can't read it. Save it as a file and upload it instead.",
                    404 or 410 => "There is no page at that link.",
                    429 => "That site asked Kvasir to slow down. Try again in a minute.",
                    _ => $"That site answered with an error ({status}). Try again later.",
                });
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType is null || !TextTypes.Contains(mediaType))
            {
                throw new IntegrationException(IntegrationFailure.Failed,
                    "That link isn't a web page Kvasir can read as text. If it is a document, download it and upload the file.");
            }

            if (response.Content.Headers.ContentLength > MaxBytes)
            {
                throw TooLarge();
            }

            var body = await ReadCappedAsync(response.Content, timeout.Token).ConfigureAwait(false);
            var charset = response.Content.Headers.ContentType?.CharSet;
            var text = Decode(body, charset);
            return mediaType.Contains("html", StringComparison.OrdinalIgnoreCase)
                ? FromHtml(text, checkedAddress, maxChars)
                : Page(checkedAddress.ToString(), text, maxChars);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IntegrationException(IntegrationFailure.Timeout, "That page took too long to answer.");
        }
        catch (HttpRequestException ex) when (ex.InnerException is PrivateAddressException || ex.InnerException?.InnerException is PrivateAddressException)
        {
            throw new IntegrationException(IntegrationFailure.Blocked, WebAddress.PrivateAddress, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new IntegrationException(IntegrationFailure.Network, "Kvasir couldn't reach that site. Check the link, or try again later.", ex);
        }
    }

    /// <summary>
    /// A handler for the reader: the shared tool handler, plus a connection made only to a
    /// public address. The host is resolved here and every address checked, so a name that
    /// points inside a private network is refused even if it changes between checks.
    /// </summary>
    public static SocketsHttpHandler CreateHandler()
    {
        var handler = IntegrationHttp.CreateHandler();
        handler.UseProxy = false;
        handler.ConnectCallback = ConnectPubliclyAsync;
        return handler;
    }

    internal static async ValueTask<Stream> ConnectPubliclyAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        if (addresses.Length == 0 || addresses.Any(a => !WebAddress.IsPublic(a)))
        {
            throw new PrivateAddressException();
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    internal static WebPage FromHtml(string html, Uri address, int maxChars)
    {
        var document = new HtmlParser().ParseDocument(html);
        foreach (var hidden in document.QuerySelectorAll("script, style, noscript, template, svg, nav, header, footer").ToList())
        {
            hidden.Remove();
        }

        var title = document.Title?.Trim();
        var body = document.Body?.InnerHtml ?? html;
        return Page(string.IsNullOrWhiteSpace(title) ? address.ToString() : title, HtmlText.ToPlainText(body), maxChars);
    }

    private static WebPage Page(string title, string text, int maxChars)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            throw new IntegrationException(IntegrationFailure.Failed,
                "Kvasir found no text on that page. A page that is built by scripts in the browser can't be read; save it as a file and upload it instead.");
        }

        var truncated = text.Length > maxChars;
        return new WebPage(title.Length > 200 ? title[..200] : title, truncated ? text[..maxChars] : text, truncated);
    }

    private static async Task<byte[]> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                throw TooLarge();
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string Decode(byte[] body, string? charset)
    {
        try
        {
            return (charset is null ? Encoding.UTF8 : Encoding.GetEncoding(charset.Trim('"'))).GetString(body);
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8.GetString(body);
        }
    }

    private static IntegrationException TooLarge() =>
        new(IntegrationFailure.Failed, "That page is larger than 2 MB, so Kvasir didn't read it. Save the part you need as a file and upload it.");

    private static IntegrationFailure Failure(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => IntegrationFailure.Unauthorized,
        HttpStatusCode.Forbidden => IntegrationFailure.Forbidden,
        HttpStatusCode.NotFound or HttpStatusCode.Gone => IntegrationFailure.NotFound,
        HttpStatusCode.TooManyRequests => IntegrationFailure.RateLimited,
        _ => IntegrationFailure.Failed,
    };

    /// <summary>The host resolved to an address that isn't on the public internet.</summary>
    internal sealed class PrivateAddressException : IOException
    {
        public PrivateAddressException()
            : base(WebAddress.PrivateAddress)
        {
        }
    }
}
