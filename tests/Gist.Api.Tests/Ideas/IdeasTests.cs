using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Ideas;

public sealed class IdeasTests
{
    private const string IdeaJson =
        """{"id":42,"title":"Export reports as CSV","description":"Download the filtered report.","status":"open","created_at":"2026-12-01T09:00:00.000Z","updated_at":"2026-12-01T09:00:00.000Z"}""";

    private const string PreviewJson =
        """{"topic_id":42,"idea":"open","next_idea":"in_progress","post":"planned","next_post":"planned","state":"published","live_title":"Export reports as CSV","can_update_both":true,"notification":"none","review":"review-token-42","stops_release":false,"shared_release":false}""";

    private static readonly string RenamedIdeaJson = IdeaJson.Replace(
        "\"title\":\"Export reports as CSV\"",
        "\"title\":\"Export filtered reports as CSV\"",
        StringComparison.Ordinal);

    private static readonly string UpdatedIdeaJson = RenamedIdeaJson.Replace(
        "\"description\":\"Download the filtered report.\"",
        "\"description\":\"Download the selected rows.\"",
        StringComparison.Ordinal);

    private static readonly string NullDescriptionIdeaJson = IdeaJson.Replace(
        "\"description\":\"Download the filtered report.\"",
        "\"description\":null",
        StringComparison.Ordinal);

    private static readonly string InProgressIdeaJson = IdeaJson.Replace(
        "\"status\":\"open\"",
        "\"status\":\"in_progress\"",
        StringComparison.Ordinal)
        .Replace(
            "\"updated_at\":\"2026-12-01T09:00:00.000Z\"",
            "\"updated_at\":\"2026-12-29T12:00:00.000Z\"",
            StringComparison.Ordinal);

    private static readonly string PlannedIdeaJson = IdeaJson.Replace(
        "\"status\":\"open\"",
        "\"status\":\"planned\"",
        StringComparison.Ordinal);

    private static readonly string PlannedPreviewJson = PreviewJson.Replace(
        "\"next_idea\":\"in_progress\"",
        "\"next_idea\":\"planned\"",
        StringComparison.Ordinal);

    private static TestClientScope Scope(
        MockHttpHandler handler,
        GistClientOptions? options = null,
        TestHooks? hooks = null)
        => new(handler, options ?? new GistClientOptions(), (hooks ?? new TestHooks()).Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static void AssertGet(RecordedRequest request, string url, string token = "tok")
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal($"Bearer {token}", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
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
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal(body, request.BodyText);
    }

    [Fact]
    [Trait("Operation", "ideas.list")]
    [Trait("Case", "RES-363")]
    public async Task ListSendsFiltersAndPagingAndReturnsIdeasPage()
    {
        const string url = "https://api.getgist.com/ideas?q=export+report&status=open&page=2&per_page=20";
        string pageJson = "{\"first\":\"" + url + "\",\"last\":\"" + url + "\"}";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ideas\":[" + IdeaJson + "],\"total_count\":1,\"pages\":" + pageJson + "}");
        using var scope = Scope(handler);

        Page page = await scope.Client.Ideas.ListAsync(new Dictionary<string, object?>
        {
            ["q"] = "export report",
            ["status"] = "open",
            ["page"] = 2,
            ["per_page"] = 20,
        });

        Assert.Equal(new[] { IdeaJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(url, page.Pages["first"].GetString());
        Assert.Equal(url, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "ideas.list")]
    [Trait("Case", "RES-364")]
    public async Task ListRetainsFiltersAcrossNextPageAndStopsAtBlankIdeasPage()
    {
        const string firstUrl = "https://api.getgist.com/ideas?q=export+report&status=open&page=1&per_page=1";
        const string nextUrl = "https://api.getgist.com/ideas?q=export+report&status=open&page=2&per_page=1";
        string firstBody = "{\"ideas\":[" + IdeaJson
            + "],\"total_count\":1,\"pages\":{\"first\":\"" + firstUrl
            + "\",\"next\":\"" + nextUrl + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"ideas\":[],\"total_count\":1,\"pages\":{}}");
        using var scope = Scope(handler);

        Page firstPage = await scope.Client.Ideas.ListAsync(new Dictionary<string, object?>
        {
            ["q"] = "export report",
            ["status"] = "open",
            ["page"] = 1,
            ["per_page"] = 1,
        });

        Assert.Equal(new[] { IdeaJson }, Records(firstPage));
        Assert.Equal(nextUrl, firstPage.Pages["next"].GetString());
        Assert.True(firstPage.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), firstUrl);

        Page? lastPage = await firstPage.NextPageAsync();

        Assert.NotNull(lastPage);
        Assert.Empty(lastPage!);
        Assert.Empty(lastPage!.Pages);
        Assert.False(lastPage.HasNextPage);
        Assert.Null(await lastPage.NextPageAsync());
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
    }

