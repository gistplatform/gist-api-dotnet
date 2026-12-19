using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class ClientTokenInfoTests
{
    private const string TokenInfoBody = """{"workspace_id":"abc","token_type":"api_key","expires_in":0}""";

    [Fact]
    [Trait("Case", "CORE-004")]
    [Trait("Operation", "client.token_info")]
    public async Task NormalizesTokensWithOrWithoutBearerPrefix()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        foreach (string token in new[] { "tok", "Bearer tok", "bearer  tok" })
        {
            handler.EnqueueResponse(HttpStatusCode.OK, TokenInfoBody);
            using var client = new GistClient(token, httpClient);
            await client.TokenInfoAsync();
        }

        Assert.Equal(3, handler.Requests.Count);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.getgist.com/token/info", request.Url);
            Assert.Equal("Bearer tok", request.Header("Authorization"));
        });
    }

    [Fact]
    [Trait("Case", "CORE-007")]
    [Trait("Operation", "client.token_info")]
    public async Task SendsRequestsUsingBaseUrlWithOrWithoutTrailingSlash()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        int previous = 0;
        foreach (string baseUrl in new[] { "https://example.test/", "https://example.test" })
        {
            handler.EnqueueResponse(HttpStatusCode.OK, TokenInfoBody);
            using var client = new GistClient("tok", httpClient, new GistClientOptions { BaseUrl = baseUrl });
            await client.TokenInfoAsync();

            Assert.Equal(previous + 1, handler.RequestCount);
            Assert.Equal("https://example.test/token/info", handler.Requests[previous].Url);
            previous = handler.RequestCount;
        }
    }

    [Fact]
    [Trait("Case", "CORE-017")]
    [Trait("Operation", "client.token_info")]
    public async Task TokenInfoGetsTokenInfoAndReturnsWholeBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, TokenInfoBody);
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.TokenInfoAsync();

        Assert.True(result.HasValue);
        Assert.Equal(TokenInfoBody, result.Value.GetRawText());
        Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal("https://api.getgist.com/token/info", handler.Requests[0].Url);
    }

    [Fact]
    [Trait("Case", "CORE-018")]
    [Trait("Operation", "client.token_info")]
    public async Task TokenInfoRaisesUnprocessableEntityForHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(() => client.TokenInfoAsync());

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
    }

    [Fact]
    [Trait("Case", "CORE-019")]
    [Trait("Operation", "client.token_info")]
    public async Task RequestsSendAcceptAndUserAgentHeadersWithNoContentTypeOnGet()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, TokenInfoBody);
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        await client.TokenInfoAsync();

        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Equal($"gist-api-dotnet/1.0.0 dotnet/{Environment.Version}", request.Header("User-Agent"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    public async Task ClientRequestsPreserveBaseUrlPathPrefix()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, TokenInfoBody);
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient, new GistClientOptions { BaseUrl = "https://example.test/api/" });

        await client.TokenInfoAsync();

        Assert.Equal("https://example.test/api", client.BaseUrl);
        Assert.Equal("https://example.test/api/token/info", Assert.Single(handler.Requests).Url);
    }

    [Fact]
    public async Task ConcurrentClientsIsolateAuthorizationAndInjectedClientHeaders()
    {
        var handler = new MockHttpHandler();
        var bothArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int started = 0;
        async Task<HttpResponseMessage> WaitAndRespond(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref started) == 2)
            {
                bothArrived.TrySetResult();
            }

            await bothArrived.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(TokenInfoBody),
            };
        }

        handler.Enqueue(WaitAndRespond).Enqueue(WaitAndRespond);
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation("X-Caller", "keep");
        using var clientA = new GistClient("tok-a", httpClient, new GistClientOptions { BaseUrl = "https://a.test" });
        using var clientB = new GistClient("tok-b", httpClient, new GistClientOptions { BaseUrl = "https://b.test" });

        await Task.WhenAll(clientA.TokenInfoAsync(), clientB.TokenInfoAsync());

        Assert.Equal(2, handler.RequestCount);
        Assert.Equal("Bearer tok-a", handler.Requests.Single(r => r.Url == "https://a.test/token/info").Header("Authorization"));
        Assert.Equal("Bearer tok-b", handler.Requests.Single(r => r.Url == "https://b.test/token/info").Header("Authorization"));
        Assert.Equal("keep", Assert.Single(httpClient.DefaultRequestHeaders.GetValues("X-Caller")));
        Assert.False(httpClient.DefaultRequestHeaders.Contains("Authorization"));
        Assert.False(httpClient.DefaultRequestHeaders.Contains("Accept"));
        Assert.False(httpClient.DefaultRequestHeaders.Contains("User-Agent"));
    }

    [Fact]
    public async Task CallerCancellationBeforeRequestPropagatesWithoutIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.TokenInfoAsync(cancellation.Token));

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task CallerCancellationDuringIoPropagatesWithoutRetry()
    {
        var handler = new MockHttpHandler();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Enqueue(async (request, cancellationToken) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient, new GistClientOptions { MaxRetries = 2 });
        using var cancellation = new CancellationTokenSource();

        Task<JsonElement?> task = client.TokenInfoAsync(cancellation.Token);
        await entered.Task;
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task ReadTimeoutCancelsResponseAndWrapsTimeoutException()
    {
        var handler = new MockHttpHandler();
        handler.Enqueue(async (request, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient(
            "tok",
            httpClient,
            new GistClientOptions
            {
                ReadTimeout = TimeSpan.FromMilliseconds(100),
                MaxRetries = 0,
            });

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => client.TokenInfoAsync());

        Assert.IsAssignableFrom<TimeoutException>(error.InnerException);
        Assert.Contains("TimeoutException", error.Message);
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task DisposingClientDoesNotDisposeInjectedHttpClient()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, TokenInfoBody)
            .EnqueueResponse(HttpStatusCode.OK, TokenInfoBody);
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var client = new GistClient("tok", httpClient);

        await client.TokenInfoAsync();
        client.Dispose();

        using HttpResponseMessage response = await httpClient.GetAsync("https://example.test/after");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal("https://example.test/after", handler.Requests[1].Url);
    }
}
