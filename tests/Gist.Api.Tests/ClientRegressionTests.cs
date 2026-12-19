using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class ClientRegressionTests
{
    private const string TokenInfoBody = """{"workspace_id":"abc","token_type":"api_key","expires_in":0}""";

    private static T ReadPrivateField<T>(object target, string name)
    {
        for (Type? type = target.GetType(); type is not null; type = type.BaseType)
        {
            FieldInfo? field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field is not null)
            {
                return Assert.IsType<T>(field.GetValue(target));
            }
        }

        throw new InvalidOperationException($"Field {name} was not found on {target.GetType().FullName}");
    }

    private static HttpClient OwnedHttpClient(GistClient client)
        => ReadPrivateField<HttpClient>(client, "_httpClient");

    private static Task<JsonElement?> SendWriteAsync(GistClient client, string verb)
    {
        var body = new Dictionary<string, object?> { ["value"] = 1 };
        return verb switch
        {
            "post" => client.Contacts.CreateAsync(body),
            "patch" => client.Conversations.UpdateAsync(7, body),
            "delete" => client.Conversations.UntagAsync(7, body),
            _ => throw new ArgumentOutOfRangeException(nameof(verb)),
        };
    }

    [Fact]
    public async Task UseAfterDisposeThrowsObjectDisposedExceptionWithoutRequest()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var client = new GistClient("tok", httpClient);

        client.Dispose();
        client.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
        {
            _ = client.TokenInfoAsync();
        });
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => client.Contacts.CreateAsync(new Dictionary<string, object?>()));
        Assert.Equal(0, handler.RequestCount);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task DisposeOwnedClientTwiceReleasesLoopbackConnectionAndDisposesTransport()
    {
        byte[] responseBody = Encoding.UTF8.GetBytes(TokenInfoBody);
        byte[] response = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {responseBody.Length}\r\n\r\n{TokenInfoBody}");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var connectionClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task server = Task.Run(async () =>
        {
            using TcpClient socket = await listener.AcceptTcpClientAsync();
            NetworkStream stream = socket.GetStream();
            var buffer = new byte[4096];
            using var headers = new MemoryStream();
            while (true)
            {
                int read = await stream.ReadAsync(buffer);
                if (read == 0)
                {
                    return;
                }

                headers.Write(buffer, 0, read);
                if (Encoding.ASCII.GetString(headers.GetBuffer(), 0, (int)headers.Length)
                    .Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    break;
                }
            }

            await stream.WriteAsync(response);
            await stream.FlushAsync();
            try
            {
                while (await stream.ReadAsync(buffer) > 0)
                {
                }

                connectionClosed.TrySetResult();
            }
            catch (IOException)
            {
                connectionClosed.TrySetResult();
            }
        });

        var client = new GistClient("tok", new GistClientOptions { BaseUrl = $"http://127.0.0.1:{port}", MaxRetries = 0 });
        HttpClient retainedHttpClient = OwnedHttpClient(client);
        try
        {
            JsonElement? result = await client.TokenInfoAsync();

            Assert.Equal("abc", result!.Value.GetProperty("workspace_id").GetString());
            Assert.False(connectionClosed.Task.IsCompleted);

            client.Dispose();
            client.Dispose();

            await connectionClosed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await server.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Throws<ObjectDisposedException>(() =>
            {
                _ = client.TokenInfoAsync();
            });
            using var probe = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:1/");
            Assert.Throws<ObjectDisposedException>(() =>
            {
                _ = retainedHttpClient.Send(probe);
            });
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void OwnedClientWiresConnectTimeoutFromOpenTimeout()
    {
        var options = new GistClientOptions { OpenTimeout = TimeSpan.FromMilliseconds(1250) };
        using var client = new GistClient("tok", options);
        HttpClient httpClient = OwnedHttpClient(client);

        Assert.Equal(Timeout.InfiniteTimeSpan, httpClient.Timeout);
        SocketsHttpHandler handler = ReadPrivateField<SocketsHttpHandler>(httpClient, "_handler");

        Assert.Equal(options.OpenTimeout, handler.ConnectTimeout);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);
    }

    [Fact]
    public async Task GetSharesRetryBudgetAcross429503AndConnectionFailureWithExactJitter()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.TooManyRequests,
                """{"message":"Slow down"}""",
                response => response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", "invalid"))
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Unavailable"}""")
            .EnqueueException(() => new HttpRequestException(
                HttpRequestError.ConnectionError,
                "connection dropped",
                new IOException("reset")));
        var hooks = new TestHooks { Jitter = 0.25 };
        using var scope = new TestClientScope(handler, new GistClientOptions { MaxRetries = 2 }, hooks.Build());

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => scope.Client.TokenInfoAsync());

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(new[] { 1.0, 1.25 }, hooks.Pauses);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.getgist.com/token/info", request.Url);
        });
    }

    [Theory]
    [InlineData("patch")]
    [InlineData("delete")]
    public async Task JsonWriteRetries429WithIdenticalReplay(string verb)
    {
        var patchBody = new Dictionary<string, object?> { ["title"] = "Updated", ["custom_properties"] = null };
        var deleteBody = new Dictionary<string, object?> { ["tag_id"] = 5, ["message_id"] = 11 };
        string expectedBody = verb == "patch"
            ? """{"title":"Updated","custom_properties":null}"""
            : """{"tag_id":5,"message_id":11}""";
        HttpMethod expectedMethod = verb == "patch" ? HttpMethod.Patch : HttpMethod.Delete;
        string expectedUrl = verb == "patch"
            ? "https://api.getgist.com/conversations/7"
            : "https://api.getgist.com/conversations/7/tags";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Slow down"}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"conversation":{"id":7}}""");
        var hooks = new TestHooks();
        using var scope = new TestClientScope(handler, new GistClientOptions { MaxRetries = 1 }, hooks.Build());

        Task<JsonElement?> task = verb == "patch"
            ? scope.Client.Conversations.UpdateAsync(7, patchBody)
            : scope.Client.Conversations.UntagAsync(7, deleteBody);
        JsonElement? result = await task;

        Assert.Equal("""{"id":7}""", result!.Value.GetRawText());
        Assert.Equal(new[] { 1.0 }, hooks.Pauses);
        Assert.Equal(2, handler.Requests.Count);
        RecordedRequest first = handler.Requests[0];
        RecordedRequest second = handler.Requests[1];
        foreach (RecordedRequest request in handler.Requests)
        {
            Assert.Equal(expectedMethod, request.Method);
            Assert.Equal(expectedUrl, request.Url);
            Assert.Equal(expectedBody, request.BodyText);
            Assert.Equal("application/json", request.ContentHeader("Content-Type"));
            Assert.Equal("Bearer tok", request.Header("Authorization"));
        }

        Assert.Equal(first.Body, second.Body);
    }

    [Theory]
    [InlineData("post", 502)]
    [InlineData("post", 504)]
    [InlineData("patch", 502)]
    [InlineData("patch", 504)]
    [InlineData("delete", 502)]
    [InlineData("delete", 504)]
    public async Task WriteVerbsNeverReplay502And504(string verb, int status)
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse((HttpStatusCode)status, """{"message":"Upstream"}""");
        var hooks = new TestHooks();
        using var scope = new TestClientScope(handler, new GistClientOptions { MaxRetries = 2 }, hooks.Build());

        ServerException error = await Assert.ThrowsAsync<ServerException>(() => SendWriteAsync(scope.Client, verb));

        Assert.Equal(status, error.Status);
        Assert.Equal("Upstream", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(verb.ToUpperInvariant(), request.Method.Method);
        Assert.Empty(hooks.Pauses);
    }

    [Theory]
    [InlineData("tok\u00E9")]
    [InlineData("tok en")]
    [InlineData("tok\u007F")]
    [InlineData("Bearer Bearer tok")]
    public void RejectsMalformedTokensWithoutEchoingValue(string token)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => new GistClient(token));

        Assert.Equal("access_token contains invalid characters", error.Message);
        Assert.False(error.Message.Contains(token, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Bearer\ttok")]
    [InlineData("bearer\t tok")]
    [InlineData("  BeArEr\ttok  ")]
    public async Task AcceptsTabAsBearerSeparatorAndSendsSingleAuthorization(string token)
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, TokenInfoBody);
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient(token, httpClient);

        await client.TokenInfoAsync();

        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Equal("https://api.getgist.com/token/info", request.Url);
    }

    [Fact]
    public async Task PreservesPrefixedBaseUrlWithPortOnRequestsAndPageLinks()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, TokenInfoBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"teams":[{"id":1}],"pages":{"next":"https://example.test:8443/api/v1/teams?page=2"}}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient(
            "tok",
            httpClient,
            new GistClientOptions { BaseUrl = "https://example.test:8443/api/v1/" });

        JsonElement? tokenInfo = await client.TokenInfoAsync();
        Page first = await client.Teams.ListAsync();
        Page? second = await first.NextPageAsync();

        Assert.Equal("abc", tokenInfo!.Value.GetProperty("workspace_id").GetString());
        Assert.Equal("https://example.test:8443/api/v1", client.BaseUrl);
        Assert.Equal(1, first[0].GetProperty("id").GetInt32());
        Assert.Equal(2, second![0].GetProperty("id").GetInt32());
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal("https://example.test:8443/api/v1/token/info", handler.Requests[0].Url);
        Assert.Equal("https://example.test:8443/api/v1/teams", handler.Requests[1].Url);
        Assert.Equal("https://example.test:8443/api/v1/teams?page=2", handler.Requests[2].Url);
    }
}
