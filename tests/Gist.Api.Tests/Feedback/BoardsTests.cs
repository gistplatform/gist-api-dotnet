using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Feedback;

public sealed class BoardsTests
{
    private const string BoardJson = """{"id":3,"name":"Feature requests"}""";
    private const string SecondBoardJson = """{"id":4,"name":"Integrations"}""";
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
        Assert.StartsWith("gist-api-dotnet/1.1.0 dotnet/", request.Header("User-Agent"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
        Assert.Empty(request.Body);
    }

    [Fact]
    [Trait("Operation", "boards.list")]
    [Trait("Case", "RES-401")]
    public async Task ListPagesBoardsWithPagingOnlyParameters()
    {
        const string url = "https://api.getgist.com/boards?page=2&per_page=20";
        const string firstUrl = "https://api.getgist.com/boards?page=1&per_page=20";
        string pageJson = "{\"first\":\"" + firstUrl + "\",\"last\":\"" + url + "\"}";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"boards\":[" + BoardJson + "],\"total_count\":1,\"pages\":" + pageJson + "}");
        using var scope = Scope(handler);
        var query = new Dictionary<string, object?> { ["page"] = 2, ["per_page"] = 20 };

        Page page = await scope.Client.Boards.ListAsync(query);

        Assert.Equal(new[] { BoardJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(firstUrl, page.Pages["first"].GetString());
        Assert.Equal(url, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        Assert.Null(typeof(Page).GetProperty("TotalCount"));
        Assert.Equal(2, query.Count);
        Assert.Equal(2, query["page"]);
        Assert.Equal(20, query["per_page"]);
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "boards.list")]
    [Trait("Case", "RES-402")]
    public async Task ListFollowsBoardPagesLazilyRejectsFiltersAndMalformedPagingAndAllowsReadOnlyKeys()
    {
        const string firstUrl = "https://api.getgist.com/boards?page=1&per_page=1";
        const string nextUrl = "https://api.getgist.com/boards?page=2&per_page=1";
        const string filterUrl = "https://api.getgist.com/boards?q=Feature+requests&board_id=3";
        const string pagingUrl = "https://api.getgist.com/boards?page=02";
        const string readonlyUrl = "https://api.getgist.com/boards?per_page=1";
        string firstPages = "{\"first\":\"" + firstUrl + "\",\"next\":\"" + nextUrl
            + "\",\"last\":\"" + nextUrl + "\"}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"boards\":[" + BoardJson + "],\"total_count\":2,\"pages\":" + firstPages + "}")
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"boards\":[" + SecondBoardJson + "],\"total_count\":2,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"boards\":[" + BoardJson + "],\"total_count\":1,\"pages\":{}}");
        using var scope = Scope(handler);
        using var readonlyScope = Scope(handler, token: "sk-gist-read-only");

        Page firstPage = await scope.Client.Boards.ListAsync(
            new Dictionary<string, object?> { ["page"] = 1, ["per_page"] = 1 });

        Assert.Equal(new[] { BoardJson }, Records(firstPage));
        Assert.Equal(3, firstPage.Pages.Count);
        Assert.Equal(firstUrl, firstPage.Pages["first"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["next"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["last"].GetString());
        Assert.True(firstPage.HasNextPage);
        Assert.Single(handler.Requests);

        Page? lastPage = await firstPage.NextPageAsync();

        Assert.NotNull(lastPage);
        Assert.Equal(new[] { SecondBoardJson }, Records(lastPage!));
        Assert.Empty(lastPage!.Pages);
        Assert.False(lastPage.HasNextPage);
        Assert.Null(await lastPage.NextPageAsync());

        UnprocessableEntityException filterError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Boards.ListAsync(new Dictionary<string, object?>
            {
                ["q"] = "Feature requests",
                ["board_id"] = 3,
            }));
        UnprocessableEntityException pagingError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Boards.ListAsync(new Dictionary<string, object?> { ["page"] = "02" }));
        Page readonlyPage = await readonlyScope.Client.Boards.ListAsync(
            new Dictionary<string, object?> { ["per_page"] = 1 });

        Assert.Equal(422, filterError.Status);
        Assert.Equal("invalid_record", filterError.Code);
        Assert.Equal("Invalid Feedback parameters", filterError.Message);
        Assert.Equal(422, pagingError.Status);
        Assert.Equal("invalid_record", pagingError.Code);
        Assert.Equal("Invalid Feedback parameters", pagingError.Message);
        Assert.Equal(new[] { BoardJson }, Records(readonlyPage));
        Assert.Empty(readonlyPage.Pages);
        Assert.Equal(5, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
        AssertGet(handler.Requests[2], filterUrl);
        AssertGet(handler.Requests[3], pagingUrl);
        AssertGet(handler.Requests[4], readonlyUrl, "sk-gist-read-only");
    }

    [Fact]
    [Trait("Operation", "boards.find")]
    [Trait("Case", "RES-403")]
    public async Task FindFetchesBoardByIdAndUnwrapsBoardEnvelope()
    {
        const string url = "https://api.getgist.com/boards/3";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"board\":" + BoardJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Boards.FindAsync(3);

        Assert.Equal(BoardJson, result!.Value.GetRawText());
        Assert.Equal(3, result.Value.GetProperty("id").GetInt32());
        Assert.Equal("Feature requests", result.Value.GetProperty("name").GetString());
        Assert.False(result.Value.TryGetProperty("extra", out _));
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "boards.find")]
    [Trait("Case", "RES-404")]
    public async Task FindAllowsReadOnlyRejectsInvalidIdsEncodesPathsAndSurfaces404PermissionAndRetryRules()
    {
        const string readonlyUrl = "https://api.getgist.com/boards/3";
        const string deniedUrl = "https://api.getgist.com/boards/4";
        const string missingUrl = "https://api.getgist.com/boards/99";
        const string encodedUrl = "https://api.getgist.com/boards/b%2F1%20%2B%40%2Ev1";
        const string retryUrl = "https://api.getgist.com/boards/5";
        const string retriedBoard = """{"id":5,"name":"Feature requests"}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"board\":" + BoardJson + "}")
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.NotFound, MissingBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"board\":" + retriedBoard + "}");
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-ideas");
        using var retryingScope = Scope(handler, options, hooks);

        foreach (object? id in new object?[] { null, "", " " })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Boards.FindAsync(id));
            Assert.Equal("id is required", error.Message);
        }

        foreach (object? id in new object?[] { ".", ".." })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Boards.FindAsync(id));
            Assert.Equal("id is invalid", error.Message);
        }

        Assert.Empty(handler.Requests);

        JsonElement? readonlyBoard = await readonlyScope.Client.Boards.FindAsync(3);
        PermissionException denied = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Boards.FindAsync(4));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Boards.FindAsync(99));
        UnprocessableEntityException invalid = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Boards.FindAsync("b/1 +@.v1"));
        JsonElement? retriedBoardResult = await retryingScope.Client.Boards.FindAsync(5);

        Assert.Equal(BoardJson, readonlyBoard!.Value.GetRawText());
        Assert.Equal(403, denied.Status);
        Assert.Equal("action_forbidden", denied.Code);
        Assert.Equal("Feedback access denied", denied.Message);
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Public_roadmap", missing.Message);
        Assert.Equal(422, invalid.Status);
        Assert.Equal("invalid_record", invalid.Code);
        Assert.Equal("Invalid Feedback parameters", invalid.Message);
        Assert.Equal(retriedBoard, retriedBoardResult!.Value.GetRawText());
        Assert.Single(hooks.Pauses);
        Assert.Equal(6, handler.Requests.Count);
        AssertGet(handler.Requests[0], readonlyUrl, "sk-gist-read-only");
        AssertGet(handler.Requests[1], deniedUrl, "oauth-no-ideas");
        AssertGet(handler.Requests[2], missingUrl);
        AssertGet(handler.Requests[3], encodedUrl);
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
        Assert.DoesNotContain("oauth-no-ideas", oauthScope.Client.Boards.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-ideas", denied.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer tok", missing.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BoardsReaderIsStableAndDoesNotLeakCredentials()
    {
        using var scope = Scope(new MockHttpHandler());
        BoardsResource boards = scope.Client.Boards;

        Assert.IsType<BoardsResource>(boards);
        Assert.Same(boards, scope.Client.Boards);
        BoardsResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => scope.Client.Boards)));
        Assert.All(threads, item => Assert.Same(boards, item));
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", boards.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BoardsListAndFindPreserveUnknownServerFields()
    {
        const string boardWithExtra =
            """{"id":3,"name":"Feature requests","position":2,"slug":"features"}""";
        const string secondBoardWithExtra =
            """{"id":4,"name":"Integrations","position":1,"slug":"integrations"}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"boards\":[" + boardWithExtra + "," + secondBoardWithExtra + "],\"total_count\":2,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"board\":" + boardWithExtra + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        Page page = await scope.Client.Boards.ListAsync();
        JsonElement? found = await scope.Client.Boards.FindAsync(3);

        Assert.Equal(new[] { boardWithExtra, secondBoardWithExtra }, Records(page));
        Assert.Equal(2, page[0].GetProperty("position").GetInt32());
        Assert.Equal("features", page[0].GetProperty("slug").GetString());
        Assert.Equal(1, page[1].GetProperty("position").GetInt32());
        Assert.Equal(boardWithExtra, found!.Value.GetRawText());
        Assert.Equal(2, found.Value.GetProperty("position").GetInt32());
        Assert.Equal("features", found.Value.GetProperty("slug").GetString());
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/boards");
        AssertGet(handler.Requests[1], "https://api.getgist.com/boards/3");
    }

