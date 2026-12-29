using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Feedback;

public sealed class RoadmapTests
{
    private const string PostJson =
        """{"id":7,"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":3,"status":"planned","votes":12,"published_at":"2026-12-20T10:00:00.000Z"}""";
    private const string SecondPostJson =
        """{"id":8,"title":"Scheduled exports","body_html":"<p>Download the selected rows.</p>","board_id":3,"status":"in_progress","votes":12,"published_at":"2026-12-20T10:00:00.000Z"}""";
    private const string RetriedPostJson =
        """{"id":9,"title":"Post 9","body_html":"<p>Download the selected rows.</p>","board_id":3,"status":"planned","votes":12,"published_at":"2026-12-20T10:00:00.000Z"}""";
    private const string InvalidFeedbackBody =
        """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
    private const string MissingBody =
        """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Public_roadmap"}]}""";
    private const string ForbiddenBody =
        """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
    private const string UnavailableBody = """{"status":"error","errors":"Unavailable"}""";

    private static TestClientScope Scope(
        MockHttpHandler handler,
        GistClientOptions? options = null,
        TestHooks? hooks = null,
        string token = "tok")
        => new(handler, options ?? new GistClientOptions(), (hooks ?? new TestHooks()).Build(), token);

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static void AssertGet(RecordedRequest request, string url, string token = "tok")
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal($"Bearer {token}", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.StartsWith("gist-api-dotnet/1.0.0 dotnet/", request.Header("User-Agent"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
        Assert.Empty(request.Body);
    }

    [Fact]
    [Trait("Operation", "roadmap.list")]
    [Trait("Case", "RES-405")]
    public async Task ListFiltersLiveRoadmapRowsByBoardAndStatusAndReturnsRoadmapPage()
    {
        const string url = "https://api.getgist.com/roadmap?board_id=3&status=planned&page=2&per_page=20";
        const string firstUrl = "https://api.getgist.com/roadmap?board_id=3&status=planned&page=1&per_page=20";
        string pageJson = "{\"first\":\"" + firstUrl + "\",\"last\":\"" + url + "\"}";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"roadmap\":[" + PostJson + "],\"total_count\":1,\"pages\":" + pageJson + "}");
        using var scope = Scope(handler);
        var query = new Dictionary<string, object?>
        {
            ["board_id"] = 3,
            ["status"] = "planned",
            ["page"] = 2,
            ["per_page"] = 20,
        };

        Page page = await scope.Client.Roadmap.ListAsync(query);

        Assert.Equal(new[] { PostJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(firstUrl, page.Pages["first"].GetString());
        Assert.Equal(url, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        Assert.Null(typeof(Page).GetProperty("TotalCount"));
        Assert.Equal(4, query.Count);
        Assert.Equal(3, query["board_id"]);
        Assert.Equal("planned", query["status"]);
        Assert.Equal(2, query["page"]);
        Assert.Equal(20, query["per_page"]);
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "roadmap.list")]
    [Trait("Case", "RES-406")]
    public async Task ListFollowsRoadmapPagesLazilyValidatesFiltersAllowsReadOnlyKeysAndRetriesGet()
    {
        const string firstUrl = "https://api.getgist.com/roadmap?board_id=3&status=planned&page=1&per_page=1";
        const string nextUrl = "https://api.getgist.com/roadmap?board_id=3&status=planned&page=2&per_page=1";
        const string boardFilterUrl = "https://api.getgist.com/roadmap?board_id=03";
        const string statusFilterUrl = "https://api.getgist.com/roadmap?status=blocked";
        const string unknownFilterUrl = "https://api.getgist.com/roadmap?q=export";
        const string readonlyUrl = "https://api.getgist.com/roadmap?board_id=3";
        const string retryUrl = "https://api.getgist.com/roadmap?page=1";
        string firstPages = "{\"first\":\"" + firstUrl + "\",\"next\":\"" + nextUrl
            + "\",\"last\":\"" + nextUrl + "\"}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"roadmap\":[" + PostJson + "],\"total_count\":2,\"pages\":" + firstPages + "}")
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"roadmap\":[" + SecondPostJson + "],\"total_count\":2,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"roadmap\":[" + PostJson + "],\"total_count\":1,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"roadmap\":[" + PostJson + "],\"total_count\":1,\"pages\":{}}");
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);
        using var readonlyScope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks, "sk-gist-read-only");
        using var retryingScope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        Page firstPage = await scope.Client.Roadmap.ListAsync(new Dictionary<string, object?>
        {
            ["board_id"] = 3,
            ["status"] = "planned",
            ["page"] = 1,
            ["per_page"] = 1,
        });

        Assert.Equal(new[] { PostJson }, Records(firstPage));
        Assert.Equal(3, firstPage.Pages.Count);
        Assert.Equal(firstUrl, firstPage.Pages["first"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["next"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["last"].GetString());
        Assert.True(firstPage.HasNextPage);
        Assert.Single(handler.Requests);

        Page? lastPage = await firstPage.NextPageAsync();

        Assert.NotNull(lastPage);
        Assert.Equal(new[] { SecondPostJson }, Records(lastPage!));
        Assert.Empty(lastPage!.Pages);
        Assert.False(lastPage.HasNextPage);
        Assert.Null(await lastPage.NextPageAsync());

        UnprocessableEntityException boardError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Roadmap.ListAsync(
                new Dictionary<string, object?> { ["board_id"] = "03" }));
        UnprocessableEntityException statusError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Roadmap.ListAsync(
                new Dictionary<string, object?> { ["status"] = "blocked" }));
        UnprocessableEntityException unknownError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Roadmap.ListAsync(
                new Dictionary<string, object?> { ["q"] = "export" }));
        Page readonlyPage = await readonlyScope.Client.Roadmap.ListAsync(
            new Dictionary<string, object?> { ["board_id"] = 3 });
        Page retriedPage = await retryingScope.Client.Roadmap.ListAsync(
            new Dictionary<string, object?> { ["page"] = 1 });

        Assert.Equal(422, boardError.Status);
        Assert.Equal("invalid_record", boardError.Code);
        Assert.Equal("Invalid Feedback parameters", boardError.Message);
        Assert.Equal(422, statusError.Status);
        Assert.Equal("invalid_record", statusError.Code);
        Assert.Equal("Invalid Feedback parameters", statusError.Message);
        Assert.Equal(422, unknownError.Status);
        Assert.Equal("invalid_record", unknownError.Code);
        Assert.Equal("Invalid Feedback parameters", unknownError.Message);
        Assert.Equal(new[] { PostJson }, Records(readonlyPage));
        Assert.Empty(readonlyPage.Pages);
        Assert.Equal(new[] { PostJson }, Records(retriedPage));
        Assert.Single(hooks.Pauses);
        Assert.Equal(8, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
        AssertGet(handler.Requests[2], boardFilterUrl);
        AssertGet(handler.Requests[3], statusFilterUrl);
        AssertGet(handler.Requests[4], unknownFilterUrl);
        AssertGet(handler.Requests[5], readonlyUrl, "sk-gist-read-only");
        AssertGet(handler.Requests[6], retryUrl);
        AssertGet(handler.Requests[7], retryUrl);
    }

    [Fact]
    [Trait("Operation", "roadmap.find")]
    [Trait("Case", "RES-407")]
    public async Task FindFetchesLivePostByPublicIdAndUnwrapsPostEnvelope()
    {
        const string url = "https://api.getgist.com/roadmap/7";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"post\":" + PostJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Roadmap.FindAsync(7);

        Assert.Equal(PostJson, result!.Value.GetRawText());
        Assert.Equal(7, result.Value.GetProperty("id").GetInt32());
        Assert.Equal("Export filtered reports", result.Value.GetProperty("title").GetString());
        Assert.Equal("<p>Download the selected rows.</p>", result.Value.GetProperty("body_html").GetString());
        Assert.Equal(3, result.Value.GetProperty("board_id").GetInt32());
        Assert.Equal("planned", result.Value.GetProperty("status").GetString());
        Assert.Equal(12, result.Value.GetProperty("votes").GetInt32());
        Assert.Equal("2026-12-20T10:00:00.000Z", result.Value.GetProperty("published_at").GetString());
        Assert.False(result.Value.TryGetProperty("extra", out _));
        AssertGet(Assert.Single(handler.Requests), url);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Url.Contains("/posts", StringComparison.Ordinal)
                || request.Url.Contains("/ideas", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "roadmap.find")]
    [Trait("Case", "RES-408")]
    public async Task FindReturns404ForUnpublishedPostsWithoutDraftLookupAndCoversIdsEncodingPermissionAndRetries()
    {
        const string missingUrl = "https://api.getgist.com/roadmap/8";
        const string encodedUrl = "https://api.getgist.com/roadmap/bad%2Eid";
        const string readonlyUrl = "https://api.getgist.com/roadmap/7";
        const string retryUrl = "https://api.getgist.com/roadmap/9";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.NotFound, MissingBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + PostJson + "}")
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + RetriedPostJson + "}");
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-ideas");
        using var retryingScope = Scope(handler, options, hooks);

        foreach (object? id in new object?[] { null, "", " " })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Roadmap.FindAsync(id));
            Assert.Equal("post_id is required", error.Message);
        }

        foreach (object? id in new object?[] { ".", ".." })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Roadmap.FindAsync(id));
            Assert.Equal("post_id is invalid", error.Message);
        }

        Assert.Empty(handler.Requests);

        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Roadmap.FindAsync(8));
        UnprocessableEntityException invalid = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Roadmap.FindAsync("bad.id"));
        JsonElement? readonlyPost = await readonlyScope.Client.Roadmap.FindAsync(7);
        PermissionException denied = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Roadmap.FindAsync(7));
        JsonElement? retriedPost = await retryingScope.Client.Roadmap.FindAsync(9);

        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Public_roadmap", missing.Message);
        Assert.Equal(422, invalid.Status);
        Assert.Equal("invalid_record", invalid.Code);
        Assert.Equal("Invalid Feedback parameters", invalid.Message);
        Assert.Equal(PostJson, readonlyPost!.Value.GetRawText());
        Assert.Equal(403, denied.Status);
        Assert.Equal("action_forbidden", denied.Code);
        Assert.Equal("Feedback access denied", denied.Message);
        Assert.Equal(RetriedPostJson, retriedPost!.Value.GetRawText());
        Assert.Single(hooks.Pauses);
        Assert.Equal(6, handler.Requests.Count);
        AssertGet(handler.Requests[0], missingUrl);
        AssertGet(handler.Requests[1], encodedUrl);
        AssertGet(handler.Requests[2], readonlyUrl, "sk-gist-read-only");
        AssertGet(handler.Requests[3], readonlyUrl, "oauth-no-ideas");
        AssertGet(handler.Requests[4], retryUrl);
        AssertGet(handler.Requests[5], retryUrl);
        Assert.All(handler.Requests, request =>
        {
            Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
            Assert.DoesNotContain("/posts", request.Url, StringComparison.Ordinal);
            Assert.DoesNotContain("/ideas", request.Url, StringComparison.Ordinal);
        });
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-ideas", oauthScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-ideas", oauthScope.Client.Roadmap.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-ideas", denied.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer tok", missing.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoadmapReaderIsStableAndDoesNotLeakCredentials()
    {
        using var scope = Scope(new MockHttpHandler());
        RoadmapResource roadmap = scope.Client.Roadmap;

        Assert.IsType<RoadmapResource>(roadmap);
        Assert.Same(roadmap, scope.Client.Roadmap);
        RoadmapResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => scope.Client.Roadmap)));
        Assert.All(threads, item => Assert.Same(roadmap, item));
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", roadmap.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoadmapListAndFindPreserveUnknownServerFields()
    {
        const string postWithExtra =
            """{"id":7,"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":3,"status":"planned","votes":12,"published_at":"2026-12-20T10:00:00.000Z","excerpt":"Selected rows","author":"Ada"}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"roadmap\":[" + postWithExtra + "],\"total_count\":1,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + postWithExtra + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        Page page = await scope.Client.Roadmap.ListAsync();
        JsonElement? found = await scope.Client.Roadmap.FindAsync(7);

