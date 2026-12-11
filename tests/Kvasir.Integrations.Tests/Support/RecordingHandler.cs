using System.Net;
using System.Text;

namespace Kvasir.Integrations.Tests.Support;

/// <summary>What one outgoing request looked like when it reached the handler.</summary>
internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Authorization, string? Accept, string? Body);

/// <summary>
/// A stand-in for the network. It records every request and answers from a queue, so tests can
/// say exactly what was sent and how many times. A request with nothing queued fails the test.
/// </summary>
internal sealed class RecordingHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _answers = new();

    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>When set, answers every request once the queue is empty.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage>? Fallback { get; set; }

    public RecordingHandler Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        Answer((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }));

    public RecordingHandler Status(HttpStatusCode status, string? body = null, string mediaType = "application/json") =>
        Answer((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body ?? string.Empty, Encoding.UTF8, mediaType),
        }));

    public RecordingHandler Redirect(string location, HttpStatusCode status = HttpStatusCode.Found) =>
        Answer((_, _) =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.Location = new Uri(location);
            return Task.FromResult(response);
        });

    public RecordingHandler Throws(Exception exception) => Answer((_, _) => Task.FromException<HttpResponseMessage>(exception));

    /// <summary>Never answers; ends only when the request is cancelled.</summary>
    public RecordingHandler Hangs() =>
        Answer(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable.");
        });

    public RecordingHandler Answer(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer)
    {
        _answers.Enqueue(answer);
        return this;
    }

    public HttpClient CreateClient() => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            request.Headers.Accept.ToString(),
            body));

        if (_answers.TryDequeue(out var answer))
        {
            return await answer(request, cancellationToken);
        }

        return Fallback?.Invoke(request)
            ?? throw new InvalidOperationException($"The client sent a request the test did not expect: {request.Method} {request.RequestUri}");
    }
}