    [Fact]
    public async Task ListFollowsSafeNextLinksLazilyAndStopsRepeatedLinks()
    {
        const string firstUrl = "https://api.getgist.com/boards?page=1";
        const string nextUrl = "https://api.getgist.com/boards?page=2";
        const string foreignNext = "https://evil.example/boards?page=2";
        string firstBody = "{\"boards\":[" + BoardJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        string secondBody = "{\"boards\":[" + SecondBoardJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(HttpStatusCode.OK, secondBody);
        using var scope = Scope(handler);

        Page firstPage = await scope.Client.Boards.ListAsync(
            new Dictionary<string, object?> { ["page"] = 1 });

        Assert.Equal(new[] { BoardJson }, Records(firstPage));
        Assert.True(firstPage.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), firstUrl);

        var records = new List<string>();
        await foreach (JsonElement record in firstPage.AutoPagingAsync())
        {
            records.Add(record.GetRawText());
        }

        Assert.Equal(new[] { BoardJson, SecondBoardJson }, records);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Url.Contains("evil.example", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BoardsRaiseUnprocessableEntityForHttp200ErrorBodies()
    {
        const string errorsBody = """{"errors":["Something went wrong. Please try again later."]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody);
        using var scope = Scope(handler);

        UnprocessableEntityException listError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Boards.ListAsync());
        UnprocessableEntityException findError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Boards.FindAsync(3));

        Assert.Equal(200, listError.Status);
        Assert.Equal("Something went wrong. Please try again later.", listError.Message);
        Assert.Equal(200, findError.Status);
        Assert.Equal("Something went wrong. Please try again later.", findError.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/boards");
        AssertGet(handler.Requests[1], "https://api.getgist.com/boards/3");
    }

    [Fact]
    public async Task BoardsMapAuthenticationErrorsAndRetryRateLimitedGet()
    {
        const string authBody =
            """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Unauthorized, authBody)
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"board\":" + BoardJson + "}");
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        AuthenticationException auth = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Boards.ListAsync());
        JsonElement? found = await scope.Client.Boards.FindAsync(3);

        Assert.Equal(401, auth.Status);
        Assert.Equal("authentication_failed", auth.Code);
        Assert.Equal("Access token is missing in the request", auth.Message);
        Assert.Equal(BoardJson, found!.Value.GetRawText());
        Assert.Equal(3, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/boards");
        AssertGet(handler.Requests[1], "https://api.getgist.com/boards/3");
        AssertGet(handler.Requests[2], "https://api.getgist.com/boards/3");
        Assert.Single(hooks.Pauses);
        Assert.Equal(1, hooks.Pauses[0]);
    }

    [Fact]
    public async Task BoardsHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;

        Task[] calls =
        [
            scope.Client.Boards.ListAsync(cancellationToken: token),
            scope.Client.Boards.FindAsync(3, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task BoardsPropagateCancellationDuringIoWithoutRetry()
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
            scope.Client.Boards.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Boards.FindAsync(3, token));
    }
}
