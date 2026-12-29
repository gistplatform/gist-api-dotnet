using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Feedback;

public sealed class PostsTests
{
    private const string DraftPostJson =
        """{"id":7,"idea_id":42,"state":"draft","version":2,"status":"planned","draft":{"title":"Export filtered report","body_html":"<p>Download the selected rows.</p>","board_id":3,"assignee_id":5},"live":null,"votes":12}""";
    private const string SecondDraftPostJson =
        """{"id":9,"idea_id":58,"state":"draft","version":2,"status":"planned","draft":{"title":"Scheduled exports","body_html":"<p>Download the selected rows.</p>","board_id":3,"assignee_id":5},"live":null,"votes":12}""";
    private const string LivePostJson =
        """{"id":8,"idea_id":57,"state":"published","version":4,"status":"in_progress","draft":{"title":"Scheduled exports","body_html":"<p>Run exports on a schedule.</p>","board_id":3,"assignee_id":null},"live":{"title":"Scheduled exports","body_html":"<p>Run exports on a schedule.</p>","board_id":3,"assignee_id":null},"votes":8}""";
    private const string UpdatedDraftPostJson =
        """{"id":7,"idea_id":42,"state":"draft","version":3,"status":"planned","draft":{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":3,"assignee_id":5},"live":null,"votes":12}""";
    private const string NullDraftPostJson =
        """{"id":7,"idea_id":42,"state":"draft","version":4,"status":"planned","draft":{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":null,"assignee_id":null},"live":null,"votes":12}""";
    private const string InvalidFeedbackBody =
        """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
    private const string ForbiddenBody =
        """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
    private const string ReadOnlyBody =
        """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
    private const string NotValidBody =
        """{"errors":[{"code":"not_valid","field":"post","value":null,"message":"Feedback changed or already exists"}]}""";
    private const string MissingPostBody =
        """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Post"}]}""";
    private const string UnavailableBody = """{"status":"error","errors":"Unavailable"}""";
    private const string UpdatePayloadJson =
        """{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":3,"assignee_id":5,"version":2}""";
    private const string NullPayloadJson =
        """{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":null,"assignee_id":null,"version":3}""";
    private const string StalePayloadJson =
        """{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":null,"assignee_id":null,"version":1}""";
    private const string PermissionPayloadJson =
        """{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":null,"assignee_id":null,"version":5}""";

    private static readonly string CreatedPostJson = DraftPostJson
        .Replace("\"id\":7", "\"id\":10", StringComparison.Ordinal)
        .Replace("\"idea_id\":42", "\"idea_id\":57", StringComparison.Ordinal);

    private static readonly string RetriedLivePostJson = LivePostJson
        .Replace("\"id\":8", "\"id\":9", StringComparison.Ordinal);

    private static readonly string RetriedNullPostJson = NullDraftPostJson
        .Replace("\"id\":7", "\"id\":8", StringComparison.Ordinal);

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

