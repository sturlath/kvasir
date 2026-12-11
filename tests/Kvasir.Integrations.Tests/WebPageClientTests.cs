using System.Net;
using System.Text;
using Kvasir.Integrations.Tests.Support;
using Kvasir.Integrations.Web;
using Shouldly;

namespace Kvasir.Integrations.Tests;

/// <summary>
/// The reader of public web pages: one GET to the address the user pasted, nothing followed,
/// nothing sent for an address the guard refuses, and only text kept.
/// </summary>
public sealed class WebPageClientTests
{
    private static readonly Uri Guide = new("https://example.org/guide");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RecordingHandler Page(string body, string mediaType = "text/html", HttpStatusCode status = HttpStatusCode.OK) =>
        new RecordingHandler().Status(status, body, mediaType);

    private static async Task<IntegrationException> FailsAsync(RecordingHandler handler, Uri? address = null, int maxChars = 10_000)
    {
        var client = new WebPageClient(handler.CreateClient());
        return await Should.ThrowAsync<IntegrationException>(() => client.ReadAsync(address ?? Guide, maxChars, Ct));
    }

    [Fact]
    public async Task A_page_is_read_once_as_text_with_its_title_and_without_scripts_or_menus()
    {
        var handler = Page("""
            <html><head><title> Weighing guide </title><style>p { color: red }</style></head>
            <body>
              <header>Site name</header><nav><a href="/">Home</a></nav>
              <script>alert("hi")</script>
              <h1>Weighing</h1><p>Operators weigh each crate <b>twice</b>.</p>
              <footer>Contact us</footer>
            </body></html>
            """);
        var client = new WebPageClient(handler.CreateClient());

        var page = await client.ReadAsync(Guide, 10_000, Ct);

        page.Title.ShouldBe("Weighing guide");
        page.Text.ShouldContain("Operators weigh each crate twice.");
        page.Text.ShouldNotContain("alert");
        page.Text.ShouldNotContain("Home");
        page.Text.ShouldNotContain("Site name");
        page.Text.ShouldNotContain("Contact us");
        page.Text.ShouldNotContain("color");
        page.Truncated.ShouldBeFalse();
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.ShouldBe(Guide);
        request.Authorization.ShouldBeNull("no credentials go to a public page");
        request.Body.ShouldBeNull();
    }

