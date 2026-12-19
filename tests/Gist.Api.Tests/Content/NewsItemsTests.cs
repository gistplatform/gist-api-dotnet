using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class NewsItemsTests
{
    private static TestClientScope Scope(MockHttpHandler handler)
        => new(handler, new GistClientOptions(), new TestHooks().Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static Dictionary<string, object?> Attributes(string title)
        => new() { ["title"] = title };

    [Fact]
    public async Task ReaderReturnsSameResourceInstance()
    {
        using var client = new GistClient("tok");
        NewsItemsResource resource = client.NewsItems;
        Assert.IsType<NewsItemsResource>(resource);
        Assert.Same(resource, client.NewsItems);
        NewsItemsResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.NewsItems)));
        Assert.All(threads, item => Assert.Same(resource, item));
    }

    [Fact]
    [Trait("Operation", "news_items.list")]
    [Trait("Case", "RES-217")]
    public async Task ListRequestsItemsWithQueryParamsAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"news_items":[{"id":11,"title":"Shipping update"}],"page":{}}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.NewsItems.ListAsync(
            7,
            new Dictionary<string, object?> { ["page"] = 2, ["per_page"] = 10 });

        Assert.Single(page);
        Assert.Equal(new[] { """{"id":11,"title":"Shipping update"}""" }, Records(page));
        Assert.False(page.HasNextPage);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items?page=2&per_page=10", request.Url);
    }

    [Fact]
    [Trait("Operation", "news_items.list")]
    [Trait("Case", "RES-218")]
    public async Task ListRejectsNullAndDotNewsCenterIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.ListAsync(null));
        Assert.Equal("news_center_id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.ListAsync("."));
        Assert.Equal("news_center_id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.find")]
    [Trait("Case", "RES-219")]
    public async Task FindFetchesByIdAndUnwrapsNewsItem()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"news_item":{"id":11,"title":"Shipping update"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.NewsItems.FindAsync(7, 11);

        Assert.Equal("""{"id":11,"title":"Shipping update"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items/11", request.Url);
    }

    [Fact]
    [Trait("Operation", "news_items.find")]
    [Trait("Case", "RES-220")]
    public async Task FindRejectsNullAndDotNewsCenterIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.FindAsync(null, 11));
        Assert.Equal("news_center_id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.FindAsync(".", 11));
        Assert.Equal("news_center_id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.find")]
    [Trait("Case", "RES-221")]
    public async Task FindRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.FindAsync(7, null));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.FindAsync(7, "."));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.create")]
    [Trait("Case", "RES-222")]
    public async Task CreatePostsAttributesAndUnwrapsNewsItem()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"news_item":{"id":11,"title":"Shipping update"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.NewsItems.CreateAsync(7, Attributes("Shipping update"));

        Assert.Equal("""{"id":11,"title":"Shipping update"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items", request.Url);
        Assert.Equal("""{"title":"Shipping update"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "news_items.create")]
    [Trait("Case", "RES-223")]
    public async Task CreateRejectsNullAndDotNewsCenterIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        var attributes = Attributes("Shipping update");

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.CreateAsync(null, attributes));
        Assert.Equal("news_center_id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.CreateAsync(".", attributes));
        Assert.Equal("news_center_id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.create")]
    [Trait("Case", "RES-224")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.NewsItems.CreateAsync(7, Attributes("Shipping update")));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items", request.Url);
    }

    [Fact]
    [Trait("Operation", "news_items.update")]
    [Trait("Case", "RES-225")]
    public async Task UpdatePatchesAttributesAndUnwrapsNewsItem()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"news_item":{"id":11,"title":"Updated"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.NewsItems.UpdateAsync(7, 11, Attributes("Updated"));

        Assert.Equal("""{"id":11,"title":"Updated"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items/11", request.Url);
        Assert.Equal("""{"title":"Updated"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "news_items.update")]
    [Trait("Case", "RES-226")]
    public async Task UpdateRejectsNullAndDotNewsCenterIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        var attributes = Attributes("Updated");

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.UpdateAsync(null, 11, attributes));
        Assert.Equal("news_center_id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.UpdateAsync(".", 11, attributes));
        Assert.Equal("news_center_id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.update")]
    [Trait("Case", "RES-227")]
    public async Task UpdateRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        var attributes = Attributes("Updated");

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.UpdateAsync(7, null, attributes));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.UpdateAsync(7, ".", attributes));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.update")]
    [Trait("Case", "RES-228")]
    public async Task UpdateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.NewsItems.UpdateAsync(7, 11, Attributes("Updated")));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items/11", request.Url);
    }

    [Fact]
    [Trait("Operation", "news_items.delete")]
    [Trait("Case", "RES-229")]
    public async Task DeleteReturnsWholeMessageBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"message":"News item deleted successfully."}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.NewsItems.DeleteAsync(7, 11);

        Assert.Equal("""{"message":"News item deleted successfully."}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items/11", request.Url);
    }

    [Fact]
    [Trait("Operation", "news_items.delete")]
    [Trait("Case", "RES-230")]
    public async Task DeleteRejectsNullAndDotNewsCenterIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.DeleteAsync(null, 11));
        Assert.Equal("news_center_id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.DeleteAsync(".", 11));
        Assert.Equal("news_center_id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.delete")]
    [Trait("Case", "RES-231")]
    public async Task DeleteRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.DeleteAsync(7, null));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.DeleteAsync(7, "."));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "news_items.delete")]
    [Trait("Case", "RES-232")]
    public async Task DeleteRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"errors":["Something went wrong. Please try again later."]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.NewsItems.DeleteAsync(7, 11));

        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/news_centers/7/news_items/11", request.Url);
    }
}
