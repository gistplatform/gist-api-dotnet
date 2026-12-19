using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class KeepAliveDeleteTests
{
    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    public async Task BodylessDeleteOnKeepAliveConnectionIsNotReplayed(bool ownedHandler, int maxRetries)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        byte[] warmupResponse = LoopbackServer.Response(
            200, "OK", """{"workspace_id":"warmup"}""", ("Connection", "keep-alive"));
        await using var server = new LoopbackServer(
            (request, _, _) => Task.FromResult(request.Method == "GET" ? warmupResponse : null),
            keepAlive: true);
        GistClient? client = null;
        HttpClient? injectedHttpClient = null;
        try
        {
            var options = new GistClientOptions
            {
                BaseUrl = server.BaseUrl,
                OpenTimeout = TimeSpan.FromSeconds(5),
                ReadTimeout = TimeSpan.FromSeconds(5),
                MaxRetries = maxRetries,
            };

            if (ownedHandler)
            {
                client = new GistClient("tok", options);
            }
            else
            {
                var handler = new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false,
                    ConnectTimeout = options.OpenTimeout,
                    AutomaticDecompression = DecompressionMethods.None,
                };
                injectedHttpClient = new HttpClient(handler)
                {
                    Timeout = Timeout.InfiniteTimeSpan,
                };
                client = new GistClient("tok", injectedHttpClient, options);
            }

            JsonElement? warmup = await client.TokenInfoAsync(timeout.Token).WaitAsync(timeout.Token);
            Assert.True(warmup.HasValue);
            Assert.Equal("warmup", warmup.Value.GetProperty("workspace_id").GetString());

            ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
                () => client.Contacts.DeleteAsync(1, timeout.Token)).WaitAsync(timeout.Token);
            Assert.IsType<HttpRequestException>(error.InnerException);

            // The caller has received the terminal failure, so any transport replay has already happened.
            var requests = server.Requests;
            var delete = Assert.Single(requests, request => request.Method == "DELETE");
            Assert.Equal(1, server.ConnectionCount);
            Assert.Equal(2, requests.Count);
            Assert.Equal("GET /token/info HTTP/1.1", requests[0].RequestLine);
            Assert.Equal("DELETE /contacts/1 HTTP/1.1", delete.RequestLine);
            Assert.Empty(delete.Body);
            Assert.False(delete.Headers.ContainsKey("transfer-encoding"));
            Assert.False(delete.Headers.ContainsKey("content-type"));
        }
        finally
        {
            client?.Dispose();
            injectedHttpClient?.Dispose();
        }
    }
}
