using System.Net;
using System.Text;

namespace Gist.Api.Tests.TestSupport;

internal sealed class MockHttpHandler : HttpMessageHandler
{
    internal bool FailBeforeFirstSend { get; init; }

    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responses = new();
    private readonly List<RecordedRequest> _requests = [];
    private readonly object _gate = new();

    internal IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToArray();
            }
        }
    }

    internal int RequestCount
    {
        get
        {
            lock (_gate)
            {
                return _requests.Count;
            }
        }
    }

    internal MockHttpHandler Enqueue(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> action)
    {
        lock (_gate)
        {
            _responses.Enqueue(action);
        }

        return this;
    }

    internal MockHttpHandler EnqueueResponse(HttpStatusCode status, string body = "", Action<HttpResponseMessage>? configure = null)
        => EnqueueResponseBytes(status, Encoding.UTF8.GetBytes(body), configure);

    internal MockHttpHandler EnqueueResponseBytes(HttpStatusCode status, byte[] body, Action<HttpResponseMessage>? configure = null)
    {
        return Enqueue((request, cancellationToken) =>
        {
            var response = new HttpResponseMessage(status)
            {
                Content = new ByteArrayContent(body),
            };
            configure?.Invoke(response);
            return Task.FromResult(response);
        });
    }

    internal MockHttpHandler EnqueueJson(HttpStatusCode status, string json, Action<HttpResponseMessage>? configure = null)
        => EnqueueResponse(status, json, configure);

    internal MockHttpHandler EnqueueException(Exception exception)
    {
        return Enqueue((request, cancellationToken) => Task.FromException<HttpResponseMessage>(exception));
    }

    internal MockHttpHandler EnqueueException(Func<Exception> factory)
    {
        return Enqueue((request, cancellationToken) => Task.FromException<HttpResponseMessage>(factory()));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        byte[] body = request.Content is null || (FailBeforeFirstSend && RequestCount == 0)
            ? []
            : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var recorded = new RecordedRequest(
            request.Method,
            request.RequestUri!,
            request.RequestUri!.ToString(),
            request.RequestUri!.OriginalString,
            CaptureHeaders(request.Headers),
            request.Content is null ? new Dictionary<string, string>() : CaptureHeaders(request.Content.Headers),
            body);
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> action;
        lock (_gate)
        {
            _requests.Add(recorded);
            if (_responses.Count == 0)
            {
                throw new InvalidOperationException($"Unexpected HTTP request {request.Method} {request.RequestUri}");
            }

            action = _responses.Dequeue();
        }

        return await action(request, cancellationToken).ConfigureAwait(false);
    }

    private static Dictionary<string, string> CaptureHeaders(IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IEnumerable<string>> header in headers)
        {
            string separator = header.Key.Equals("User-Agent", StringComparison.OrdinalIgnoreCase) ? " " : ", ";
            result[header.Key] = string.Join(separator, header.Value);
        }

        return result;
    }
}

internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri RequestUri,
    string Url,
    string OriginalString,
    IReadOnlyDictionary<string, string> Headers,
    IReadOnlyDictionary<string, string> ContentHeaders,
    byte[] Body)
{
    internal string BodyText => Encoding.UTF8.GetString(Body);

    internal string? Header(string name) => Headers.TryGetValue(name, out string? value) ? value : null;

    internal string? ContentHeader(string name) => ContentHeaders.TryGetValue(name, out string? value) ? value : null;
}

internal static class TestClientFactory
{
    internal static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) Create(
        string token = "tok",
        GistClientOptions? options = null,
        MockHttpHandler? handler = null)
    {
        handler ??= new MockHttpHandler();
        var httpClient = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        var client = new GistClient(token, httpClient, options ?? new GistClientOptions());
        return (client, handler, httpClient);
    }

    internal static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateWithHooks(
        string token,
        GistClientOptions options,
        MockHttpHandler handler,
        TransportHooks hooks)
    {
        var httpClient = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        var client = new GistClient(token, httpClient, options, hooks, ownsHttpClient: false);
        return (client, handler, httpClient);
    }

    internal static GistClient CreateOwnedWithHooks(
        string token,
        GistClientOptions options,
        TransportHooks hooks)
        => new(token, httpClient: null, options, hooks, ownsHttpClient: true);
}

