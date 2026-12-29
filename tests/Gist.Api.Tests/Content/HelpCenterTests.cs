using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class HelpCenterTests
{
    private static TestClientScope Scope(MockHttpHandler handler)
        => new(handler, new GistClientOptions(), new TestHooks().Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    [Fact]
    public async Task ReaderReturnsSameResourceInstance()
    {
        using var client = new GistClient("tok");
        HelpCenterResource resource = client.HelpCenter;
        Assert.IsType<HelpCenterResource>(resource);
        Assert.Same(resource, client.HelpCenter);
        HelpCenterResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.HelpCenter)));
        Assert.All(threads, item => Assert.Same(resource, item));
    }

    [Fact]
    [Trait("Operation", "help_center.contents")]
    [Trait("Case", "RES-325")]
    public async Task ContentsRequestsHomeItemsWithQueryParamsAndReturnsItemsPage()
    {
        const string pageUrl = "https://api.getgist.com/help_center/contents?language=en&page=1&per_page=20";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"items":[{"type":"collection","id":42,"name":"Guides","position":1},{"type":"collection","id":57,"name":"Help","position":2}],"page":{"first":"https://api.getgist.com/help_center/contents?language=en&page=1&per_page=20","last":"https://api.getgist.com/help_center/contents?language=en&page=1&per_page=20"}}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.HelpCenter.ContentsAsync(
            new Dictionary<string, object?> { ["language"] = "en", ["page"] = 1, ["per_page"] = 20 });

        Assert.Equal(
            new[]
            {
                """{"type":"collection","id":42,"name":"Guides","position":1}""",
                """{"type":"collection","id":57,"name":"Help","position":2}""",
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
    [Trait("Operation", "help_center.contents")]
    [Trait("Case", "RES-326")]
    public async Task ContentsReturnsEmptyPageForEmptyHome()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"items":[],"page":{}}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.HelpCenter.ContentsAsync();

        Assert.Empty(page);
        Assert.Empty(page.Pages);
        Assert.False(page.HasNextPage);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/help_center/contents", request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "help_center.update_contents")]
    [Trait("Case", "RES-327")]
    public async Task UpdateContentsPatchesJsonAndReturnsWholeSuccessBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"success":true}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.HelpCenter.UpdateContentsAsync(
            new Dictionary<string, object?> { ["order"] = new[] { "collection_42", "collection_57" } });

        Assert.Equal("""{"success":true}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/help_center/contents", request.Url);
        Assert.Equal("""{"order":["collection_42","collection_57"]}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal("Bearer tok", request.Header("Authorization"));
    }

    [Fact]
    [Trait("Operation", "help_center.update_contents")]
    [Trait("Case", "RES-328")]
    public async Task UpdateContentsOrdersAndRemovesCollectionsAndSurfacesArticleRejection()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, """{"success":true}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"success":true}""")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"message":"Only collections can be removed or placed on home"}""");
        using var scope = Scope(handler);

        JsonElement? ordered = await scope.Client.HelpCenter.UpdateContentsAsync(
            new Dictionary<string, object?> { ["order"] = new[] { "collection_42", "collection_57" } });
        JsonElement? removed = await scope.Client.HelpCenter.UpdateContentsAsync(
            new Dictionary<string, object?> { ["remove"] = new[] { "collection_57" } });
        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.HelpCenter.UpdateContentsAsync(
                new Dictionary<string, object?> { ["order"] = new[] { "article_7" } }));

        Assert.Equal("""{"success":true}""", ordered!.Value.GetRawText());
        Assert.Equal("""{"success":true}""", removed!.Value.GetRawText());
        Assert.Equal(422, error.Status);
        Assert.Equal("Only collections can be removed or placed on home", error.Message);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal("""{"order":["collection_42","collection_57"]}""", handler.Requests[0].BodyText);
        Assert.Equal("""{"remove":["collection_57"]}""", handler.Requests[1].BodyText);
        Assert.Equal("""{"order":["article_7"]}""", handler.Requests[2].BodyText);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Patch, request.Method);
            Assert.Equal("https://api.getgist.com/help_center/contents", request.Url);
            Assert.Equal("application/json", request.ContentHeader("Content-Type"));
            Assert.Equal("Bearer tok", request.Header("Authorization"));
        });
    }

    [Fact]
    public async Task UpdateContentsRaisesPermissionForReadOnlyKey()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Forbidden,
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""");
        using var scope = Scope(handler);

        PermissionException error = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.HelpCenter.UpdateContentsAsync(
                new Dictionary<string, object?> { ["order"] = new[] { "collection_42" } }));

        Assert.Equal(403, error.Status);
        Assert.Equal("action_forbidden", error.Code);
        Assert.Equal("This API key is read only", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/help_center/contents", request.Url);
        Assert.Equal("""{"order":["collection_42"]}""", request.BodyText);
    }

    [Fact]
    public async Task UpdateContentsSurfacesFlatMixedActionsMessage()
    {
        const string message = "Supply one array of order, move or remove and optional position for move only";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.UnprocessableEntity,
            """{"message":"Supply one array of order, move or remove and optional position for move only"}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.HelpCenter.UpdateContentsAsync(new Dictionary<string, object?>
            {
                ["order"] = new[] { "collection_42" },
                ["move"] = new[] { "collection_57" },
            }));

        Assert.Equal(422, error.Status);
        Assert.Equal(message, error.Message);
        Assert.Equal(
            """{"message":"Supply one array of order, move or remove and optional position for move only"}""",
            error.Body);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/help_center/contents", request.Url);
        Assert.Equal("""{"order":["collection_42"],"move":["collection_57"]}""", request.BodyText);
    }

    [Fact]
    public async Task UpdateContentsIsNotRetriedAfterLostResponse()
    {
        var handler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
        var hooks = new TestHooks();
        using var scope = new TestClientScope(handler, new GistClientOptions { MaxRetries = 2 }, hooks.Build());

        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.HelpCenter.UpdateContentsAsync(
                new Dictionary<string, object?> { ["order"] = new[] { "collection_42" } }));

        Assert.IsType<TimeoutException>(error.InnerException);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/help_center/contents", request.Url);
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
            () => scope.Client.HelpCenter.UpdateContentsAsync(
                new Dictionary<string, object?> { ["order"] = new[] { "collection_42" } }));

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
        var attributes = new Dictionary<string, object?> { ["order"] = new[] { "collection_42" } };

        Task[] calls =
        [
            scope.Client.HelpCenter.ContentsAsync(cancellationToken: token),
            scope.Client.HelpCenter.UpdateContentsAsync(attributes, token),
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
            scope.Client.HelpCenter.ContentsAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.HelpCenter.UpdateContentsAsync(
                new Dictionary<string, object?> { ["order"] = new[] { "collection_42" } },
                token));
    }
}
