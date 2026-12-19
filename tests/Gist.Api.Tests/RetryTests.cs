using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class RetryTests
{
    private static readonly Dictionary<string, object?> EmptyBody = new();

    private static TestClientScope Scope(
        MockHttpHandler handler,
        TestHooks hooks,
        int maxRetries = 2)
    {
        return new TestClientScope(handler, new GistClientOptions { MaxRetries = maxRetries }, hooks.Build());
    }

    private static HttpRequestException HttpError(
        string message,
        HttpRequestError error,
        Exception? inner = null)
    {
        return new HttpRequestException(error, message, inner ?? new Exception(message));
    }

    private static Dictionary<string, object?> ContactBody()
        => new() { ["email"] = "a@example.com" };

    private static Task<JsonElement?> SendWriteAsync(GistClient client, string verb)
    {
        return verb switch
        {
            "post" => client.PostAsync("/contacts", EmptyBody),
            "patch" => client.PatchAsync("/contacts/1", EmptyBody, envelope: "contact"),
            "delete" => client.DeleteAsync("/contacts/1"),
            _ => throw new ArgumentOutOfRangeException(nameof(verb)),
        };
    }

    [Fact]
    public async Task NeverReplayWriteAfterBodySentEvenWithUnreachableSocket()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => HttpError("lost connection", HttpRequestError.ConnectionError,
                new SocketException((int)SocketError.HostUnreachable)))
            .EnqueueResponse(HttpStatusCode.OK, "{}");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        await Assert.ThrowsAsync<ConnectionException>(() => scope.Client.PostAsync("/contacts", EmptyBody));
        Assert.Single(handler.Requests);
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Case", "CORE-106")]
    public async Task PostRetries429AfterOnePause()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Slow down"}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"ok":true}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.PostAsync("/contacts", ContactBody());

        Assert.Equal("""{"ok":true}""", result!.Value.GetRawText());
        Assert.Equal(new[] { 1.0 }, hooks.Pauses);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("""{"email":"a@example.com"}""", request.BodyText);
        });
    }

    [Fact]
    [Trait("Case", "CORE-107")]
    public async Task RateLimitResetHeaderWaitsUntilResetAt()
    {
        var hooks = new TestHooks { Now = DateTimeOffset.FromUnixTimeSeconds(1800000000) };
        long resetEpoch = hooks.Now.ToUnixTimeSeconds() + 5;
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.TooManyRequests,
                """{"message":"Slow down"}""",
                response => response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", resetEpoch.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .EnqueueResponse(HttpStatusCode.OK, "{}");
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.GetAsync("/contacts");

        Assert.Equal("{}", result!.Value.GetRawText());
        Assert.Single(hooks.Pauses);
        Assert.InRange(hooks.Pauses[0], 4.0, 6.0);
    }

    [Fact]
    [Trait("Case", "CORE-108")]
    public async Task RateLimitResetWaitIsClampedToTenSeconds()
    {
        var hooks = new TestHooks { Now = DateTimeOffset.FromUnixTimeSeconds(1800000000) };
        long resetEpoch = hooks.Now.ToUnixTimeSeconds() + 60;
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.TooManyRequests,
                """{"message":"Slow down"}""",
                response => response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", resetEpoch.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .EnqueueResponse(HttpStatusCode.OK, "{}");
        using var scope = Scope(handler, hooks);

        await scope.Client.GetAsync("/contacts");

        Assert.Equal(new[] { 10.0 }, hooks.Pauses);
    }

    [Fact]
    [Trait("Case", "CORE-109")]
    public async Task RateLimitResetInPastUsesHeaderlessFallback()
    {
        var hooks = new TestHooks { Now = DateTimeOffset.FromUnixTimeSeconds(1800000000) };
        long resetEpoch = hooks.Now.ToUnixTimeSeconds() - 30;
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.TooManyRequests,
                """{"message":"Slow down"}""",
                response => response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", resetEpoch.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .EnqueueResponse(HttpStatusCode.OK, "{}");
        using var scope = Scope(handler, hooks);

        await scope.Client.GetAsync("/contacts");

        Assert.Equal(new[] { 1.0 }, hooks.Pauses);
    }

    [Fact]
    [Trait("Case", "CORE-110")]
    public async Task ConnectionBackoffIsCappedAtTenSeconds()
    {
        var handler = new MockHttpHandler();
        for (int i = 0; i < 7; i++)
        {
            handler.EnqueueException(() => HttpError("connection timeout", HttpRequestError.ConnectionError, new TimeoutException("connection timeout")));
        }

        var hooks = new TestHooks { Jitter = 0.25 };
        using var scope = Scope(handler, hooks, maxRetries: 6);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.GetAsync("/teams"));

        Assert.Equal(7, handler.Requests.Count);
        Assert.Equal(6, hooks.Pauses.Count);
        Assert.All(hooks.Pauses, pause => Assert.InRange(pause, 0.0, 10.0));
        Assert.Equal(10.0, hooks.Pauses[^1]);
        Assert.IsType<HttpRequestException>(error.InnerException);
    }

    [Fact]
    [Trait("Case", "CORE-111")]
    public async Task RateLimitWithoutResetUsesExponentialBackoff()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Slow down"}""")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Slow down"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{}");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.GetAsync("/contacts");

        Assert.Equal("{}", result!.Value.GetRawText());
        Assert.Equal(new[] { 1.0, 2.0 }, hooks.Pauses);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-112")]
    public async Task GetRetries503AndSucceeds()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Unavailable"}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"teams":[]}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.GetAsync("/teams");

        Assert.Equal("""{"teams":[]}""", result!.Value.GetRawText());
        Assert.Single(hooks.Pauses);
        Assert.InRange(hooks.Pauses[0], 0.5, 0.625);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-113")]
    public async Task GetRetries502503And504WithSameBackoff()
    {
        var handler = new MockHttpHandler();
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        foreach (int status in new[] { 502, 503, 504 })
        {
            handler.EnqueueResponse((HttpStatusCode)status, string.Empty);
            handler.EnqueueResponse(HttpStatusCode.OK, "{}");

            JsonElement? result = await scope.Client.GetAsync($"/retry-{status}");

            Assert.Equal("{}", result!.Value.GetRawText());
        }

        Assert.Equal(3, hooks.Pauses.Count);
        Assert.All(hooks.Pauses, pause => Assert.InRange(pause, 0.5, 0.625));
    }

    [Fact]
    [Trait("Case", "CORE-114")]
    public async Task PostDoesNotRetry503()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Unavailable"}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ServerException error = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.PostAsync("/contacts", EmptyBody));

        Assert.Equal(503, error.Status);
        Assert.Equal("Unavailable", error.Message);
        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-115")]
    public async Task GetRetriesReadTimeoutAndSucceeds()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => new TimeoutException("read timeout"))
            .EnqueueResponse(HttpStatusCode.OK, """{"teams":[]}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.GetAsync("/teams");

        Assert.Equal("""{"teams":[]}""", result!.Value.GetRawText());
        Assert.Single(hooks.Pauses);
        Assert.InRange(hooks.Pauses[0], 0.5, 0.625);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-116")]
    public async Task PostRaisesConnectionExceptionImmediatelyForReadTimeout()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => new TimeoutException("read timeout"));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.PostAsync("/contacts", EmptyBody));

        Assert.IsType<TimeoutException>(error.InnerException);
        Assert.Equal("read timeout", error.InnerException!.Message);
        Assert.Equal("System.TimeoutException: read timeout", error.Message);
        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-117")]
    public async Task PostRetriesConnectionTimeoutDuringConnect()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) =>
            Task.FromResult<byte[]?>(LoopbackServer.Response(200, body: """{"ok":true}""")));
        int connectAttempts = 0;
        using var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromMilliseconds(100),
            ConnectCallback = async (context, cancellationToken) =>
            {
                if (Interlocked.Increment(ref connectAttempts) == 1)
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                }

                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(context.DnsEndPoint, cancellationToken).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var hooks = new TestHooks();
        using var client = new GistClient(
            "tok",
            httpClient,
            new GistClientOptions
            {
                BaseUrl = server.BaseUrl,
                OpenTimeout = TimeSpan.FromMilliseconds(100),
                MaxRetries = 2,
            },
            hooks.Build(),
            ownsHttpClient: false);

        JsonElement? result = await client.PostAsync("/contacts", EmptyBody);

        Assert.Equal("""{"ok":true}""", result!.Value.GetRawText());
        Assert.Equal(2, connectAttempts);
        LoopbackRequest request = Assert.Single(server.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("{}", Encoding.UTF8.GetString(request.Body));
        Assert.Single(hooks.Pauses);
        Assert.InRange(hooks.Pauses[0], 0.5, 0.625);
    }

    [Fact]
    [Trait("Case", "CORE-118")]
    public async Task TlsCertificateVerificationFailureDuringConnectIsNotRetried()
    {
        var handler = new MockHttpHandler { FailBeforeFirstSend = true }
            .EnqueueException(() => HttpError(
                "certificate verify failed",
                HttpRequestError.SecureConnectionError,
                new System.Security.Authentication.AuthenticationException("certificate verify failed")));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.GetAsync("/teams"));

        var cause = Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal(HttpRequestError.SecureConnectionError, cause.HttpRequestError);
        Assert.Contains("certificate verify failed", error.Message, StringComparison.Ordinal);
        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-119")]
    public async Task PostRetriesConnectPhaseHostUnreachable()
    {
        var handler = new MockHttpHandler { FailBeforeFirstSend = true }
            .EnqueueException(() => HttpError("host unreachable", HttpRequestError.ConnectionError, new SocketException((int)SocketError.HostUnreachable)))
            .EnqueueResponse(HttpStatusCode.OK, """{"ok":true}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.PostAsync("/contacts", EmptyBody);

        Assert.Equal("""{"ok":true}""", result!.Value.GetRawText());
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(hooks.Pauses);
        Assert.InRange(hooks.Pauses[0], 0.5, 0.625);
    }

    [Fact]
    [Trait("Case", "CORE-120")]
    public async Task PostRaisesConnectionExceptionImmediatelyForRequestPhaseHostUnreachable()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => HttpError("host unreachable", HttpRequestError.Unknown, new SocketException((int)SocketError.HostUnreachable)));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.PostAsync("/contacts", EmptyBody));

        var cause = Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal("System.Net.Http.HttpRequestException: host unreachable", error.Message);
        Assert.NotNull(cause.InnerException);
        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-121")]
    public async Task MalformedHttpResponseDuringRequestIsWrappedAsConnectionException()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => HttpError("bad response", HttpRequestError.InvalidResponse, new IOException("bad response")));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.PostAsync("/contacts", EmptyBody));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal("bad response", error.InnerException!.Message);
        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-122")]
    public async Task DecompressionErrorDuringRequestIsWrappedAsConnectionException()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => HttpError("data error", HttpRequestError.Unknown, new InvalidDataException("data error")));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.PostAsync("/contacts", EmptyBody));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal("data error", error.InnerException!.Message);
        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-123")]
    public async Task BinarySuccessBodyWithInvalidUtf8BytesIsScrubbed()
    {
        byte[] response = [.. Encoding.UTF8.GetBytes("{\"teams\":[{\"name\":\"a"), 0xFF, .. Encoding.UTF8.GetBytes("b\"}]}")];
        var handler = new MockHttpHandler().EnqueueResponseBytes(HttpStatusCode.OK, response);
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.GetAsync("/teams");

        string? name = result!.Value.GetProperty("teams")[0].GetProperty("name").GetString();
        Assert.Equal("a\uFFFDb", name);
    }

    [Fact]
    [Trait("Case", "CORE-124")]
    public async Task FailureClosingConnectionDoesNotDiscardResponse()
    {
        byte[] responseBody = Encoding.UTF8.GetBytes("""{"contact":{"id":1}}""");
        var handler = new MockHttpHandler().Enqueue(
            (request, cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new ThrowingDisposeContent(responseBody),
            }));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.PostAsync("/contacts", EmptyBody);

        Assert.Equal("""{"contact":{"id":1}}""", result!.Value.GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-125")]
    public async Task GetRetriesTlsErrorDuringRequest()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => HttpError("unexpected eof", HttpRequestError.Unknown, new IOException("unexpected eof")))
            .EnqueueResponse(HttpStatusCode.OK, """{"teams":[]}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.GetAsync("/teams");

        Assert.Equal("""{"teams":[]}""", result!.Value.GetRawText());
        Assert.Single(hooks.Pauses);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-126")]
    public async Task MaxRetriesZeroNeverPausesOrRetries()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, string.Empty);
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks, maxRetries: 0);

        await Assert.ThrowsAsync<ServerException>(() => scope.Client.GetAsync("/teams"));

        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-127")]
    public async Task ExhaustedRetriesRaiseLastErrorAfterMaxRetriesPlusOneRequests()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Still unavailable"}""")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Still unavailable"}""")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Still unavailable"}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ServerException error = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.GetAsync("/teams"));

        Assert.Equal("Still unavailable", error.Message);
        Assert.Equal(2, hooks.Pauses.Count);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-128")]
    public async Task ExhaustedRetriesWrapLastNetworkError()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => new TimeoutException("read timeout"))
            .EnqueueException(() => new TimeoutException("read timeout"))
            .EnqueueException(() => new TimeoutException("read timeout"));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.GetAsync("/teams"));

        Assert.IsType<TimeoutException>(error.InnerException);
        Assert.Equal(2, hooks.Pauses.Count);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-129")]
    public async Task GetDoesNotRetry500()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.InternalServerError, """{"error":"Something went wrong"}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ServerException error = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.GetAsync("/teams"));

        Assert.Equal("Something went wrong", error.Message);
        Assert.Empty(hooks.Pauses);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-130")]
    public async Task TimeoutIsWrappedAsConnectionExceptionWithCause()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => new TimeoutException("connection timeout"))
            .EnqueueException(() => new TimeoutException("connection timeout"))
            .EnqueueException(() => new TimeoutException("connection timeout"));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.GetAsync("/teams"));

        Assert.IsType<TimeoutException>(error.InnerException);
        Assert.Equal(2, hooks.Pauses.Count);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task MultipartUploadReplaysIdenticalBytesAcross429Retry()
    {
        byte[] data = [1, 2, 3];
        MultipartPayload payload = await GistClient.CreateUploadPayloadAsync(
            new MemoryStream(data, writable: false),
            filename: "photo.png",
            contentType: "image/png",
            cancellationToken: CancellationToken.None);
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Slow down"}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"asset":{"url":"x"}}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.PostMultipartAsync("/assets", payload, envelope: "asset", expect: "asset");

        Assert.Equal("""{"url":"x"}""", result!.Value.GetRawText());
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(new[] { 1.0 }, hooks.Pauses);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(payload.Body, request.Body);
            Assert.Equal($"multipart/form-data; boundary={payload.Boundary}", request.ContentHeader("Content-Type"));
        });
    }

    [Fact]
    public async Task CancellationDuringBackoffStopsWithoutAnotherRequest()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Slow down"}""");
        var delayEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hooks = new TestHooks
        {
            DelayOverride = (delay, cancellationToken) =>
            {
                delayEntered.TrySetResult();
                return new ValueTask(Task.Delay(Timeout.Infinite, cancellationToken));
            },
        };
        using var scope = Scope(handler, hooks);
        using var cancellation = new CancellationTokenSource();

        Task<JsonElement?> request = scope.Client.GetAsync("/contacts", cancellationToken: cancellation.Token);
        await delayEntered.Task;
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.Single(handler.Requests);
        Assert.Empty(hooks.Pauses);
    }

    [Theory]
    [InlineData("post", "generic")]
    [InlineData("post", "reset")]
    [InlineData("patch", "reset")]
    [InlineData("delete", "generic")]
    public async Task AmbiguousConnectionErrorIsNotRetriedForWrites(string verb, string failureKind)
    {
        Func<Exception> errorFactory = failureKind == "reset"
            ? () => HttpError(
                "connection timeout during connect",
                HttpRequestError.ConnectionError,
                new SocketException((int)SocketError.ConnectionReset))
            : () => HttpError("connection refused during connect", HttpRequestError.ConnectionError);
        var handler = new MockHttpHandler()
            .EnqueueException(errorFactory)
            .EnqueueException(errorFactory)
            .EnqueueException(errorFactory);
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => SendWriteAsync(scope.Client, verb));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Single(handler.Requests);
        Assert.Empty(hooks.Pauses);
    }

    [Theory]
    [InlineData("post", "connection")]
    [InlineData("patch", "name")]
    [InlineData("delete", "connection")]
    public async Task ResponseContentFailureIsPostConnectForWrites(string verb, string failureKind)
    {
        Func<Exception> errorFactory = failureKind == "name"
            ? () => HttpError(
                "name resolution failed while reading",
                HttpRequestError.NameResolutionError,
                new SocketException((int)SocketError.HostNotFound))
            : () => HttpError(
                "connection reset while reading",
                HttpRequestError.ConnectionError,
                new IOException("reset"));
        var handler = new MockHttpHandler();
        for (int i = 0; i < 3; i++)
        {
            handler.Enqueue((request, cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new FailingResponseContent(errorFactory),
            }));
        }

        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => SendWriteAsync(scope.Client, verb));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Single(handler.Requests);
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    public async Task GetRetriesConnectionErrorWhileReadingResponseContentWithinBudget()
    {
        var handler = new MockHttpHandler();
        for (int i = 0; i < 3; i++)
        {
            handler.Enqueue((request, cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new FailingResponseContent(() => HttpError(
                    "connection reset while reading",
                    HttpRequestError.ConnectionError,
                    new IOException("reset"))),
            }));
        }

        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.GetAsync("/teams"));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, hooks.Pauses.Count);
        Assert.InRange(hooks.Pauses[0], 0.5, 0.625);
        Assert.InRange(hooks.Pauses[1], 1.0, 1.25);
    }

    [Fact]
    public async Task GetRetriesAmbiguousConnectionFailuresExactlyMaxRetriesTimes()
    {
        var handler = new MockHttpHandler()
            .EnqueueException(() => HttpError(
                "reset",
                HttpRequestError.ConnectionError,
                new SocketException((int)SocketError.ConnectionReset)))
            .EnqueueException(() => HttpError("generic", HttpRequestError.ConnectionError))
            .EnqueueException(() => HttpError("generic", HttpRequestError.ConnectionError));
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.GetAsync("/teams"));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, hooks.Pauses.Count);
    }

    [Fact]
    public async Task PostRetriesDnsResolutionFailure()
    {
        var handler = new MockHttpHandler { FailBeforeFirstSend = true }
            .EnqueueException(() => HttpError(
                "name resolution failed",
                HttpRequestError.NameResolutionError,
                new SocketException((int)SocketError.HostNotFound)))
            .EnqueueResponse(HttpStatusCode.OK, """{"ok":true}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        JsonElement? result = await scope.Client.PostAsync("/contacts", EmptyBody);

        Assert.Equal("""{"ok":true}""", result!.Value.GetRawText());
        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(hooks.Pauses);
        Assert.InRange(hooks.Pauses[0], 0.5, 0.625);
    }

    [Fact]
    public async Task PostRetriesProvenConnectionRefusedUntilBudgetExhausted()
    {
        int connectAttempts = 0;
        using var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(5),
            ConnectCallback = (context, cancellationToken) =>
            {
                Interlocked.Increment(ref connectAttempts);
                throw new SocketException((int)SocketError.ConnectionRefused);
            },
        };
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var hooks = new TestHooks();
        using var client = new GistClient(
            "tok",
            httpClient,
            new GistClientOptions { BaseUrl = "http://127.0.0.1:1", MaxRetries = 2 },
            hooks.Build(),
            ownsHttpClient: false);

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => client.PostAsync("/contacts", EmptyBody));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal(3, connectAttempts);
        Assert.Equal(2, hooks.Pauses.Count);
        Assert.InRange(hooks.Pauses[0], 0.5, 0.625);
        Assert.InRange(hooks.Pauses[1], 1.0, 1.25);
    }
}
