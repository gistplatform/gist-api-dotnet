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

    [Fact]
    [Trait("Operation", "collections.contents")]
    [Trait("Case", "RES-321")]
    public async Task ContentsRequestsQueryParamsAndReturnsItemsPage()
    {
        const string pageUrl = "https://api.getgist.com/collections/42/contents?language=en&page=2&per_page=10";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"items":[{"type":"article","id":7,"title":"Reset","language":"en","status":"published","position":1},{"type":"collection","id":8,"name":"Guides","position":2}],"page":{"first":"https://api.getgist.com/collections/42/contents?language=en&page=2&per_page=10","last":"https://api.getgist.com/collections/42/contents?language=en&page=2&per_page=10"}}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.Collections.ContentsAsync(
            "42",
            new Dictionary<string, object?> { ["language"] = "en", ["page"] = 2, ["per_page"] = 10 });

        Assert.Equal(
            new[]
            {
                """{"type":"article","id":7,"title":"Reset","language":"en","status":"published","position":1}""",
                """{"type":"collection","id":8,"name":"Guides","position":2}""",
            },
            Records(page));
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
    [Trait("Operation", "collections.contents")]
    [Trait("Case", "RES-322")]
    public async Task ContentsPreservesLanguageWhenFollowingNextPage()
    {
        const string firstUrl = "https://api.getgist.com/collections/42/contents?language=en&page=1&per_page=1";
        const string nextUrl = "https://api.getgist.com/collections/42/contents?language=en&page=2&per_page=1";
        const string firstItem =
            """{"type":"article","id":7,"title":"Reset","language":"en","status":"published","position":1}""";
        const string secondItem =
            """{"type":"article","id":9,"title":"Billing","language":"en","status":"draft","position":2}""";
        string firstBody = "{\"items\":[" + firstItem + "],\"page\":{\"next\":\"" + nextUrl + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"items":[{"type":"article","id":9,"title":"Billing","language":"en","status":"draft","position":2}],"page":{}}""");
        using var scope = Scope(handler);

        Page first = await scope.Client.Collections.ContentsAsync(
            "42",
            new Dictionary<string, object?> { ["language"] = "en", ["page"] = 1, ["per_page"] = 1 });

        Assert.Equal(new[] { firstItem }, Records(first));
        Assert.Equal(nextUrl, first.Pages["next"].GetString());
        Assert.True(first.HasNextPage);
        Page? second = await first.NextPageAsync();
        Assert.NotNull(second);
        Assert.Equal(new[] { secondItem }, Records(second!));
        Assert.False(second!.HasNextPage);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal(firstUrl, handler.Requests[0].Url);
        Assert.Equal(HttpMethod.Get, handler.Requests[1].Method);
        Assert.Equal(nextUrl, handler.Requests[1].Url);
    }

    [Fact]
    [Trait("Operation", "collections.update_contents")]
    [Trait("Case", "RES-323")]
    public async Task UpdateContentsPatchesJsonAndReturnsWholeSuccessBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"success":true}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Collections.UpdateContentsAsync(
            "42",
            new Dictionary<string, object?> { ["order"] = new[] { "article_7", "collection_8" } });

        Assert.Equal("""{"success":true}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/collections/42/contents", request.Url);
        Assert.Equal("""{"order":["article_7","collection_8"]}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal("Bearer tok", request.Header("Authorization"));
    }

    [Fact]
    [Trait("Operation", "collections.update_contents")]
    [Trait("Case", "RES-324")]
    public async Task UpdateContentsMovesMixedItemShapesWithPosition()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"success":true}""");
        using var scope = Scope(handler);
        var collectionEntry = new Dictionary<string, object?> { ["type"] = "collection", ["id"] = 8 };
        object?[] entries = ["article_7", collectionEntry];

        JsonElement? result = await scope.Client.Collections.UpdateContentsAsync(
            "42",
            new Dictionary<string, object?> { ["move"] = entries, ["position"] = 1 });

        Assert.Equal("""{"success":true}""", result!.Value.GetRawText());
        Assert.Equal(2, entries.Length);
        Assert.Equal("article_7", entries[0]);
        Assert.Same(collectionEntry, entries[1]);
        Assert.Equal(2, collectionEntry.Count);
        Assert.Equal("collection", collectionEntry["type"]);
        Assert.Equal(8, collectionEntry["id"]);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/collections/42/contents", request.Url);
        Assert.Equal(
            """{"move":["article_7",{"type":"collection","id":8}],"position":1}""",
            request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    public async Task UpdateContentsRaisesPermissionForReadOnlyKey()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Forbidden,
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""");
        using var scope = Scope(handler);

        PermissionException error = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Collections.UpdateContentsAsync(
                "42",
                new Dictionary<string, object?> { ["order"] = new[] { "article_7" } }));

        Assert.Equal(403, error.Status);
        Assert.Equal("action_forbidden", error.Code);
        Assert.Equal("This API key is read only", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/collections/42/contents", request.Url);
        Assert.Equal("""{"order":["article_7"]}""", request.BodyText);
    }

    [Fact]
    public async Task UpdateContentsSurfacesFlatUnprocessableMessage()
    {
        const string mixedMessage = "Supply one array of order, move or remove and optional position for move only";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"message":"Position must be a positive integer"}""")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"message":"Supply one array of order, move or remove and optional position for move only"}""");
        using var scope = Scope(handler);

        UnprocessableEntityException positionError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Collections.UpdateContentsAsync(
                "42",
                new Dictionary<string, object?> { ["move"] = new[] { "article_7" }, ["position"] = 0 }));
        Assert.Equal(422, positionError.Status);
        Assert.Equal("Position must be a positive integer", positionError.Message);
        Assert.Equal("""{"message":"Position must be a positive integer"}""", positionError.Body);

        UnprocessableEntityException mixedError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Collections.UpdateContentsAsync(
                "42",
                new Dictionary<string, object?> { ["order"] = new[] { "article_7" }, ["move"] = new[] { "article_7" } }));
        Assert.Equal(422, mixedError.Status);
        Assert.Equal(mixedMessage, mixedError.Message);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("""{"move":["article_7"],"position":0}""", handler.Requests[0].BodyText);
        Assert.Equal("""{"order":["article_7"],"move":["article_7"]}""", handler.Requests[1].BodyText);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Patch, request.Method);
            Assert.Equal("https://api.getgist.com/collections/42/contents", request.Url);
            Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        });
    }

    [Fact]
    public async Task ContentsAndUpdateContentsRejectInvalidCollectionIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var attributes = new Dictionary<string, object?> { ["order"] = new[] { "article_7" } };

        foreach (object? id in required)
        {
            ArgumentException contents = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Collections.ContentsAsync(id));
            Assert.Equal("collection_id is required", contents.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Collections.UpdateContentsAsync(id, attributes));
            Assert.Equal("collection_id is required", update.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException contents = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Collections.ContentsAsync(id));
            Assert.Equal("collection_id is invalid", contents.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Collections.UpdateContentsAsync(id, attributes));
            Assert.Equal("collection_id is invalid", update.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task UpdateContentsIsNotRetriedAfterLostResponse()
    {
        var handler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
        var hooks = new TestHooks();
        using var scope = new TestClientScope(handler, new GistClientOptions { MaxRetries = 2 }, hooks.Build());

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.Collections.UpdateContentsAsync(
                "42",
                new Dictionary<string, object?> { ["order"] = new[] { "article_7" } }));

        Assert.IsType<TimeoutException>(error.InnerException);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/collections/42/contents", request.Url);
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    public async Task UpdateContentsRequiresSuccessMarkerOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"errors":["Something went wrong. Please try again later."]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Collections.UpdateContentsAsync(
                "42",
                new Dictionary<string, object?> { ["order"] = new[] { "article_7" } }));

        Assert.Equal(200, error.Status);
        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ContentsAndUpdateContentsHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;
        var attributes = new Dictionary<string, object?> { ["order"] = new[] { "article_7" } };

        Task[] calls =
        [
            scope.Client.Collections.ContentsAsync("42", cancellationToken: token),
            scope.Client.Collections.UpdateContentsAsync("42", attributes, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ContentsAndUpdateContentsPropagateCancellationDuringIoWithoutRetry()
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
            scope.Client.Collections.ContentsAsync("42", cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Collections.UpdateContentsAsync(
                "42",
                new Dictionary<string, object?> { ["order"] = new[] { "article_7" } },
                token));
    }
}