    [Fact]
    [Trait("Operation", "ideas.find")]
    [Trait("Case", "RES-365")]
    public async Task FindFetchesIdeaByIdAndUnwrapsIdeaEnvelope()
    {
        const string url = "https://api.getgist.com/ideas/42";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"idea\":" + IdeaJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Ideas.FindAsync(42);

        Assert.Equal(IdeaJson, result!.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "ideas.find")]
    [Trait("Case", "RES-366")]
    public async Task FindKeepsIdeaId42SeparateFromLinkedPostId7()
    {
        const string ideaUrl = "https://api.getgist.com/ideas/42";
        const string postIdUrl = "https://api.getgist.com/ideas/7";
        const string errorBody =
            """{"errors":[{"code":"not_found","field":"id","value":"7","message":"Couldn't find Idea"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"idea\":" + IdeaJson + "}")
            .EnqueueResponse(HttpStatusCode.NotFound, errorBody);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Ideas.FindAsync(42);
        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Ideas.FindAsync(7));

        Assert.Equal(IdeaJson, result!.Value.GetRawText());
        Assert.Equal(404, error.Status);
        Assert.Equal("not_found", error.Code);
        Assert.Equal("Couldn't find Idea", error.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], ideaUrl);
        AssertGet(handler.Requests[1], postIdUrl);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Url.Contains("/posts/", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "ideas.create")]
    [Trait("Case", "RES-367")]
    public async Task CreatePostsFlatIdeaAttributesAndUnwrapsIdeaEnvelope()
    {
        const string url = "https://api.getgist.com/ideas";
        var attributes = new Dictionary<string, object?>
        {
            ["title"] = "Export reports as CSV",
            ["description"] = "Download the filtered report.",
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"idea\":" + IdeaJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Ideas.CreateAsync(attributes);

        Assert.Equal(IdeaJson, result!.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"title":"Export reports as CSV","description":"Download the filtered report."}""");
        Assert.Equal(2, attributes.Count);
        Assert.Equal("Export reports as CSV", attributes["title"]);
        Assert.Equal("Download the filtered report.", attributes["description"]);
    }

    [Fact]
    [Trait("Operation", "ideas.create")]
    [Trait("Case", "RES-368")]
    public async Task CreateSurfacesHiddenWorkspace404()
    {
        const string url = "https://api.getgist.com/ideas";
        const string errorBody =
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Idea"}]}""";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.NotFound, errorBody);
        using var scope = Scope(handler);

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Ideas.CreateAsync(new Dictionary<string, object?> { ["title"] = "Roadmap" }));

        Assert.Equal(404, error.Status);
        Assert.Equal("not_found", error.Code);
        Assert.Equal("Couldn't find Idea", error.Message);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"title":"Roadmap"}""");
    }

    [Fact]
    [Trait("Operation", "ideas.update")]
    [Trait("Case", "RES-369")]
    public async Task UpdatePatchesFlatIdeaAttributesAndUnwrapsIdeaEnvelope()
    {
        const string url = "https://api.getgist.com/ideas/42";
        var attributes = new Dictionary<string, object?>
        {
            ["title"] = "Export filtered reports as CSV",
            ["description"] = "Download the selected rows.",
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"idea\":" + UpdatedIdeaJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Ideas.UpdateAsync(42, attributes);

        Assert.Equal(UpdatedIdeaJson, result!.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            url,
            """{"title":"Export filtered reports as CSV","description":"Download the selected rows."}""");
        Assert.Equal(2, attributes.Count);
        Assert.Equal("Export filtered reports as CSV", attributes["title"]);
        Assert.Equal("Download the selected rows.", attributes["description"]);
    }

    [Fact]
    [Trait("Operation", "ideas.update")]
    [Trait("Case", "RES-370")]
    public async Task UpdateClearsDescriptionWithExplicitNullAndPreservesDescriptionWhenOmitted()
    {
        const string url = "https://api.getgist.com/ideas/42";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"idea\":" + NullDescriptionIdeaJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"idea\":" + RenamedIdeaJson + "}");
        using var scope = Scope(handler);
        var attrs = new Dictionary<string, object?> { ["title"] = "Export filtered reports as CSV" };

        JsonElement? nullResult = await scope.Client.Ideas.UpdateAsync(
            42,
            new Dictionary<string, object?> { ["description"] = null });
        JsonElement? omittedResult = await scope.Client.Ideas.UpdateAsync(42, attrs);

        Assert.Equal(JsonValueKind.Null, nullResult!.Value.GetProperty("description").ValueKind);
        Assert.Equal("Download the filtered report.", omittedResult!.Value.GetProperty("description").GetString());
        Assert.Single(attrs);
        Assert.Equal("Export filtered reports as CSV", attrs["title"]);
        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Patch, url, """{"description":null}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Patch,
            url,
            """{"title":"Export filtered reports as CSV"}""");
        Assert.DoesNotContain("description", handler.Requests[1].BodyText, StringComparison.Ordinal);
        Assert.All(
            handler.Requests,
            request => Assert.DoesNotContain("version", request.BodyText, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "ideas.status_preview")]
    [Trait("Case", "RES-371")]
    public async Task StatusPreviewPostsStatusAndUnwrapsReviewPreview()
    {
        const string url = "https://api.getgist.com/ideas/42/status_preview";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"preview\":" + PreviewJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Ideas.StatusPreviewAsync(
            42,
            new Dictionary<string, object?> { ["status"] = "in_progress" });

        Assert.Equal(PreviewJson, result!.Value.GetRawText());
        Assert.Equal("review-token-42", result.Value.GetProperty("review").GetString());
        Assert.Equal("in_progress", result.Value.GetProperty("next_idea").GetString());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"status":"in_progress"}""");
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Url.Contains("change_status", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "ideas.status_preview")]
    [Trait("Case", "RES-372")]
    public async Task StatusPreviewPreservesExplicitFalseUpdateBothAndReturnsReviewWithoutWriting()
    {
        const string url = "https://api.getgist.com/ideas/42/status_preview";
        var attrs = new Dictionary<string, object?>
        {
            ["status"] = "in_progress",
            ["update_both"] = false,
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"preview\":" + PreviewJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Ideas.StatusPreviewAsync(42, attrs);

        Assert.Equal(PreviewJson, result!.Value.GetRawText());
        Assert.Equal("review-token-42", result.Value.GetProperty("review").GetString());
        Assert.True(result.Value.GetProperty("can_update_both").GetBoolean());
        Assert.False(result.Value.TryGetProperty("version", out _));
        Assert.Equal(2, attrs.Count);
        Assert.Equal("in_progress", attrs["status"]);
        Assert.Equal(false, attrs["update_both"]);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"status":"in_progress","update_both":false}""");
        Assert.Contains("\"update_both\":false", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("review", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("version", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("post", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain(
            handler.Requests,
            request => !request.Url.EndsWith("/ideas/42/status_preview", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "ideas.change_status")]
    [Trait("Case", "RES-373")]
    public async Task ChangeStatusAppliesCallerApprovedReviewAndUnwrapsUpdatedIdea()
    {
        const string url = "https://api.getgist.com/ideas/42/change_status";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"idea\":" + InProgressIdeaJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Ideas.ChangeStatusAsync(42, new Dictionary<string, object?>
        {
            ["status"] = "in_progress",
            ["review"] = "review-token-42",
        });

        Assert.Equal(InProgressIdeaJson, result!.Value.GetRawText());
        Assert.Equal("in_progress", result.Value.GetProperty("status").GetString());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"status":"in_progress","review":"review-token-42"}""");
        Assert.DoesNotContain("version", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get
                || request.Url.Contains("status_preview", StringComparison.Ordinal)
                || request.Url.EndsWith("/ideas/42", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "ideas.change_status")]
    [Trait("Case", "RES-374")]
    public async Task ChangeStatusRejectsStaleReview409AndNeverRefreshesOrResubmits()
    {
        const string url = "https://api.getgist.com/ideas/42/change_status";
        const string conflictBody =
            """{"errors":[{"code":"not_valid","field":"post","value":null,"message":"Feedback changed or already exists"}]}""";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.Conflict, conflictBody);
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        ApiException error = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.Ideas.ChangeStatusAsync(42, new Dictionary<string, object?>
            {
                ["status"] = "in_progress",
                ["review"] = "stale-review-token",
            }));

        Assert.Equal(typeof(ApiException), error.GetType());
        Assert.Equal(409, error.Status);
        Assert.Equal("not_valid", error.Code);
        Assert.Equal("Feedback changed or already exists", error.Message);
        JsonElement structured = Assert.Single(error.Errors);
        Assert.Equal("post", structured.GetProperty("field").GetString());
        Assert.Equal(JsonValueKind.Null, structured.GetProperty("value").ValueKind);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"status":"in_progress","review":"stale-review-token"}""");
        Assert.Empty(hooks.Pauses);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get
                || request.Url.Contains("status_preview", StringComparison.Ordinal)
                || request.Url.EndsWith("/ideas/42", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RequiresExplicitCallerApprovalBetweenPreviewAndChange()
    {
        const string previewUrl = "https://api.getgist.com/ideas/42/status_preview";
        const string changeUrl = "https://api.getgist.com/ideas/42/change_status";
        const string updateUrl = "https://api.getgist.com/ideas/42";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        const string conflictBody =
            """{"errors":[{"code":"not_valid","field":"post","value":null,"message":"Feedback changed or already exists"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"preview\":" + PlannedPreviewJson + "}")
            .EnqueueResponse(HttpStatusCode.Conflict, conflictBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"idea\":" + PlannedIdeaJson + "}")
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody);
        using var scope = Scope(handler);

        JsonElement? reviewed = await scope.Client.Ideas.StatusPreviewAsync(
            42,
            new Dictionary<string, object?> { ["status"] = "planned" });
        ApiException conflict = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.Ideas.StatusPreviewAsync(42, new Dictionary<string, object?>
            {
                ["status"] = "planned",
                ["update_both"] = true,
            }));
        UnprocessableEntityException withoutReview = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Ideas.ChangeStatusAsync(
                42,
                new Dictionary<string, object?> { ["status"] = "planned" }));
        JsonElement? changed = await scope.Client.Ideas.ChangeStatusAsync(42, new Dictionary<string, object?>
        {
            ["status"] = "planned",
            ["review"] = reviewed!.Value.GetProperty("review").GetString(),
        });
        UnprocessableEntityException invalidUpdate = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Ideas.UpdateAsync(42, new Dictionary<string, object?>
            {
                ["title"] = "Changed",
                ["status"] = "shipped",
            }));

        Assert.Equal("review-token-42", reviewed.Value.GetProperty("review").GetString());
        Assert.Equal(409, conflict.Status);
        Assert.Equal("not_valid", conflict.Code);
        Assert.Equal("Feedback changed or already exists", conflict.Message);
        Assert.Equal(422, withoutReview.Status);
        Assert.Equal("invalid_record", withoutReview.Code);
        Assert.Equal("planned", changed!.Value.GetProperty("status").GetString());
        Assert.Equal(422, invalidUpdate.Status);
        Assert.Equal("Invalid Feedback parameters", invalidUpdate.Message);
        Assert.Equal(5, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            previewUrl,
            """{"status":"planned"}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            previewUrl,
            """{"status":"planned","update_both":true}""");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            changeUrl,
            """{"status":"planned"}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            changeUrl,
            """{"status":"planned","review":"review-token-42"}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Patch,
            updateUrl,
            """{"title":"Changed","status":"shipped"}""");
    }

    [Fact]
    public async Task IdeasMapAuthenticationHiddenWorkspacePermissionAndValidationErrors()
    {
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        const string readOnlyBody =
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        const string notFoundBody =
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Idea"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.Unauthorized,
                """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""")
            .EnqueueResponse(HttpStatusCode.NotFound, notFoundBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, readOnlyBody)
            .EnqueueResponse(HttpStatusCode.NotFound, notFoundBody);
        using var scope = Scope(handler);

        AuthenticationException auth = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Ideas.ListAsync(new Dictionary<string, object?> { ["q"] = "private" }));
        NotFoundException hidden = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Ideas.ListAsync(new Dictionary<string, object?> { ["q"] = "hidden" }));
        UnprocessableEntityException blankTitle = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Ideas.CreateAsync(new Dictionary<string, object?> { ["title"] = "" }));
        PermissionException createDenied = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Ideas.CreateAsync(new Dictionary<string, object?> { ["title"] = "Denied" }));
        PermissionException updateDenied = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Ideas.UpdateAsync(42, new Dictionary<string, object?> { ["title"] = "Denied" }));
        UnprocessableEntityException unknownStatus = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Ideas.ListAsync(new Dictionary<string, object?> { ["status"] = "unknown" }));
        PermissionException previewDenied = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Ideas.StatusPreviewAsync(
                42,
                new Dictionary<string, object?> { ["status"] = "planned" }));
        PermissionException readOnly = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Ideas.ChangeStatusAsync(
                42,
                new Dictionary<string, object?> { ["status"] = "planned" }));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Ideas.FindAsync(99));

        Assert.Equal(401, auth.Status);
        Assert.Equal("authentication_failed", auth.Code);
        Assert.Equal("Access token is missing in the request", auth.Message);
        Assert.Equal(404, hidden.Status);
        Assert.Equal("not_found", hidden.Code);
        Assert.Equal("Couldn't find Idea", hidden.Message);
        Assert.Equal(422, blankTitle.Status);
        Assert.Equal("invalid_record", blankTitle.Code);
        Assert.Equal("Invalid Feedback parameters", blankTitle.Message);
        Assert.Equal(403, createDenied.Status);
        Assert.Equal("action_forbidden", createDenied.Code);
        Assert.Equal("Feedback access denied", createDenied.Message);
        Assert.Equal(403, updateDenied.Status);
        Assert.Equal("Feedback access denied", updateDenied.Message);
        Assert.Equal(422, unknownStatus.Status);
        Assert.Equal("Invalid Feedback parameters", unknownStatus.Message);
        Assert.Equal(403, previewDenied.Status);
        Assert.Equal("Feedback access denied", previewDenied.Message);
        Assert.Equal(403, readOnly.Status);
        Assert.Equal("This API key is read only", readOnly.Message);
        Assert.Equal(404, missing.Status);
        Assert.Equal("Couldn't find Idea", missing.Message);
        Assert.Equal(9, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/ideas?q=private");
        AssertGet(handler.Requests[1], "https://api.getgist.com/ideas?q=hidden");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/ideas",
            """{"title":""}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            "https://api.getgist.com/ideas",
            """{"title":"Denied"}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Patch,
            "https://api.getgist.com/ideas/42",
            """{"title":"Denied"}""");
        AssertGet(handler.Requests[5], "https://api.getgist.com/ideas?status=unknown");
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/42/status_preview",
            """{"status":"planned"}""");
        AssertJsonRequest(
            handler.Requests[7],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/42/change_status",
            """{"status":"planned"}""");
        AssertGet(handler.Requests[8], "https://api.getgist.com/ideas/99");
    }

    [Fact]
    public async Task IdeasRetry429WritesAndTransientGetFailures()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Unavailable"}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"ideas":[],"total_count":0,"pages":{}}""")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"idea\":" + IdeaJson + "}")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Unavailable"}""")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Unavailable"}""")
            .EnqueueException(() => new TimeoutException("read timeout"));
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        Page list = await scope.Client.Ideas.ListAsync(new Dictionary<string, object?> { ["q"] = "retry" });
        JsonElement? created = await scope.Client.Ideas.CreateAsync(
            new Dictionary<string, object?> { ["title"] = "Retry" });
        ServerException updateError = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.Ideas.UpdateAsync(42, new Dictionary<string, object?> { ["title"] = "Lost" }));
        ServerException previewError = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.Ideas.StatusPreviewAsync(
                42,
                new Dictionary<string, object?> { ["status"] = "planned" }));
        ConnectionException lostChange = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.Ideas.ChangeStatusAsync(42, new Dictionary<string, object?>
            {
                ["status"] = "planned",
                ["review"] = "lost-review",
            }));

        Assert.Empty(list);
        Assert.Equal(IdeaJson, created!.Value.GetRawText());
        Assert.Equal(503, updateError.Status);
        Assert.Equal("Unavailable", updateError.Message);
        Assert.Equal(503, previewError.Status);
        Assert.Equal("Unavailable", previewError.Message);
        Assert.IsType<TimeoutException>(lostChange.InnerException);
        Assert.Equal(7, handler.Requests.Count);
        Assert.Equal(2, hooks.Pauses.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/ideas?q=retry");
        AssertGet(handler.Requests[1], "https://api.getgist.com/ideas?q=retry");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/ideas",
            """{"title":"Retry"}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            "https://api.getgist.com/ideas",
            """{"title":"Retry"}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Patch,
            "https://api.getgist.com/ideas/42",
            """{"title":"Lost"}""");
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/42/status_preview",
            """{"status":"planned"}""");
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/42/change_status",
            """{"status":"planned","review":"lost-review"}""");
    }

    [Fact]
    public async Task IdeaWritesAreNotRetriedAfterLostResponseOr503()
    {
        Func<GistClient, Task>[] calls =
        [
            client => client.Ideas.CreateAsync(new Dictionary<string, object?> { ["title"] = "Lost" }),
            client => client.Ideas.UpdateAsync(42, new Dictionary<string, object?> { ["title"] = "Lost" }),
            client => client.Ideas.StatusPreviewAsync(42, new Dictionary<string, object?> { ["status"] = "planned" }),
            client => client.Ideas.ChangeStatusAsync(42, new Dictionary<string, object?>
            {
                ["status"] = "planned",
                ["review"] = "lost-review",
            }),
        ];
        HttpMethod[] methods = [HttpMethod.Post, HttpMethod.Patch, HttpMethod.Post, HttpMethod.Post];
        string[] urls =
        [
            "https://api.getgist.com/ideas",
            "https://api.getgist.com/ideas/42",
            "https://api.getgist.com/ideas/42/status_preview",
            "https://api.getgist.com/ideas/42/change_status",
        ];
        string[] bodies =
        [
            """{"title":"Lost"}""",
            """{"title":"Lost"}""",
            """{"status":"planned"}""",
            """{"status":"planned","review":"lost-review"}""",
        ];

        for (int index = 0; index < calls.Length; index++)
        {
            var lostHandler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
            var lostHooks = new TestHooks();
            using var lostScope = Scope(lostHandler, new GistClientOptions { MaxRetries = 2 }, lostHooks);

            ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => calls[index](lostScope.Client));

            Assert.IsType<TimeoutException>(error.InnerException);
            AssertJsonRequest(
                Assert.Single(lostHandler.Requests),
                methods[index],
                urls[index],
                bodies[index]);
            Assert.Empty(lostHooks.Pauses);

            var unavailableHandler = new MockHttpHandler().EnqueueResponse(
                HttpStatusCode.ServiceUnavailable,
                """{"status":"error","errors":"Unavailable"}""");
            var unavailableHooks = new TestHooks();
            using var unavailableScope = Scope(
                unavailableHandler,
                new GistClientOptions { MaxRetries = 2 },
                unavailableHooks);

            ServerException unavailable = await Assert.ThrowsAsync<ServerException>(
                () => calls[index](unavailableScope.Client));

            Assert.Equal(503, unavailable.Status);
            Assert.Equal("Unavailable", unavailable.Message);
            AssertJsonRequest(
                Assert.Single(unavailableHandler.Requests),
                methods[index],
                urls[index],
                bodies[index]);
            Assert.Empty(unavailableHooks.Pauses);
        }
    }

    [Fact]
    public async Task IdeaIdMethodsValidateIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var attrs = new Dictionary<string, object?> { ["status"] = "planned" };

        foreach (object? id in required)
        {
            ArgumentException find = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.FindAsync(id));
            Assert.Equal("id is required", find.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.UpdateAsync(id, attrs));
            Assert.Equal("id is required", update.Message);
            ArgumentException preview = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.StatusPreviewAsync(id, attrs));
            Assert.Equal("id is required", preview.Message);
            ArgumentException change = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.ChangeStatusAsync(id, attrs));
            Assert.Equal("id is required", change.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException find = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.FindAsync(id));
            Assert.Equal("id is invalid", find.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.UpdateAsync(id, attrs));
            Assert.Equal("id is invalid", update.Message);
            ArgumentException preview = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.StatusPreviewAsync(id, attrs));
            Assert.Equal("id is invalid", preview.Message);
            ArgumentException change = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Ideas.ChangeStatusAsync(id, attrs));
            Assert.Equal("id is invalid", change.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task IdeaWritesWithOmittedAttributesSendEmptyObjects()
    {
        const string ideaBody = "{\"idea\":" + IdeaJson + "}";
        const string previewBody = "{\"preview\":" + PreviewJson + "}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, ideaBody)
            .EnqueueResponse(HttpStatusCode.OK, ideaBody)
            .EnqueueResponse(HttpStatusCode.OK, previewBody)
            .EnqueueResponse(HttpStatusCode.OK, ideaBody);
        using var scope = Scope(handler);

        await scope.Client.Ideas.CreateAsync();
        await scope.Client.Ideas.UpdateAsync(42);
        await scope.Client.Ideas.StatusPreviewAsync(42);
        await scope.Client.Ideas.ChangeStatusAsync(42);

        Assert.Equal(4, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, "https://api.getgist.com/ideas", "{}");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Patch, "https://api.getgist.com/ideas/42", "{}");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/42/status_preview",
            "{}");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/42/change_status",
            "{}");
    }

    [Fact]
    public async Task IdeasReaderIsStable()
    {
        using var scope = Scope(new MockHttpHandler());
        IdeasResource ideas = scope.Client.Ideas;

        Assert.IsType<IdeasResource>(ideas);
        Assert.Same(ideas, scope.Client.Ideas);
        IdeasResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => scope.Client.Ideas)));
        Assert.All(threads, item => Assert.Same(ideas, item));
    }

    [Fact]
    public async Task IdeasHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;
        var attrs = new Dictionary<string, object?> { ["status"] = "planned" };

        Task[] calls =
        [
            scope.Client.Ideas.ListAsync(cancellationToken: token),
            scope.Client.Ideas.FindAsync(42, token),
            scope.Client.Ideas.CreateAsync(new Dictionary<string, object?> { ["title"] = "Canceled" }, token),
            scope.Client.Ideas.UpdateAsync(42, attrs, token),
            scope.Client.Ideas.StatusPreviewAsync(42, attrs, token),
            scope.Client.Ideas.ChangeStatusAsync(42, attrs, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task IdeasPropagateCancellationDuringIoWithoutRetry()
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

        var attrs = new Dictionary<string, object?> { ["status"] = "planned" };
        await AssertCanceledAsync((scope, token) => scope.Client.Ideas.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) => scope.Client.Ideas.FindAsync(42, token));
        await AssertCanceledAsync((scope, token) => scope.Client.Ideas.CreateAsync(
            new Dictionary<string, object?> { ["title"] = "Canceled" },
            token));
        await AssertCanceledAsync((scope, token) => scope.Client.Ideas.UpdateAsync(42, attrs, token));
        await AssertCanceledAsync((scope, token) => scope.Client.Ideas.StatusPreviewAsync(42, attrs, token));
        await AssertCanceledAsync((scope, token) => scope.Client.Ideas.ChangeStatusAsync(42, attrs, token));
    }
}
