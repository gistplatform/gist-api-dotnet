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
        Assert.Equal("bad \uFFFD", error.Message);
        Assert.Equal("42", error.Code);
    }

    [Fact]
    public async Task InvalidUnicodeErrorOnSuccessStillRaisesApiError()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":"\ud800"}""");
        using var scope = new TestClientScope(handler, new GistClientOptions(), new TestHooks().Build());

        var error = await Assert.ThrowsAsync<UnprocessableEntityException>(() => scope.Client.TokenInfoAsync());
        Assert.Equal("\uFFFD", error.Message);
    }

    [Fact]
    public async Task OnlyUnpairedEscapesAreReplacedInErrorDetails()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.BadRequest,
            """{"errors":[{"code":"bad\udc00","message":"\ud83d\ude00 \\ud800 \ud800 x"}],"message":"fallback"}""");
        using var scope = new TestClientScope(handler, new GistClientOptions(), new TestHooks().Build());

        var error = await Assert.ThrowsAsync<BadRequestException>(() => scope.Client.TokenInfoAsync());

        Assert.Equal("bad\uFFFD", error.Code);
        Assert.Equal("\U0001F600 \\ud800 \uFFFD x", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvalidUnicodeNextLinkFailsOnlyWhenFollowed(bool search)
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK,
            """{"contacts":[{}],"conversations":[{}],"pages":{"next":"/page/2\ud800"}}""");
        using var scope = new TestClientScope(handler, new GistClientOptions(), new TestHooks().Build());

        Page page = search ? await scope.Client.Conversations.SearchAsync() : await scope.Client.Contacts.ListAsync();

        Assert.True(page.HasNextPage);
        await Assert.ThrowsAsync<GistException>(() => page.NextPageAsync());
        await using var records = page.AutoPagingAsync().GetAsyncEnumerator();
        Assert.True(await records.MoveNextAsync());
        await Assert.ThrowsAsync<GistException>(() => records.MoveNextAsync().AsTask());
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