    [Fact]
    public async Task The_request_says_it_is_Kvasir_and_asks_for_text()
    {
        string? userAgent = null;
        var handler = new RecordingHandler().Answer((request, _) =>
        {
            userAgent = request.Headers.UserAgent.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("Plain words.", Encoding.UTF8, "text/plain") });
        });

        await new WebPageClient(handler.CreateClient()).ReadAsync(Guide, 10_000, Ct);

        userAgent.ShouldBe("Kvasir/1.0");
        handler.Requests.Single().Accept.ShouldStartWith("text/html");
    }

    [Fact]
    public async Task A_plain_text_page_is_named_after_its_address_and_cut_to_the_limit()
    {
        var handler = Page("Most parcels fit the small locker. The rest go to the counter.", "text/plain");

        var page = await new WebPageClient(handler.CreateClient()).ReadAsync(Guide, 20, Ct);

        page.Title.ShouldBe("https://example.org/guide");
        page.Text.ShouldBe("Most parcels fit the");
        page.Truncated.ShouldBeTrue();
    }

    [Fact]
    public async Task A_page_in_another_character_set_is_decoded()
    {
        var handler = new RecordingHandler().Answer((_, _) =>
        {
            var content = new ByteArrayContent(Encoding.Latin1.GetBytes("<p>Café opening hours</p>"));
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html") { CharSet = "iso-8859-1" };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });

        var page = await new WebPageClient(handler.CreateClient()).ReadAsync(Guide, 10_000, Ct);

        page.Text.ShouldBe("Café opening hours");
    }

    [Theory]
    [InlineData("https://example.org/new-guide", "That page moved to https://example.org/new-guide. Paste that link instead.")]
    [InlineData("https://example.org/a/../moved", "That page moved to https://example.org/moved. Paste that link instead.")]
    public async Task A_page_that_moved_is_not_followed_and_the_new_link_is_named(string location, string message)
    {
        var handler = new RecordingHandler().Redirect(location, HttpStatusCode.MovedPermanently);

        var ex = await FailsAsync(handler);

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        ex.Message.ShouldBe(message);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, IntegrationFailure.Unauthorized, "That page needs a sign-in")]
    [InlineData(HttpStatusCode.Forbidden, IntegrationFailure.Forbidden, "That page needs a sign-in")]
    [InlineData(HttpStatusCode.NotFound, IntegrationFailure.NotFound, "There is no page at that link.")]
    [InlineData(HttpStatusCode.Gone, IntegrationFailure.NotFound, "There is no page at that link.")]
    [InlineData(HttpStatusCode.TooManyRequests, IntegrationFailure.RateLimited, "That site asked Kvasir to slow down.")]
    [InlineData(HttpStatusCode.BadGateway, IntegrationFailure.Failed, "That site answered with an error (502).")]
    public async Task An_error_from_the_site_is_said_in_plain_words(HttpStatusCode status, IntegrationFailure failure, string start)
    {
        var ex = await FailsAsync(Page("<p>Sorry</p>", status: status));

        ex.Failure.ShouldBe(failure);
        ex.Message.ShouldStartWith(start);
    }

    [Theory]
    [InlineData("application/pdf")]
    [InlineData("application/json")]
    [InlineData("image/png")]
    public async Task A_link_to_something_that_is_not_a_text_page_is_refused(string mediaType)
    {
        var ex = await FailsAsync(Page("%PDF-1.7", mediaType));

        ex.Message.ShouldStartWith("That link isn't a web page Kvasir can read as text.");
    }

    [Fact]
    public async Task A_page_that_says_it_is_larger_than_2_MB_is_not_read()
    {
        var ex = await FailsAsync(Page(new string('a', WebPageClient.MaxBytes + 1), "text/plain"));

        ex.Message.ShouldStartWith("That page is larger than 2 MB");
    }

    [Fact]
    public async Task A_page_that_keeps_sending_past_2_MB_is_stopped()
    {
        var handler = new RecordingHandler().Answer((_, _) =>
        {
            var content = new StreamContent(new EndlessStream());
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });

        var ex = await FailsAsync(handler);

        ex.Message.ShouldStartWith("That page is larger than 2 MB");
    }

    [Fact]
    public async Task A_page_with_no_text_says_so()
    {
        var ex = await FailsAsync(Page("<html><body><div id=\"app\"></div><script>start()</script></body></html>"));

        ex.Message.ShouldStartWith("Kvasir found no text on that page.");
    }

    [Theory]
    [InlineData("http://example.org/guide")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://localhost/")]
    [InlineData("https://[::1]/")]
    [InlineData("https://example.org:8080/")]
    public async Task A_link_the_guard_refuses_sends_nothing(string link)
    {
        var handler = new RecordingHandler();

        var ex = await FailsAsync(handler, new Uri(link));

        ex.Failure.ShouldBe(IntegrationFailure.Blocked);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_site_that_cannot_be_reached_says_so()
    {
        var ex = await FailsAsync(new RecordingHandler().Throws(new HttpRequestException("No such host is known.")));

        ex.Failure.ShouldBe(IntegrationFailure.Network);
        ex.Message.ShouldBe("Kvasir couldn't reach that site. Check the link, or try again later.");
    }

    [Theory]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://[::1]/")]
    [InlineData("https://localhost/")]
    [InlineData("https://10.0.0.1/")]
    public async Task The_connection_itself_is_refused_for_an_address_that_is_not_public(string link)
    {
        // The guard at connect time, without the reader's own check in front of it: a name that
        // resolves to this computer or a private network is never connected to.
        using var http = new HttpClient(WebPageClient.CreateHandler());

        var ex = await Should.ThrowAsync<HttpRequestException>(() => http.GetAsync(new Uri(link), Ct));

        Unwrap(ex).OfType<WebPageClient.PrivateAddressException>().ShouldHaveSingleItem();
    }

    private static IEnumerable<Exception> Unwrap(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            yield return e;
        }
    }

    /// <summary>A body that never ends and has no length, as a page sent in chunks.</summary>
    private sealed class EndlessStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)'a', offset, count);
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
