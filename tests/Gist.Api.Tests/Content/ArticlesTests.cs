using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class ArticlesTests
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
                ["en"] = new Dictionary<string, object?> { ["title"] = "How to" },
            },
        };

    [Fact]
    public async Task ReaderReturnsSameResourceInstance()
    {
        using var client = new GistClient("tok");
        ArticlesResource resource = client.Articles;
        Assert.IsType<ArticlesResource>(resource);
        Assert.Same(resource, client.Articles);
        ArticlesResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.Articles)));
        Assert.All(threads, item => Assert.Same(resource, item));
    }

    [Fact]
    [Trait("Operation", "articles.list")]
    [Trait("Case", "RES-001")]
    public async Task ListRequestsQueryParamsReturnsPageAndFollowsNextLink()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"articles":[{"id":1,"slug_id":"how-to"}],"page":{"next":"https://api.getgist.com/articles?page=2"}}""")
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"articles":[{"id":2,"slug_id":"next-article"}]}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.Articles.ListAsync(
            new Dictionary<string, object?> { ["page"] = 1, ["per_page"] = 10 });

        Assert.Single(page);
        Assert.Equal(new[] { """{"id":1,"slug_id":"how-to"}""" }, Records(page));
        Assert.True(page.HasNextPage);
        Page? next = await page.NextPageAsync();
        Assert.NotNull(next);
        Assert.Single(next);
        Assert.Equal(new[] { """{"id":2,"slug_id":"next-article"}""" }, Records(next));
        Assert.False(next.HasNextPage);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal("https://api.getgist.com/articles?page=1&per_page=10", handler.Requests[0].Url);
        Assert.Equal(HttpMethod.Get, handler.Requests[1].Method);
        Assert.Equal("https://api.getgist.com/articles?page=2", handler.Requests[1].Url);
    }

    [Fact]
    [Trait("Operation", "articles.find")]
    [Trait("Case", "RES-002")]
    public async Task FindFetchesBySlugIdAndUnwrapsArticle()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"article":{"id":1,"slug_id":"how-to"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Articles.FindAsync("how-to");

        Assert.Equal("""{"id":1,"slug_id":"how-to"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/articles/how-to", request.Url);
    }

    [Fact]
    [Trait("Operation", "articles.find")]
    [Trait("Case", "RES-003")]
    public async Task FindRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(() => scope.Client.Articles.FindAsync(null));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(() => scope.Client.Articles.FindAsync("."));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "articles.create")]
    [Trait("Case", "RES-004")]
    public async Task CreatePostsAttributesAndUnwrapsArticle()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"article":{"id":1,"title":"How to"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Articles.CreateAsync(Translations());

        Assert.Equal("""{"id":1,"title":"How to"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/articles", request.Url);
        Assert.Equal("""{"translations":{"en":{"title":"How to"}}}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "articles.create")]
    [Trait("Case", "RES-005")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Articles.CreateAsync(Translations()));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/articles", request.Url);
    }

    [Fact]
    [Trait("Operation", "articles.update")]
    [Trait("Case", "RES-006")]
    public async Task UpdatePatchesAttributesAndUnwrapsArticle()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"article":{"id":1,"title":"Updated"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Articles.UpdateAsync(
            "how-to",
            new Dictionary<string, object?> { ["title"] = "Updated" });

        Assert.Equal("""{"id":1,"title":"Updated"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/articles/how-to", request.Url);
        Assert.Equal("""{"title":"Updated"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "articles.update")]
    [Trait("Case", "RES-007")]
    public async Task UpdateRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        var attributes = new Dictionary<string, object?> { ["title"] = "Updated" };

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Articles.UpdateAsync(null, attributes));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Articles.UpdateAsync(".", attributes));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "articles.update")]
    [Trait("Case", "RES-008")]
    public async Task UpdateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Articles.UpdateAsync("how-to", new Dictionary<string, object?> { ["title"] = "Updated" }));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/articles/how-to", request.Url);
    }

    [Fact]
    [Trait("Operation", "articles.delete")]
    [Trait("Case", "RES-009")]
    public async Task DeleteReturnsWholeMessageBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"message":"Article deleted successfully."}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Articles.DeleteAsync("how-to");

        Assert.Equal("""{"message":"Article deleted successfully."}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/articles/how-to", request.Url);
    }

    [Fact]
    [Trait("Operation", "articles.delete")]
    [Trait("Case", "RES-010")]
    public async Task DeleteRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException required = await Assert.ThrowsAsync<ArgumentException>(() => scope.Client.Articles.DeleteAsync(null));
        Assert.Equal("id is required", required.Message);
        ArgumentException invalid = await Assert.ThrowsAsync<ArgumentException>(() => scope.Client.Articles.DeleteAsync("."));
        Assert.Equal("id is invalid", invalid.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "articles.delete")]
    [Trait("Case", "RES-011")]
    public async Task DeleteRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"errors":["Something went wrong. Please try again later."]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Articles.DeleteAsync("how-to"));

        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/articles/how-to", request.Url);
    }

    [Fact]
    [Trait("Operation", "articles.search")]
    [Trait("Case", "RES-012")]
    public async Task SearchSendsSearchTextAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"articles":[{"id":3,"slug_id":"refunds"}]}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.Articles.SearchAsync(
            new Dictionary<string, object?> { ["search_text"] = "refund" });

        Assert.Single(page);
        Assert.Equal(new[] { """{"id":3,"slug_id":"refunds"}""" }, Records(page));
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/articles/search?search_text=refund", request.Url);
    }

    [Fact]
    [Trait("Operation", "articles.search")]
    [Trait("Case", "RES-013")]
    public async Task SearchAllowsNoSearchText()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"articles":[{"id":4,"slug_id":"all"}]}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.Articles.SearchAsync();

        Assert.Single(page);
        Assert.Equal(new[] { """{"id":4,"slug_id":"all"}""" }, Records(page));
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/articles/search", request.Url);
    }

    [Fact]
    [Trait("Operation", "articles.settings")]
    [Trait("Case", "RES-014")]
    public async Task SettingsUnwrapsKnowledgebaseSetting()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"knowledgebase_setting":{"enabled":true}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Articles.SettingsAsync();

        Assert.Equal("""{"enabled":true}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/articles/settings", request.Url);
    }
}