        Assert.Equal(new[] { postWithExtra }, Records(page));
        Assert.Equal("Selected rows", page[0].GetProperty("excerpt").GetString());
        Assert.Equal("Ada", page[0].GetProperty("author").GetString());
        Assert.Equal(postWithExtra, found!.Value.GetRawText());
        Assert.Equal("Selected rows", found.Value.GetProperty("excerpt").GetString());
        Assert.Equal("Ada", found.Value.GetProperty("author").GetString());
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/roadmap");
        AssertGet(handler.Requests[1], "https://api.getgist.com/roadmap/7");
    }

    [Fact]
    public async Task ListFollowsSafeNextLinksLazilyAndStopsRepeatedLinks()
    {
        const string firstUrl = "https://api.getgist.com/roadmap?board_id=3&page=1";
        const string nextUrl = "https://api.getgist.com/roadmap?board_id=3&page=2";
        const string foreignNext = "https://evil.example/roadmap?board_id=3&page=2";
        string firstBody = "{\"roadmap\":[" + PostJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        string secondBody = "{\"roadmap\":[" + SecondPostJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(HttpStatusCode.OK, secondBody);
        using var scope = Scope(handler);

        Page firstPage = await scope.Client.Roadmap.ListAsync(
            new Dictionary<string, object?> { ["board_id"] = 3, ["page"] = 1 });

        Assert.Equal(new[] { PostJson }, Records(firstPage));
        Assert.True(firstPage.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), firstUrl);

        var records = new List<string>();
        await foreach (JsonElement record in firstPage.AutoPagingAsync())
        {
            records.Add(record.GetRawText());
        }

        Assert.Equal(new[] { PostJson, SecondPostJson }, records);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Url.Contains("evil.example", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RoadmapRaisesUnprocessableEntityForHttp200ErrorBodies()
    {
        const string errorsBody = """{"errors":["Something went wrong. Please try again later."]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody);
        using var scope = Scope(handler);

        UnprocessableEntityException listError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Roadmap.ListAsync());
        UnprocessableEntityException findError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Roadmap.FindAsync(7));

        Assert.Equal(200, listError.Status);
        Assert.Equal("Something went wrong. Please try again later.", listError.Message);
        Assert.Equal(200, findError.Status);
        Assert.Equal("Something went wrong. Please try again later.", findError.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/roadmap");
        AssertGet(handler.Requests[1], "https://api.getgist.com/roadmap/7");
    }

    [Fact]
    public async Task RoadmapMapsAuthenticationErrors()
    {
        const string authBody =
            """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.Unauthorized, authBody);
        using var scope = Scope(handler);

        AuthenticationException error = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Roadmap.ListAsync());

        Assert.Equal(401, error.Status);
        Assert.Equal("authentication_failed", error.Code);
        Assert.Equal("Access token is missing in the request", error.Message);
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/roadmap");
    }

    [Fact]
    public async Task RoadmapHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;

        Task[] calls =
        [
            scope.Client.Roadmap.ListAsync(cancellationToken: token),
            scope.Client.Roadmap.FindAsync(7, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RoadmapPropagatesCancellationDuringIoWithoutRetry()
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
            var hooks = new TestHooks();
            using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);
            using var cancellation = new CancellationTokenSource();

            Task task = call(scope, cancellation.Token);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            Assert.Single(handler.Requests);
            Assert.Empty(hooks.Pauses);
        }

        await AssertCanceledAsync((scope, token) =>
            scope.Client.Roadmap.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Roadmap.FindAsync(7, token));
    }
}
