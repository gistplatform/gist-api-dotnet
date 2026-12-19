using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class LoopbackTests
{
    [Fact]
    [Trait("Case", "CORE-131")]
    public async Task DeleteIsNotResentWhenConnectionClosesWithoutResponse()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) => Task.FromResult<byte[]?>(null));
        var hooks = new TestHooks();
        using var client = TestClientFactory.CreateOwnedWithHooks(
            "t",
            new GistClientOptions { BaseUrl = server.BaseUrl, MaxRetries = 0 },
            hooks.Build());

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => client.DeleteAsync("/contacts/1", envelope: "contact", expect: "contact"));

        Assert.IsType<HttpRequestException>(error.InnerException);
        Assert.Equal(1, server.ConnectionCount);
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Case", "CORE-132")]
    public async Task GetRetriesClosedConnectionExactlyMaxRetriesTimes()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) => Task.FromResult<byte[]?>(null));
        var hooks = new TestHooks();
        using var client = TestClientFactory.CreateOwnedWithHooks(
            "t",
            new GistClientOptions { BaseUrl = server.BaseUrl, MaxRetries = 2 },
            hooks.Build());

        await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync("/teams"));

        Assert.Equal(3, server.ConnectionCount);
        Assert.Equal(2, hooks.Pauses.Count);
    }

    [Fact]
    public async Task PostIsNotResentWhenConnectionClosesWithoutResponse()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) => Task.FromResult<byte[]?>(null));
        var hooks = new TestHooks();
        using var client = TestClientFactory.CreateOwnedWithHooks(
            "t",
            new GistClientOptions { BaseUrl = server.BaseUrl, MaxRetries = 2 },
            hooks.Build());

        await Assert.ThrowsAsync<ConnectionException>(
            () => client.PostAsync("/contacts", new Dictionary<string, object?> { ["email"] = "a@example.com" }));

        Assert.Equal(1, server.ConnectionCount);
        Assert.Empty(hooks.Pauses);
        LoopbackRequest request = Assert.Single(server.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("/contacts", request.Target);
    }

    [Fact]
    public async Task EncodedPathEscapesAreSentLiterallyOverLoopback()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) =>
            Task.FromResult<byte[]?>(LoopbackServer.Response(200, body: """{"contact":{"id":1}}""")));
        using var client = new GistClient("tok", new GistClientOptions { BaseUrl = server.BaseUrl });
        string path = GistClient.BuildPath("contacts", "a.b/c d+e@f~g*h\"é");

        JsonElement? result = await client.GetAsync(path, envelope: "contact");

        Assert.Equal(1, result!.Value.GetProperty("id").GetInt32());
        LoopbackRequest request = Assert.Single(server.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("/contacts/a%2Eb%2Fc%20d%2Be%40f%7Eg*h%22%C3%A9", request.Target);
    }

    [Fact]
    public async Task LiteralDotSegmentsInPaginationLinkAreSentAsGiven()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) =>
        {
            string body = request.Target == "/teams"
                ? """{"teams":[{"id":1}],"pages":{"next":"x/../@evil.com"}}"""
                : request.Target == "/x/../@evil.com"
                    ? """{"teams":[{"id":2}],"pages":{}}"""
                    : """{"errors":["not found"]}""";
            return Task.FromResult<byte[]?>(LoopbackServer.Response(200, body: body));
        });
        using var client = new GistClient("tok", new GistClientOptions { BaseUrl = server.BaseUrl });

        Page first = await client.GetPageAsync("/teams", null, "teams");
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(2, second![0].GetProperty("id").GetInt32());
        Assert.Equal(new[] { "/teams", "/x/../@evil.com" }, server.Requests.Select(request => request.Target).ToArray());
    }

    [Fact]
    public async Task ReadTimeoutCancelsStalledLoopbackResponse()
    {
        await using var server = new LoopbackServer(async (request, number, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return null;
        });
        using var client = new GistClient(
            "tok",
            new GistClientOptions
            {
                BaseUrl = server.BaseUrl,
                ReadTimeout = TimeSpan.FromMilliseconds(100),
                MaxRetries = 0,
            });

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => client.TokenInfoAsync());

        Assert.IsAssignableFrom<TimeoutException>(error.InnerException);
        Assert.Equal(1, server.ConnectionCount);
    }

    [Fact]
    public async Task ReadTimeoutStartsAfterSlowConnectCompletes()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) =>
            Task.FromResult<byte[]?>(LoopbackServer.Response(
                200,
                body: """{"workspace_id":"abc","token_type":"api_key","expires_in":0}""")));
        using var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(5),
            ConnectCallback = async (context, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken).ConfigureAwait(false);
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
        using var client = new GistClient(
            "tok",
            httpClient,
            new GistClientOptions
            {
                BaseUrl = server.BaseUrl,
                OpenTimeout = TimeSpan.FromSeconds(5),
                ReadTimeout = TimeSpan.FromMilliseconds(150),
                MaxRetries = 0,
            });

        JsonElement? result = await client.TokenInfoAsync();

        Assert.Equal("abc", result!.Value.GetProperty("workspace_id").GetString());
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task RedirectIsNotFollowedAndRaisesPlainApiException()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) =>
            Task.FromResult<byte[]?>(LoopbackServer.Response(302, "Found", headers: ("Location", "/elsewhere"))));
        using var client = new GistClient(
            "tok",
            new GistClientOptions
            {
                BaseUrl = server.BaseUrl,
                MaxRetries = 2,
            });

        ApiException error = await Assert.ThrowsAnyAsync<ApiException>(() => client.TokenInfoAsync());

        Assert.IsType<ApiException>(error);
        Assert.Equal(302, error.Status);
        Assert.Single(server.Requests);
        Assert.Equal("/token/info", server.Requests[0].Target);
    }

    [Fact]
    public async Task CallerCancellationDuringLoopbackIoPropagatesWithoutRetry()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new LoopbackServer(async (request, number, cancellationToken) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return null;
        });
        using var client = new GistClient(
            "tok",
            new GistClientOptions
            {
                BaseUrl = server.BaseUrl,
                MaxRetries = 2,
            });
        using var cancellation = new CancellationTokenSource();

        Task<JsonElement?> request = client.TokenInfoAsync(cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.Equal(1, server.ConnectionCount);
    }

    [Fact]
    public async Task LoopbackRequestsCarryIsolatedAuthorizationHeaders()
    {
        await using var server = new LoopbackServer((request, number, cancellationToken) =>
            Task.FromResult<byte[]?>(LoopbackServer.Response(
                200,
                body: """{"workspace_id":"abc","token_type":"api_key","expires_in":0}""")));
        using var clientA = new GistClient("tok-a", new GistClientOptions { BaseUrl = server.BaseUrl });
        using var clientB = new GistClient("tok-b", new GistClientOptions { BaseUrl = server.BaseUrl });

        await clientA.TokenInfoAsync();
        await clientB.TokenInfoAsync();

        Assert.Equal(2, server.Requests.Count);
        Assert.Equal("Bearer tok-a", server.Requests[0].Headers["authorization"]);
        Assert.Equal("Bearer tok-b", server.Requests[1].Headers["authorization"]);
        Assert.Equal("application/json", server.Requests[0].Headers["accept"]);
        Assert.Equal($"gist-api-dotnet/1.0.0 dotnet/{Environment.Version}", server.Requests[0].Headers["user-agent"]);
        Assert.False(server.Requests[0].Headers.ContainsKey("content-type"));
    }
}
