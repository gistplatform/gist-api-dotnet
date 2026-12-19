using System.Net;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class ResponseEdgeTests
{
    [Fact]
    public async Task InvalidUnicodeDoesNotHideStatusOrPreventRateLimitRetry()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"bad \ud800"}""")
            .EnqueueResponse(HttpStatusCode.BadRequest, """{"errors":[{"code":42,"message":"bad \udc00"}],"message":"fallback"}""");
        using var scope = new TestClientScope(handler, new GistClientOptions(), new TestHooks().Build());

        var error = await Assert.ThrowsAsync<BadRequestException>(() => scope.Client.TokenInfoAsync());

        Assert.Equal(2, handler.RequestCount);
        Assert.Equal("fallback", error.Message);
        Assert.Equal("42", error.Code);
    }

    [Fact]
    public async Task InvalidUnicodeErrorOnSuccessStillRaisesApiError()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":"\ud800"}""");
        using var scope = new TestClientScope(handler, new GistClientOptions(), new TestHooks().Build());

        await Assert.ThrowsAsync<UnprocessableEntityException>(() => scope.Client.TokenInfoAsync());
    }

    [Fact]
    public async Task InvalidUnicodeNextLinkEndsPagination()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"contacts":[],"pages":{"next":"\ud800"}}""");
        using var scope = new TestClientScope(handler, new GistClientOptions(), new TestHooks().Build());

        Page page = await scope.Client.Contacts.ListAsync();

        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void UnsupportedTimeoutsFailBeforeSending()
    {
        using var http = new HttpClient();
        Assert.ThrowsAny<ArgumentException>(() => new GistClient("tok", http, new GistClientOptions { OpenTimeout = TimeSpan.MaxValue }));
        Assert.ThrowsAny<ArgumentException>(() => new GistClient("tok", new GistClientOptions { ReadTimeout = TimeSpan.MaxValue }));
    }
}
