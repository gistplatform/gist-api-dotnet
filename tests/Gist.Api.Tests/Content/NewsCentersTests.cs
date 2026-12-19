using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class NewsCentersTests
{
    private static TestClientScope Scope(MockHttpHandler handler)
        => new(handler, new GistClientOptions(), new TestHooks().Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    [Fact]
    public async Task ReaderReturnsSameResourceInstance()
    {
        using var client = new GistClient("tok");
        NewsCentersResource resource = client.NewsCenters;
        Assert.IsType<NewsCentersResource>(resource);
        Assert.Same(resource, client.NewsCenters);
        NewsCentersResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.NewsCenters)));
        Assert.All(threads, item => Assert.Same(resource, item));
    }

    [Fact]
    [Trait("Operation", "news_centers.list")]
    [Trait("Case", "RES-213")]
    public async Task ListRequestsCentersAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"news_centers":[{"id":1,"name":"Updates"}],"page":{}}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.NewsCenters.ListAsync();

        Assert.Single(page);
        Assert.Equal(new[] { """{"id":1,"name":"Updates"}""" }, Records(page));
        Assert.False(page.HasNextPage);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers", request.Url);
    }

    [Fact]
    [Trait("Operation", "news_centers.find")]
    [Trait("Case", "RES-214")]
    public async Task FindFetchesByIdAndUnwrapsNewsCenter()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"news_center":{"id":1,"name":"Updates"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.NewsCenters.FindAsync(1);

        Assert.Equal("""{"id":1,"name":"Updates"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/1", request.Url);
    }

    [Fact]
    [Trait("Operation", "news_centers.find")]
    [Trait("Case", "RES-215")]
    public async Task FindRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsCenters.FindAsync(null));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsCenters.FindAsync("."));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_centers.find")]
    [Trait("Case", "RES-216")]
    public async Task FindRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.NewsCenters.FindAsync(1));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/1", request.Url);
    }
}