    private static void AssertJsonRequest(
        RecordedRequest request,
        HttpMethod method,
        string url,
        string body,
        string token = "tok")
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal($"Bearer {token}", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.StartsWith("gist-api-dotnet/1.0.0 dotnet/", request.Header("User-Agent"));
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        using JsonDocument expected = JsonDocument.Parse(body);
        using JsonDocument actual = JsonDocument.Parse(request.BodyText);
        Assert.Equal(
            expected.RootElement.EnumerateObject().Select(property => property.Name).ToArray(),
            actual.RootElement.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.True(
            JsonElement.DeepEquals(expected.RootElement, actual.RootElement),
            $"Expected {body} but got {request.BodyText}");
    }

    [Fact]
    [Trait("Operation", "posts.list")]
    [Trait("Case", "RES-409")]
    public async Task ListFiltersPrivatePostsByStateAndIdeaIdAndReturnsPostsPage()
    {
        const string url = "https://api.getgist.com/posts?state=draft&idea_id=42&page=2&per_page=20";
        const string firstUrl = "https://api.getgist.com/posts?state=draft&idea_id=42&page=1&per_page=20";
        string pageJson = "{\"first\":\"" + firstUrl + "\",\"last\":\"" + url + "\"}";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"posts\":[" + DraftPostJson + "],\"total_count\":1,\"pages\":" + pageJson + "}");
        using var scope = Scope(handler);
        var query = new Dictionary<string, object?>
        {
            ["state"] = "draft",
            ["idea_id"] = 42,
            ["page"] = 2,
            ["per_page"] = 20,
        };

        Page page = await scope.Client.Posts.ListAsync(query);

        Assert.Equal(new[] { DraftPostJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(firstUrl, page.Pages["first"].GetString());
        Assert.Equal(url, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        Assert.Null(typeof(Page).GetProperty("TotalCount"));
        Assert.Equal(4, query.Count);
        Assert.Equal("draft", query["state"]);
        Assert.Equal(42, query["idea_id"]);
        Assert.Equal(2, query["page"]);
        Assert.Equal(20, query["per_page"]);
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "posts.list")]
    [Trait("Case", "RES-410")]
    public async Task ListFollowsFilteredPagesDeniesReadOnlyAndOAuthGetsRejectsBadFiltersAndRetriesGet()
    {
        const string firstUrl = "https://api.getgist.com/posts?state=draft&idea_id=42&page=1&per_page=1";
        const string nextUrl = "https://api.getgist.com/posts?state=draft&idea_id=42&page=2&per_page=1";
        const string readonlyUrl = "https://api.getgist.com/posts?state=draft";
        const string oauthUrl = "https://api.getgist.com/posts?idea_id=42";
        const string stateUrl = "https://api.getgist.com/posts?state=open";
        const string filterUrl = "https://api.getgist.com/posts?q=export";
        const string ideaUrl = "https://api.getgist.com/posts?idea_id=03";
        const string pageUrl = "https://api.getgist.com/posts?page=02";
        const string retryUrl = "https://api.getgist.com/posts?page=1";
        string firstPages = "{\"first\":\"" + firstUrl + "\",\"next\":\"" + nextUrl
            + "\",\"last\":\"" + nextUrl + "\"}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"posts\":[" + DraftPostJson + "],\"total_count\":2,\"pages\":" + firstPages + "}")
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"posts\":[" + SecondDraftPostJson + "],\"total_count\":2,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"posts\":[" + DraftPostJson + "],\"total_count\":1,\"pages\":{}}");
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-publish");
        using var retryingScope = Scope(handler, options, hooks);

        Page firstPage = await scope.Client.Posts.ListAsync(new Dictionary<string, object?>
        {
            ["state"] = "draft",
            ["idea_id"] = 42,
            ["page"] = 1,
            ["per_page"] = 1,
        });

        Assert.Equal(new[] { DraftPostJson }, Records(firstPage));
        Assert.Equal(3, firstPage.Pages.Count);
        Assert.Equal(firstUrl, firstPage.Pages["first"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["next"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["last"].GetString());
        Assert.True(firstPage.HasNextPage);
        Assert.Single(handler.Requests);

        Page? lastPage = await firstPage.NextPageAsync();

        Assert.NotNull(lastPage);
        Assert.Equal(new[] { SecondDraftPostJson }, Records(lastPage!));
        Assert.Empty(lastPage!.Pages);
        Assert.False(lastPage.HasNextPage);
        Assert.Null(await lastPage.NextPageAsync());

        PermissionException readonlyError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Posts.ListAsync(
                new Dictionary<string, object?> { ["state"] = "draft" }));
        PermissionException oauthError = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Posts.ListAsync(
                new Dictionary<string, object?> { ["idea_id"] = 42 }));
        UnprocessableEntityException stateError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.ListAsync(
                new Dictionary<string, object?> { ["state"] = "open" }));
        UnprocessableEntityException filterError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.ListAsync(
                new Dictionary<string, object?> { ["q"] = "export" }));
        UnprocessableEntityException ideaError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.ListAsync(
                new Dictionary<string, object?> { ["idea_id"] = "03" }));
        UnprocessableEntityException pageError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.ListAsync(
                new Dictionary<string, object?> { ["page"] = "02" }));
        Page retriedPage = await retryingScope.Client.Posts.ListAsync(
            new Dictionary<string, object?> { ["page"] = 1 });

        Assert.Equal(403, readonlyError.Status);
        Assert.Equal("action_forbidden", readonlyError.Code);
        Assert.Equal("Feedback access denied", readonlyError.Message);
        Assert.Equal(403, oauthError.Status);
        Assert.Equal("action_forbidden", oauthError.Code);
        Assert.Equal("Feedback access denied", oauthError.Message);
        foreach (UnprocessableEntityException error in new[] { stateError, filterError, ideaError, pageError })
        {
            Assert.Equal(422, error.Status);
            Assert.Equal("invalid_record", error.Code);
            Assert.Equal("Invalid Feedback parameters", error.Message);
        }

        Assert.Equal(new[] { DraftPostJson }, Records(retriedPage));
        Assert.Single(hooks.Pauses);
        Assert.Equal(10, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
        AssertGet(handler.Requests[2], readonlyUrl, "sk-gist-read-only");
        AssertGet(handler.Requests[3], oauthUrl, "oauth-no-publish");
        AssertGet(handler.Requests[4], stateUrl);
        AssertGet(handler.Requests[5], filterUrl);
        AssertGet(handler.Requests[6], ideaUrl);
        AssertGet(handler.Requests[7], pageUrl);
        AssertGet(handler.Requests[8], retryUrl);
        AssertGet(handler.Requests[9], retryUrl);
    }

    [Fact]
    [Trait("Operation", "posts.find")]
    [Trait("Case", "RES-411")]
    public async Task FindFetchesDraftPostByIdAndUnwrapsPostEnvelope()
    {
        const string url = "https://api.getgist.com/posts/7";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"post\":" + DraftPostJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Posts.FindAsync(7);

        Assert.Equal(DraftPostJson, result!.Value.GetRawText());
        Assert.Equal(7, result.Value.GetProperty("id").GetInt32());
        Assert.Equal(42, result.Value.GetProperty("idea_id").GetInt32());
        Assert.Equal("draft", result.Value.GetProperty("state").GetString());
        Assert.Equal(2, result.Value.GetProperty("version").GetInt32());
        Assert.Equal("planned", result.Value.GetProperty("status").GetString());
        Assert.Equal(12, result.Value.GetProperty("votes").GetInt32());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("live").ValueKind);
        JsonElement draft = result.Value.GetProperty("draft");
        Assert.Equal("Export filtered report", draft.GetProperty("title").GetString());
        Assert.Equal("<p>Download the selected rows.</p>", draft.GetProperty("body_html").GetString());
        Assert.Equal(3, draft.GetProperty("board_id").GetInt32());
        Assert.Equal(5, draft.GetProperty("assignee_id").GetInt32());
        Assert.False(result.Value.TryGetProperty("extra", out _));
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "posts.find")]
    [Trait("Case", "RES-412")]
    public async Task FindReturnsLivePayloadDeniesReadOnlyAndOAuthGetsAndCoversMissingIdsEncodingAndRetries()
    {
        const string liveUrl = "https://api.getgist.com/posts/8";
        const string readonlyUrl = "https://api.getgist.com/posts/7";
        const string missingUrl = "https://api.getgist.com/posts/99";
        const string encodedUrl = "https://api.getgist.com/posts/p%2F1%20%2B%40%2Ev1";
        const string retryUrl = "https://api.getgist.com/posts/9";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + LivePostJson + "}")
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.NotFound, MissingPostBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + RetriedLivePostJson + "}");
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-publish");
        using var retryingScope = Scope(handler, options, hooks);

        foreach (object? id in new object?[] { null, "", " " })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Posts.FindAsync(id));
            Assert.Equal("id is required", error.Message);
        }

        foreach (object? id in new object?[] { ".", ".." })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Posts.FindAsync(id));
            Assert.Equal("id is invalid", error.Message);
        }

        Assert.Empty(handler.Requests);
        Assert.IsType<PostsResource>(scope.Client.Posts);
        Assert.Same(scope.Client.Posts, scope.Client.Posts);

        JsonElement? liveResult = await scope.Client.Posts.FindAsync(8);
        PermissionException readonlyError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Posts.FindAsync(7));
        PermissionException oauthError = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Posts.FindAsync(7));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Posts.FindAsync(99));
        UnprocessableEntityException invalid = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.FindAsync("p/1 +@.v1"));
        JsonElement? retriedPost = await retryingScope.Client.Posts.FindAsync(9);

        Assert.Equal(LivePostJson, liveResult!.Value.GetRawText());
        Assert.Equal("published", liveResult.Value.GetProperty("state").GetString());
        JsonElement liveDraft = liveResult.Value.GetProperty("draft");
        JsonElement live = liveResult.Value.GetProperty("live");
        Assert.Equal(JsonValueKind.Object, liveDraft.ValueKind);
        Assert.Equal(JsonValueKind.Object, live.ValueKind);
        Assert.Equal("Scheduled exports", liveDraft.GetProperty("title").GetString());
        Assert.Equal("Scheduled exports", live.GetProperty("title").GetString());
        Assert.Equal("<p>Run exports on a schedule.</p>", liveDraft.GetProperty("body_html").GetString());
        Assert.Equal("<p>Run exports on a schedule.</p>", live.GetProperty("body_html").GetString());
        Assert.Equal(3, liveDraft.GetProperty("board_id").GetInt32());
        Assert.Equal(3, live.GetProperty("board_id").GetInt32());
        Assert.Equal(JsonValueKind.Null, liveDraft.GetProperty("assignee_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, live.GetProperty("assignee_id").ValueKind);
        Assert.Equal(403, readonlyError.Status);
        Assert.Equal("action_forbidden", readonlyError.Code);
        Assert.Equal("Feedback access denied", readonlyError.Message);
        Assert.Equal(403, oauthError.Status);
        Assert.Equal("action_forbidden", oauthError.Code);
        Assert.Equal("Feedback access denied", oauthError.Message);
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Post", missing.Message);
        Assert.Equal(422, invalid.Status);
        Assert.Equal("invalid_record", invalid.Code);
        Assert.Equal("Invalid Feedback parameters", invalid.Message);
        Assert.Equal(RetriedLivePostJson, retriedPost!.Value.GetRawText());
        Assert.Single(hooks.Pauses);
        Assert.Equal(7, handler.Requests.Count);
        AssertGet(handler.Requests[0], liveUrl);
        AssertGet(handler.Requests[1], readonlyUrl, "sk-gist-read-only");
        AssertGet(handler.Requests[2], readonlyUrl, "oauth-no-publish");
        AssertGet(handler.Requests[3], missingUrl);
        AssertGet(handler.Requests[4], encodedUrl);
        AssertGet(handler.Requests[5], retryUrl);
        AssertGet(handler.Requests[6], retryUrl);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
            Assert.False(
                request.Url.Contains("preview", StringComparison.Ordinal)
                    || request.Url.Contains("publish", StringComparison.Ordinal)
                    || request.Url.Contains("status_", StringComparison.Ordinal));
        });
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthScope.Client.Posts.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer tok", missing.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Operation", "posts.create")]
    [Trait("Case", "RES-413")]
    public async Task CreateCreatesDraftFromIdeaIdAndUnwrapsPostEnvelope()
    {
        const string url = "https://api.getgist.com/posts";
        const string body = """{"idea_id":42}""";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"post\":" + DraftPostJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Posts.CreateAsync(
            new Dictionary<string, object?> { ["idea_id"] = 42 });

        Assert.Equal(DraftPostJson, result!.Value.GetRawText());
        Assert.Equal("draft", result.Value.GetProperty("state").GetString());
        Assert.Equal(42, result.Value.GetProperty("idea_id").GetInt32());
        AssertJsonRequest(Assert.Single(handler.Requests), HttpMethod.Post, url, body);
        Assert.DoesNotContain("?", handler.Requests[0].Url, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Operation", "posts.create")]
    [Trait("Case", "RES-414")]
    public async Task CreateRejectsDuplicateIdeasValidatesAttributesEnforcesPermissionsAndAppliesWriteRetryRules()
    {
        const string url = "https://api.getgist.com/posts";
        const string rateLimitBody = """{"message":"Too many requests"}""";
        var conflictAttrs = new Dictionary<string, object?> { ["idea_id"] = 42 };
        var readonlyAttrs = new Dictionary<string, object?> { ["idea_id"] = 44 };
        var oauthAttrs = new Dictionary<string, object?> { ["idea_id"] = 45 };
        var retryAttrs = new Dictionary<string, object?> { ["idea_id"] = 57 };
        var failedAttrs = new Dictionary<string, object?> { ["idea_id"] = 58 };
        var timeoutAttrs = new Dictionary<string, object?> { ["idea_id"] = 59 };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Conflict, NotValidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, ReadOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + CreatedPostJson + "}")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueException(() => new TimeoutException("read timeout"));
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-publish");
        using var retryingScope = Scope(handler, options, hooks);

        ApiException conflict = await Assert.ThrowsAsync<ApiException>(
            () => retryingScope.Client.Posts.CreateAsync(conflictAttrs));
        Assert.Equal(typeof(ApiException), conflict.GetType());
        UnprocessableEntityException emptyError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => retryingScope.Client.Posts.CreateAsync(new Dictionary<string, object?>()));
        UnprocessableEntityException stringIdeaError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => retryingScope.Client.Posts.CreateAsync(
                new Dictionary<string, object?> { ["idea_id"] = "03" }));
        UnprocessableEntityException extraKeyError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => retryingScope.Client.Posts.CreateAsync(
                new Dictionary<string, object?> { ["idea_id"] = 43, ["title"] = "New" }));
        PermissionException readonlyError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Posts.CreateAsync(readonlyAttrs));
        PermissionException oauthError = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Posts.CreateAsync(oauthAttrs));
        JsonElement? created = await retryingScope.Client.Posts.CreateAsync(retryAttrs);
        ServerException unavailable = await Assert.ThrowsAsync<ServerException>(
            () => retryingScope.Client.Posts.CreateAsync(failedAttrs));
        ConnectionException timeout = await Assert.ThrowsAsync<ConnectionException>(
            () => retryingScope.Client.Posts.CreateAsync(timeoutAttrs));

        Assert.Equal(409, conflict.Status);
        Assert.Equal("not_valid", conflict.Code);
        Assert.Equal("Feedback changed or already exists", conflict.Message);
        JsonElement conflictDetail = Assert.Single(conflict.Errors);
        Assert.Equal("not_valid", conflictDetail.GetProperty("code").GetString());
        Assert.Equal("post", conflictDetail.GetProperty("field").GetString());
        Assert.Equal(JsonValueKind.Null, conflictDetail.GetProperty("value").ValueKind);
        Assert.Equal("Feedback changed or already exists", conflictDetail.GetProperty("message").GetString());
        Assert.Single(conflictAttrs);
        Assert.Equal(42, conflictAttrs["idea_id"]);
        foreach (UnprocessableEntityException error in new[] { emptyError, stringIdeaError, extraKeyError })
        {
            Assert.Equal(422, error.Status);
            Assert.Equal("invalid_record", error.Code);
            Assert.Equal("Invalid Feedback parameters", error.Message);
        }

        Assert.Equal(403, readonlyError.Status);
        Assert.Equal("action_forbidden", readonlyError.Code);
        Assert.Equal("This API key is read only", readonlyError.Message);
        Assert.Equal(403, oauthError.Status);
        Assert.Equal("action_forbidden", oauthError.Code);
        Assert.Equal("Feedback access denied", oauthError.Message);
        Assert.Equal(CreatedPostJson, created!.Value.GetRawText());
        Assert.Equal(503, unavailable.Status);
        Assert.Equal("Unavailable", unavailable.Message);
        Assert.IsType<TimeoutException>(timeout.InnerException);
        Assert.Single(hooks.Pauses);
        Assert.Equal(10, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, url, """{"idea_id":42}""");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Post, url, "{}");
        AssertJsonRequest(handler.Requests[2], HttpMethod.Post, url, """{"idea_id":"03"}""");
        AssertJsonRequest(handler.Requests[3], HttpMethod.Post, url, """{"idea_id":43,"title":"New"}""");
        AssertJsonRequest(handler.Requests[4], HttpMethod.Post, url, """{"idea_id":44}""", "sk-gist-read-only");
        AssertJsonRequest(handler.Requests[5], HttpMethod.Post, url, """{"idea_id":45}""", "oauth-no-publish");
        AssertJsonRequest(handler.Requests[6], HttpMethod.Post, url, """{"idea_id":57}""");
        AssertJsonRequest(handler.Requests[7], HttpMethod.Post, url, """{"idea_id":57}""");
        AssertJsonRequest(handler.Requests[8], HttpMethod.Post, url, """{"idea_id":58}""");
        AssertJsonRequest(handler.Requests[9], HttpMethod.Post, url, """{"idea_id":59}""");
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
        });
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthScope.Client.Posts.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer tok", conflict.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthError.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Operation", "posts.update")]
    [Trait("Case", "RES-415")]
    public async Task UpdateReplacesFullVersionedDraftAndUnwrapsUpdatedPostEnvelope()
    {
        const string url = "https://api.getgist.com/posts/7";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"post\":" + UpdatedDraftPostJson + "}");
        using var scope = Scope(handler);
        var attributes = new Dictionary<string, object?>
        {
            ["title"] = "Export filtered reports",
            ["body_html"] = "<p>Download the selected rows.</p>",
            ["board_id"] = 3,
            ["assignee_id"] = 5,
            ["version"] = 2,
        };

        JsonElement? result = await scope.Client.Posts.UpdateAsync(7, attributes);

        Assert.Equal(UpdatedDraftPostJson, result!.Value.GetRawText());
        Assert.Equal(3, result.Value.GetProperty("version").GetInt32());
        Assert.Equal("Export filtered reports", result.Value.GetProperty("draft").GetProperty("title").GetString());
        AssertJsonRequest(Assert.Single(handler.Requests), HttpMethod.Patch, url, UpdatePayloadJson);
        Assert.Equal(5, attributes.Count);
        Assert.Equal(2, attributes["version"]);
        Assert.DoesNotContain("?", handler.Requests[0].Url, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Operation", "posts.update")]
    [Trait("Case", "RES-416")]
    public async Task UpdatePreservesExplicitNullsRejectsPartialOrStaleDraftsAndAppliesEncodingPermissionsAndRetries()
    {
        const string url = "https://api.getgist.com/posts/7";
        const string encodedUrl = "https://api.getgist.com/posts/p%2F1%20%2B%40%2Ev1";
        const string rateLimitBody = """{"message":"Too many requests"}""";
        var attributes = new Dictionary<string, object?>
        {
            ["title"] = "Export filtered reports",
            ["body_html"] = "<p>Download the selected rows.</p>",
            ["board_id"] = null,
            ["assignee_id"] = null,
            ["version"] = 3,
        };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + NullDraftPostJson + "}")
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidFeedbackBody)
            .EnqueueResponse(HttpStatusCode.Conflict, NotValidBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, ReadOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, ForbiddenBody)
            .EnqueueResponse(HttpStatusCode.NotFound, MissingPostBody)
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + RetriedNullPostJson + "}")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueException(() => new TimeoutException("read timeout"));
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-publish");
        using var retryingScope = Scope(handler, options, hooks);

        foreach (object? id in new object?[] { null, "", " " })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Posts.UpdateAsync(id, attributes));
            Assert.Equal("id is required", error.Message);
        }

        foreach (object? id in new object?[] { ".", ".." })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Posts.UpdateAsync(id, attributes));
            Assert.Equal("id is invalid", error.Message);
        }

        Assert.Empty(handler.Requests);
        Assert.IsType<PostsResource>(scope.Client.Posts);
        Assert.Same(scope.Client.Posts, scope.Client.Posts);

        JsonElement? result = await scope.Client.Posts.UpdateAsync(7, attributes);
        UnprocessableEntityException encodedError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.UpdateAsync("p/1 +@.v1", attributes));
        UnprocessableEntityException partialError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?> { ["title"] = "Only title" }));
        UnprocessableEntityException versionTypeError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = null,
                    ["assignee_id"] = null,
                    ["version"] = "3",
                }));
        UnprocessableEntityException extraKeyError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = null,
                    ["assignee_id"] = null,
                    ["version"] = 3,
                    ["extra"] = true,
                }));
        ApiException stale = await Assert.ThrowsAsync<ApiException>(
            () => retryingScope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = null,
                    ["assignee_id"] = null,
                    ["version"] = 1,
                }));
        Assert.Equal(typeof(ApiException), stale.GetType());
        PermissionException readonlyError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = null,
                    ["assignee_id"] = null,
                    ["version"] = 5,
                }));
        PermissionException oauthError = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = null,
                    ["assignee_id"] = null,
                    ["version"] = 5,
                }));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Posts.UpdateAsync(
                99,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = null,
                    ["assignee_id"] = null,
                    ["version"] = 1,
                }));
        JsonElement? retried = await retryingScope.Client.Posts.UpdateAsync(8, attributes);
        ServerException unavailable = await Assert.ThrowsAsync<ServerException>(
            () => retryingScope.Client.Posts.UpdateAsync(9, attributes));
        ConnectionException timeout = await Assert.ThrowsAsync<ConnectionException>(
            () => retryingScope.Client.Posts.UpdateAsync(10, attributes));

        Assert.Equal(NullDraftPostJson, result!.Value.GetRawText());
        Assert.Equal(4, result.Value.GetProperty("version").GetInt32());
        JsonElement draft = result.Value.GetProperty("draft");
        Assert.Equal("Export filtered reports", draft.GetProperty("title").GetString());
        Assert.Equal("<p>Download the selected rows.</p>", draft.GetProperty("body_html").GetString());
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("board_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("assignee_id").ValueKind);
        Assert.Equal(5, attributes.Count);
        Assert.True(attributes.ContainsKey("board_id"));
        Assert.Null(attributes["board_id"]);
        Assert.True(attributes.ContainsKey("assignee_id"));
        Assert.Null(attributes["assignee_id"]);
        foreach (UnprocessableEntityException error in new[]
        {
            encodedError,
            partialError,
            versionTypeError,
            extraKeyError,
        })
        {
            Assert.Equal(422, error.Status);
            Assert.Equal("invalid_record", error.Code);
            Assert.Equal("Invalid Feedback parameters", error.Message);
        }

        Assert.Equal(409, stale.Status);
        Assert.Equal("not_valid", stale.Code);
        Assert.Equal("Feedback changed or already exists", stale.Message);
        JsonElement staleDetail = Assert.Single(stale.Errors);
        Assert.Equal("not_valid", staleDetail.GetProperty("code").GetString());
        Assert.Equal("post", staleDetail.GetProperty("field").GetString());
        Assert.Equal(JsonValueKind.Null, staleDetail.GetProperty("value").ValueKind);
        Assert.Equal("Feedback changed or already exists", staleDetail.GetProperty("message").GetString());
        Assert.Equal(403, readonlyError.Status);
        Assert.Equal("action_forbidden", readonlyError.Code);
        Assert.Equal("This API key is read only", readonlyError.Message);
        Assert.Equal(403, oauthError.Status);
        Assert.Equal("action_forbidden", oauthError.Code);
        Assert.Equal("Feedback access denied", oauthError.Message);
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Post", missing.Message);
        Assert.Equal(RetriedNullPostJson, retried!.Value.GetRawText());
        Assert.Equal(503, unavailable.Status);
        Assert.Equal("Unavailable", unavailable.Message);
        Assert.IsType<TimeoutException>(timeout.InnerException);
        Assert.Single(hooks.Pauses);
        Assert.Equal(13, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Patch, url, NullPayloadJson);
        AssertJsonRequest(handler.Requests[1], HttpMethod.Patch, encodedUrl, NullPayloadJson);
        AssertJsonRequest(handler.Requests[2], HttpMethod.Patch, url, """{"title":"Only title"}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Patch,
            url,
            """{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":null,"assignee_id":null,"version":"3"}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Patch,
            url,
            """{"title":"Export filtered reports","body_html":"<p>Download the selected rows.</p>","board_id":null,"assignee_id":null,"version":3,"extra":true}""");
        AssertJsonRequest(handler.Requests[5], HttpMethod.Patch, url, StalePayloadJson);
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Patch,
            url,
            PermissionPayloadJson,
            "sk-gist-read-only");
        AssertJsonRequest(
            handler.Requests[7],
            HttpMethod.Patch,
            url,
            PermissionPayloadJson,
            "oauth-no-publish");
        AssertJsonRequest(handler.Requests[8], HttpMethod.Patch, "https://api.getgist.com/posts/99", StalePayloadJson);
        AssertJsonRequest(handler.Requests[9], HttpMethod.Patch, "https://api.getgist.com/posts/8", NullPayloadJson);
        AssertJsonRequest(handler.Requests[10], HttpMethod.Patch, "https://api.getgist.com/posts/8", NullPayloadJson);
        AssertJsonRequest(handler.Requests[11], HttpMethod.Patch, "https://api.getgist.com/posts/9", NullPayloadJson);
        AssertJsonRequest(handler.Requests[12], HttpMethod.Patch, "https://api.getgist.com/posts/10", NullPayloadJson);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Patch, request.Method);
            Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
            Assert.False(
                request.Url.Contains("preview", StringComparison.Ordinal)
                    || request.Url.Contains("publish", StringComparison.Ordinal)
                    || request.Url.Contains("status_", StringComparison.Ordinal));
        });
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthScope.Client.Posts.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer tok", stale.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-publish", oauthError.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostsWritesWithOmittedAttributesSendEmptyObjects()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + DraftPostJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + UpdatedDraftPostJson + "}");
        using var scope = Scope(handler);

        await scope.Client.Posts.CreateAsync();
        await scope.Client.Posts.UpdateAsync(7);

        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, "https://api.getgist.com/posts", "{}");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Patch, "https://api.getgist.com/posts/7", "{}");
    }

    [Fact]
    public async Task PostsReaderIsStableAndDoesNotLeakCredentials()
    {
        using var scope = Scope(new MockHttpHandler());
        PostsResource posts = scope.Client.Posts;

        Assert.IsType<PostsResource>(posts);
        Assert.Same(posts, scope.Client.Posts);
        PostsResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => scope.Client.Posts)));
        Assert.All(threads, item => Assert.Same(posts, item));
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", posts.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostsListAndFindPreserveUnknownServerFields()
    {
        const string postWithExtra =
            """{"id":7,"idea_id":42,"state":"draft","version":2,"status":"planned","draft":{"title":"Export filtered report","body_html":"<p>Download the selected rows.</p>","board_id":3,"assignee_id":5},"live":null,"votes":12,"updated_at":"2026-12-20T10:00:00.000Z","author":"Ada"}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"posts\":[" + postWithExtra + "],\"total_count\":1,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"post\":" + postWithExtra + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        Page page = await scope.Client.Posts.ListAsync();
        JsonElement? found = await scope.Client.Posts.FindAsync(7);

        Assert.Equal(new[] { postWithExtra }, Records(page));
        Assert.Equal("2026-12-20T10:00:00.000Z", page[0].GetProperty("updated_at").GetString());
        Assert.Equal("Ada", page[0].GetProperty("author").GetString());
        Assert.Equal(postWithExtra, found!.Value.GetRawText());
        Assert.Equal("2026-12-20T10:00:00.000Z", found.Value.GetProperty("updated_at").GetString());
        Assert.Equal("Ada", found.Value.GetProperty("author").GetString());
        Assert.False(found.Value.TryGetProperty("extra", out _));
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/posts");
        AssertGet(handler.Requests[1], "https://api.getgist.com/posts/7");
    }

    [Fact]
    public async Task ListFollowsSafeNextLinksLazilyAndStopsRepeatedLinks()
    {
        const string firstUrl = "https://api.getgist.com/posts?state=draft&page=1";
        const string nextUrl = "https://api.getgist.com/posts?state=draft&page=2";
        const string foreignNext = "https://evil.example/posts?state=draft&page=2";
        string firstBody = "{\"posts\":[" + DraftPostJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        string secondBody = "{\"posts\":[" + SecondDraftPostJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(HttpStatusCode.OK, secondBody);
        using var scope = Scope(handler);

        Page firstPage = await scope.Client.Posts.ListAsync(
            new Dictionary<string, object?> { ["state"] = "draft", ["page"] = 1 });

        Assert.Equal(new[] { DraftPostJson }, Records(firstPage));
        Assert.True(firstPage.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), firstUrl);

        var records = new List<string>();
        await foreach (JsonElement record in firstPage.AutoPagingAsync())
        {
            records.Add(record.GetRawText());
        }

        Assert.Equal(new[] { DraftPostJson, SecondDraftPostJson }, records);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Url.Contains("evil.example", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PostsRaiseUnprocessableEntityForHttp200ErrorBodies()
    {
        const string errorsBody = """{"errors":["Something went wrong. Please try again later."]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody);
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        UnprocessableEntityException listError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.ListAsync());
        UnprocessableEntityException findError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.FindAsync(7));
        UnprocessableEntityException createError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.CreateAsync(new Dictionary<string, object?> { ["idea_id"] = 42 }));
        UnprocessableEntityException updateError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = 3,
                    ["assignee_id"] = 5,
                    ["version"] = 2,
                }));

        foreach (UnprocessableEntityException error in new[] { listError, findError, createError, updateError })
        {
            Assert.Equal(200, error.Status);
            Assert.Equal("Something went wrong. Please try again later.", error.Message);
        }

        Assert.Empty(hooks.Pauses);
        Assert.Equal(4, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/posts");
        AssertGet(handler.Requests[1], "https://api.getgist.com/posts/7");
        AssertJsonRequest(handler.Requests[2], HttpMethod.Post, "https://api.getgist.com/posts", """{"idea_id":42}""");
        AssertJsonRequest(handler.Requests[3], HttpMethod.Patch, "https://api.getgist.com/posts/7", UpdatePayloadJson);
    }

    [Fact]
    public async Task PostsMapAuthenticationErrors()
    {
        const string authBody =
            """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Unauthorized, authBody)
            .EnqueueResponse(HttpStatusCode.Unauthorized, authBody)
            .EnqueueResponse(HttpStatusCode.Unauthorized, authBody)
            .EnqueueResponse(HttpStatusCode.Unauthorized, authBody);
        using var scope = Scope(handler);

        AuthenticationException listError = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Posts.ListAsync());
        AuthenticationException findError = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Posts.FindAsync(7));
        AuthenticationException createError = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Posts.CreateAsync(new Dictionary<string, object?> { ["idea_id"] = 42 }));
        AuthenticationException updateError = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Posts.UpdateAsync(
                7,
                new Dictionary<string, object?>
                {
                    ["title"] = "Export filtered reports",
                    ["body_html"] = "<p>Download the selected rows.</p>",
                    ["board_id"] = 3,
                    ["assignee_id"] = 5,
                    ["version"] = 2,
                }));

        foreach (AuthenticationException error in new[] { listError, findError, createError, updateError })
        {
            Assert.Equal(401, error.Status);
            Assert.Equal("authentication_failed", error.Code);
            Assert.Equal("Access token is missing in the request", error.Message);
        }

        Assert.Equal(4, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/posts");
        AssertGet(handler.Requests[1], "https://api.getgist.com/posts/7");
        AssertJsonRequest(handler.Requests[2], HttpMethod.Post, "https://api.getgist.com/posts", """{"idea_id":42}""");
        AssertJsonRequest(handler.Requests[3], HttpMethod.Patch, "https://api.getgist.com/posts/7", UpdatePayloadJson);
    }

    [Fact]
    public async Task PostsHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;
        var attributes = new Dictionary<string, object?> { ["idea_id"] = 42 };

        Task[] calls =
        [
            scope.Client.Posts.ListAsync(cancellationToken: token),
            scope.Client.Posts.FindAsync(7, token),
            scope.Client.Posts.CreateAsync(attributes, token),
            scope.Client.Posts.UpdateAsync(7, attributes, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task PostsPropagateCancellationDuringIoWithoutRetry()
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

        var attributes = new Dictionary<string, object?> { ["idea_id"] = 42 };
        await AssertCanceledAsync((scope, token) => scope.Client.Posts.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) => scope.Client.Posts.FindAsync(7, token));
        await AssertCanceledAsync((scope, token) => scope.Client.Posts.CreateAsync(attributes, token));
        await AssertCanceledAsync((scope, token) => scope.Client.Posts.UpdateAsync(7, attributes, token));
    }
}
