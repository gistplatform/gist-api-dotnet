using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class CollectionsTests
{
    private static TestClientScope Scope(MockHttpHandler handler)
        => new(handler, new GistClientOptions(), new TestHooks().Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static Dictionary<string, object?> Translations()
        => new()
        {
            ["translations"] = new Dictionary<string, object?>
            {
                ["en"] = new Dictionary<string, object?> { ["name"] = "Getting started" },
            },
        };

    [Fact]
    public async Task ReaderReturnsSameResourceInstance()
    {
        using var client = new GistClient("tok");
        CollectionsResource resource = client.Collections;
        Assert.IsType<CollectionsResource>(resource);
        Assert.Same(resource, client.Collections);
        CollectionsResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.Collections)));
        Assert.All(threads, item => Assert.Same(resource, item));
    }

    [Fact]
    [Trait("Operation", "collections.list")]
    [Trait("Case", "RES-034")]
    public async Task ListRequestsQueryParamsAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"collections":[{"id":1,"slug_id":"getting-started"}],"page":{}}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.Collections.ListAsync(
            new Dictionary<string, object?> { ["page"] = 2, ["per_page"] = 10 });

        Assert.Single(page);
        Assert.Equal(new[] { """{"id":1,"slug_id":"getting-started"}""" }, Records(page));
        Assert.False(page.HasNextPage);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/collections?page=2&per_page=10", request.Url);
    }

    [Fact]
    [Trait("Operation", "collections.find")]
    [Trait("Case", "RES-035")]
    public async Task FindFetchesBySlugIdAndUnwrapsCollection()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"collection":{"id":1,"slug_id":"getting-started"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Collections.FindAsync("getting-started");

        Assert.Equal("""{"id":1,"slug_id":"getting-started"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/collections/getting-started", request.Url);
    }

    [Fact]
    [Trait("Operation", "collections.find")]
    [Trait("Case", "RES-036")]
    public async Task FindRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Collections.FindAsync(null));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Collections.FindAsync("."));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "collections.create")]
    [Trait("Case", "RES-037")]
    public async Task CreatePostsAttributesAndUnwrapsCollection()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"collection":{"id":1,"name":"Getting started"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Collections.CreateAsync(Translations());

        Assert.Equal("""{"id":1,"name":"Getting started"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/collections", request.Url);
        Assert.Equal("""{"translations":{"en":{"name":"Getting started"}}}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "collections.create")]
    [Trait("Case", "RES-038")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Collections.CreateAsync(Translations()));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/collections", request.Url);
    }

    [Fact]
    [Trait("Operation", "collections.update")]
    [Trait("Case", "RES-039")]
    public async Task UpdatePatchesAttributesAndUnwrapsCollection()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"collection":{"id":1,"name":"Updated"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Collections.UpdateAsync(
            "getting-started",
            new Dictionary<string, object?> { ["name"] = "Updated" });

        Assert.Equal("""{"id":1,"name":"Updated"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/collections/getting-started", request.Url);
        Assert.Equal("""{"name":"Updated"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "collections.update")]
    [Trait("Case", "RES-040")]
    public async Task UpdateRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        var attributes = new Dictionary<string, object?> { ["name"] = "Updated" };

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Collections.UpdateAsync(null, attributes));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Collections.UpdateAsync(".", attributes));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "collections.update")]
    [Trait("Case", "RES-041")]
    public async Task UpdateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Collections.UpdateAsync(
                "getting-started",
                new Dictionary<string, object?> { ["name"] = "Updated" }));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/collections/getting-started", request.Url);
    }

    [Fact]
    [Trait("Operation", "collections.delete")]
    [Trait("Case", "RES-042")]
    public async Task DeleteReturnsWholeMessageBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"message":"Collection deleted successfully."}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Collections.DeleteAsync("getting-started");

        Assert.Equal("""{"message":"Collection deleted successfully."}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/collections/getting-started", request.Url);
    }

    [Fact]
    [Trait("Operation", "collections.delete")]
    [Trait("Case", "RES-043")]
    public async Task DeleteRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Collections.DeleteAsync(null));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Collections.DeleteAsync("."));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "collections.delete")]
    [Trait("Case", "RES-044")]
    public async Task DeleteRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"errors":["Something went wrong. Please try again later."]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Collections.DeleteAsync("getting-started"));

        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/collections/getting-started", request.Url);
    }
}
