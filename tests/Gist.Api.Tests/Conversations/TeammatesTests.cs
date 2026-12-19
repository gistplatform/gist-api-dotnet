using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Conversations;

public sealed class TeammatesTests
{
    private static void AssertGet(RecordedRequest request, string url)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "teammates.list")]
    [Trait("Case", "RES-297")]
    public async Task ListUnwrapsTeammatesIntoListWithoutNextPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"teammates":[{"id":3,"name":"Ada"}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Teammates.ListAsync();

        Assert.Equal(new[] { """{"id":3,"name":"Ada"}""" }, page.Select(record => record.GetRawText()).ToArray());
        Assert.False(page.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teammates");
    }

    [Fact]
    [Trait("Operation", "teammates.find")]
    [Trait("Case", "RES-298")]
    public async Task FindFetchesByIdAndUnwrapsTeammateEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"teammate":{"id":5,"name":"Ada"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Teammates.FindAsync(5);

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"name":"Ada"}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teammates/5");
    }

    [Fact]
    [Trait("Operation", "teammates.find")]
    [Trait("Case", "RES-299")]
    public async Task FindRejectsNullIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Teammates.FindAsync(null));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "teammates.find")]
    [Trait("Case", "RES-300")]
    public async Task FindRejectsBlankIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Teammates.FindAsync(" "));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "teammates.find")]
    [Trait("Case", "RES-301")]
    public async Task FindPercentEncodesIdInPath()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"teammate":{"id":"a/b"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Teammates.FindAsync("a/b");

        Assert.NotNull(result);
        Assert.Equal("""{"id":"a/b"}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teammates/a%2Fb");
    }

    [Fact]
    [Trait("Operation", "teammates.find_by")]
    [Trait("Case", "RES-302")]
    public async Task FindByFetchesByEmailAndUnwrapsTeammateEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"teammate":{"id":5,"email":"a@example.com"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Teammates.FindByAsync("a@example.com");

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"email":"a@example.com"}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teammates?email=a%40example.com");
    }

    [Fact]
    [Trait("Operation", "teammates.find_by")]
    [Trait("Case", "RES-303")]
    public async Task FindByRaisesNotFoundWhenNoTeammateMatches()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.NotFound,
            """{"errors":[{"code":"not_found","message":"Couldn't find Teammate"}]}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => client.Teammates.FindByAsync("missing@example.com"));

        Assert.Equal("Couldn't find Teammate", error.Message);
        Assert.Equal(404, error.Status);
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teammates?email=missing%40example.com");
    }

    [Fact]
    [Trait("Operation", "teammates.find_by")]
    [Trait("Case", "RES-304")]
    public async Task FindByRejectsBlankEmailBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        foreach (string? email in new[] { null, "", "   " })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => client.Teammates.FindByAsync(email));
            Assert.Equal("email must not be blank", error.Message);
        }

        Assert.Equal(0, handler.RequestCount);
    }
}
