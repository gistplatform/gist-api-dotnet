using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class ArticleRedirectsTests
{
    private static TestClientScope Scope(MockHttpHandler handler, TestHooks? hooks = null)
        => new(handler, new GistClientOptions(), (hooks ?? new TestHooks()).Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static Dictionary<string, object?> CreateAttributes()
        => new()
        {
            ["from_url"] = "/article/42-old.md?ref=email",
            ["locale"] = "en",
            ["target_type"] = "article",
            ["target_id"] = 71,
            ["anchor"] = "#tags",
        };

    [Fact]
    public async Task ReaderReturnsSameResourceInstance()
    {
        using var client = new GistClient("tok");
        ArticleRedirectsResource resource = client.ArticleRedirects;
        Assert.IsType<ArticleRedirectsResource>(resource);
        Assert.Same(resource, client.ArticleRedirects);
        ArticleRedirectsResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.ArticleRedirects)));
        Assert.All(threads, item => Assert.Same(resource, item));
    }

    [Fact]
    [Trait("Operation", "article_redirects.list")]
    [Trait("Case", "RES-311")]
    public async Task ListRequestsQueryParamsAndReturnsPage()
    {
        const string pageUrl = "https://api.getgist.com/article_redirects?page=2&per_page=10";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"redirects":[{"id":8,"source_id":42}],"total_count":1,"page":{"first":"https://api.getgist.com/article_redirects?page=2&per_page=10","last":"https://api.getgist.com/article_redirects?page=2&per_page=10"}}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.ArticleRedirects.ListAsync(
            new Dictionary<string, object?> { ["page"] = 2, ["per_page"] = 10 });

        Assert.Single(page);
        Assert.Equal(new[] { """{"id":8,"source_id":42}""" }, Records(page));
        Assert.Equal(pageUrl, page.Pages["first"].GetString());
        Assert.Equal(pageUrl, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(pageUrl, request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "article_redirects.list")]
    [Trait("Case", "RES-312")]
    public async Task ListPreservesLocaleAndLiteralQWhenFollowingNextPage()
    {
        const string firstUrl = "https://api.getgist.com/article_redirects?locale=en&q=100%25+old&page=1&per_page=1";
        const string nextUrl = "https://api.getgist.com/article_redirects?locale=en&q=100%25+old&page=2&per_page=1";
        string firstBody = "{\"redirects\":[{\"id\":8,\"source_id\":42}],\"total_count\":2,\"page\":{\"next\":\""
            + nextUrl
            + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"redirects":[{"id":9,"source_id":43}],"total_count":2,"page":{}}""");
        using var scope = Scope(handler);

        Page first = await scope.Client.ArticleRedirects.ListAsync(new Dictionary<string, object?>
        {
            ["locale"] = "en",
            ["q"] = "100% old",
            ["page"] = 1,
            ["per_page"] = 1,
        });

        Assert.Equal(new[] { """{"id":8,"source_id":42}""" }, Records(first));
        Assert.Equal(nextUrl, first.Pages["next"].GetString());
        Assert.True(first.HasNextPage);
        Page? second = await first.NextPageAsync();
        Assert.NotNull(second);
        Assert.Equal(new[] { """{"id":9,"source_id":43}""" }, Records(second!));
        Assert.False(second!.HasNextPage);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal(firstUrl, handler.Requests[0].Url);
        Assert.Equal(HttpMethod.Get, handler.Requests[1].Method);
        Assert.Equal(nextUrl, handler.Requests[1].Url);
    }

    [Fact]
    [Trait("Operation", "article_redirects.find")]
    [Trait("Case", "RES-313")]
    public async Task FindFetchesRedirectAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"redirect":{"id":8,"source_id":42},"extra":"ignored"}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.ArticleRedirects.FindAsync(8);

        Assert.Equal("""{"id":8,"source_id":42}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects/8", request.Url);
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "article_redirects.find")]
    [Trait("Case", "RES-314")]
    public async Task FindRaisesNotFoundForForeignRule()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.NotFound,
            """{"errors":[{"code":"not_found","field":"id","value":"999","message":"Couldn't find Article redirect"}]}""");
        using var scope = Scope(handler);

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.ArticleRedirects.FindAsync(999));

        Assert.Equal(404, error.Status);
        Assert.Equal("not_found", error.Code);
        Assert.Equal("Couldn't find Article redirect", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects/999", request.Url);
    }

    [Fact]
    [Trait("Operation", "article_redirects.create")]
    [Trait("Case", "RES-315")]
    public async Task CreatePostsAttributesAndUnwrapsRedirect()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"redirect":{"id":8}}""");
        using var scope = Scope(handler);
        Dictionary<string, object?> attributes = CreateAttributes();

        JsonElement? result = await scope.Client.ArticleRedirects.CreateAsync(attributes);

        Assert.Equal("""{"id":8}""", result!.Value.GetRawText());
        Assert.Equal(
            """{"from_url":"/article/42-old.md?ref=email","locale":"en","target_type":"article","target_id":71,"anchor":"#tags"}""",
            Assert.Single(handler.Requests).BodyText);
        RecordedRequest request = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects", request.Url);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal(5, attributes.Count);
        Assert.Equal("/article/42-old.md?ref=email", attributes["from_url"]);
    }

    [Fact]
    [Trait("Operation", "article_redirects.create")]
    [Trait("Case", "RES-316")]
    public async Task CreateAcceptsUnicodeAndEncodedDotInSource()
    {
        const string source = "/article/42-café%2Ev2.md/";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"redirect":{"id":8,"from_url":"https://help.example.org/en/article/42-caf%C3%A9%2Ev2","locale":"en","target_type":"help_center","target_id":null,"anchor":null,"target_title":"Help center","to_url":"https://help.example.org/en","status":"active"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.ArticleRedirects.CreateAsync(new Dictionary<string, object?>
        {
            ["from_url"] = source,
            ["locale"] = "en",
            ["target_type"] = "help_center",
        });

        Assert.NotNull(result);
        Assert.Equal("https://help.example.org/en/article/42-caf%C3%A9%2Ev2", result!.Value.GetProperty("from_url").GetString());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("target_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("anchor").ValueKind);
        Assert.Equal("help_center", result.Value.GetProperty("target_type").GetString());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects", request.Url);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        using var body = JsonDocument.Parse(request.BodyText);
        Assert.Equal(3, body.RootElement.EnumerateObject().Count());
        Assert.Equal(source, body.RootElement.GetProperty("from_url").GetString());
        Assert.Equal("en", body.RootElement.GetProperty("locale").GetString());
        Assert.Equal("help_center", body.RootElement.GetProperty("target_type").GetString());
    }

    [Fact]
    [Trait("Operation", "article_redirects.update")]
    [Trait("Case", "RES-317")]
    public async Task UpdatePatchesDestinationAndUnwrapsRedirect()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"redirect":{"id":8,"target_type":"collection","target_id":99,"anchor":null}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.ArticleRedirects.UpdateAsync(
            8,
            new Dictionary<string, object?> { ["target_type"] = "collection", ["target_id"] = 99 });

        Assert.NotNull(result);
        Assert.Equal("""{"id":8,"target_type":"collection","target_id":99,"anchor":null}""", result!.Value.GetRawText());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("anchor").ValueKind);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects/8", request.Url);
        Assert.Equal("""{"target_type":"collection","target_id":99}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "article_redirects.update")]
    [Trait("Case", "RES-318")]
    public async Task UpdateRaisesUnprocessableEntityWhenSourceEdited()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.UnprocessableEntity,
            """{"errors":[{"code":"not_valid","field":"from_url","value":null,"message":"Unsupported field"}]}""");
        var hooks = new TestHooks();
        using var scope = Scope(handler, hooks);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.ArticleRedirects.UpdateAsync(
                8,
                new Dictionary<string, object?> { ["from_url"] = "/article/42-new", ["locale"] = "en" }));

        Assert.Equal(422, error.Status);
        Assert.Equal("not_valid", error.Code);
        Assert.Equal("Unsupported field", error.Message);
        Assert.Equal(
            """{"code":"not_valid","field":"from_url","value":null,"message":"Unsupported field"}""",
            Assert.Single(error.Errors).GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects/8", request.Url);
        Assert.Equal("""{"from_url":"/article/42-new","locale":"en"}""", request.BodyText);
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Operation", "article_redirects.delete")]
    [Trait("Case", "RES-319")]
    public async Task DeleteSendsBodylessDeleteAndReturnsWholeResult()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"id":8,"deleted":true}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.ArticleRedirects.DeleteAsync(8);

        Assert.Equal("""{"id":8,"deleted":true}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects/8", request.Url);
        Assert.Empty(request.Body);
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "article_redirects.delete")]
    [Trait("Case", "RES-320")]
    public async Task DeleteRaisesPermissionForReadOnlyKey()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Forbidden,
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""");
        using var scope = Scope(handler);

        PermissionException error = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.ArticleRedirects.DeleteAsync(8));

        Assert.Equal(403, error.Status);
        Assert.Equal("action_forbidden", error.Code);
        Assert.Equal("This API key is read only", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/article_redirects/8", request.Url);
        Assert.Empty(request.Body);
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    public async Task FindUpdateDeleteRejectInvalidIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var attributes = new Dictionary<string, object?> { ["target_type"] = "help_center" };

        foreach (object? id in required)
        {
            ArgumentException find = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.ArticleRedirects.FindAsync(id));
            Assert.Equal("id is required", find.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.ArticleRedirects.UpdateAsync(id, attributes));
            Assert.Equal("id is required", update.Message);
            ArgumentException delete = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.ArticleRedirects.DeleteAsync(id));
            Assert.Equal("id is required", delete.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException find = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.ArticleRedirects.FindAsync(id));
            Assert.Equal("id is invalid", find.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.ArticleRedirects.UpdateAsync(id, attributes));
            Assert.Equal("id is invalid", update.Message);
            ArgumentException delete = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.ArticleRedirects.DeleteAsync(id));
            Assert.Equal("id is invalid", delete.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task WritesAreNotRetriedAfterLostResponse()
    {
        Func<GistClient, Task>[] calls =
        [
            client => client.ArticleRedirects.CreateAsync(CreateAttributes()),
            client => client.ArticleRedirects.UpdateAsync(
                8,
                new Dictionary<string, object?> { ["target_type"] = "help_center" }),
            client => client.ArticleRedirects.DeleteAsync(8),
        ];
        HttpMethod[] methods = [HttpMethod.Post, HttpMethod.Patch, HttpMethod.Delete];
        string[] urls =
        [
            "https://api.getgist.com/article_redirects",
            "https://api.getgist.com/article_redirects/8",
            "https://api.getgist.com/article_redirects/8",
        ];

        for (int index = 0; index < calls.Length; index++)
        {
            var handler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
            var hooks = new TestHooks();
            using var scope = new TestClientScope(handler, new GistClientOptions { MaxRetries = 2 }, hooks.Build());

            ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => calls[index](scope.Client));

            Assert.IsType<TimeoutException>(error.InnerException);
            RecordedRequest request = Assert.Single(handler.Requests);
            Assert.Equal(methods[index], request.Method);
            Assert.Equal(urls[index], request.Url);
            Assert.Empty(hooks.Pauses);
        }
    }

    [Fact]
    public async Task DeleteRequiresDeletedMarkerOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"errors":["Something went wrong. Please try again later."]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.ArticleRedirects.DeleteAsync(8));

        Assert.Equal(200, error.Status);
        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task AllMethodsHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;

        Task[] calls =
        [
            scope.Client.ArticleRedirects.ListAsync(cancellationToken: token),
            scope.Client.ArticleRedirects.FindAsync(8, token),
            scope.Client.ArticleRedirects.CreateAsync(CreateAttributes(), token),
            scope.Client.ArticleRedirects.UpdateAsync(
                8,
                new Dictionary<string, object?> { ["target_type"] = "help_center" },
                token),
            scope.Client.ArticleRedirects.DeleteAsync(8, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AllMethodsPropagateCancellationDuringIoWithoutRetry()
    {
        async Task AssertCanceledAsync(Func<TestClientScope, CancellationToken, Task> call)
        {
            var handler = new MockHttpHandler();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            handler.Enqueue(async (request, cancellationToken) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            using var scope = Scope(handler);
            using var cancellation = new CancellationTokenSource();

            Task task = call(scope, cancellation.Token);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            Assert.Single(handler.Requests);
        }

        await AssertCanceledAsync((scope, token) =>
            scope.Client.ArticleRedirects.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.ArticleRedirects.FindAsync(8, token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.ArticleRedirects.CreateAsync(CreateAttributes(), token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.ArticleRedirects.UpdateAsync(
                8,
                new Dictionary<string, object?> { ["target_type"] = "help_center" },
                token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.ArticleRedirects.DeleteAsync(8, token));
    }
}
