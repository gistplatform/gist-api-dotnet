using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class NewsItemsTests
{
    private const string ShippingPreviewJson =
        """{"review":"shipping-review-token-3","changes":[{"topic_id":42,"idea":"open","next_idea":"shipped","post":"planned","next_post":"planned","state":"published","live_title":"Export reports","can_update_both":true,"notification":"followers","stops_release":false,"shared_release":false,"server_note":"kept"},{"topic_id":57,"idea":"planned","next_idea":"shipped","post":null,"next_post":null,"state":null,"live_title":null,"can_update_both":false,"notification":"none","stops_release":false,"shared_release":false,"server_note":"kept-57"}],"server_extra":"kept"}""";
    private const string InvalidShippingBody =
        """{"errors":[{"code":"invalid_record","message":"Invalid News shipping parameters"}]}""";
    private const string ReadOnlyBody =
        """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
    private const string OAuthBody =
        """{"errors":[{"code":"authentication_failed","message":"Invalid access token"}]}""";
    private const string RateLimitBody = """{"message":"Too many requests"}""";
    private const string UnavailableBody = """{"status":"error","errors":"Unavailable"}""";

    private static TestClientScope Scope(
        MockHttpHandler handler,
        GistClientOptions? options = null,
        TestHooks? hooks = null,
        string token = "tok")
        => new(handler, options ?? new GistClientOptions(), (hooks ?? new TestHooks()).Build(), token);

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static Dictionary<string, object?> Attributes(string title)
        => new() { ["title"] = title };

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

    [Fact]
    [Trait("Operation", "news_items.shipping_preview")]
    [Trait("Case", "RES-427")]
    public async Task ShippingPreviewPreviewsOrderedIdeaIdsWithExplicitFalseAndUnwrapsPreviewWithoutPublishing()
    {
        const string url = "https://api.getgist.com/news_centers/3/news_items/shipping_preview";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"preview\":" + ShippingPreviewJson + ",\"outer_extra\":\"ignored\"}");
        using var scope = Scope(handler);
        var attributes = new Dictionary<string, object?>
        {
            ["idea_ids"] = new[] { 42, 57 },
            ["ship_posts_on_publish"] = false,
        };

        JsonElement? result = await scope.Client.NewsItems.ShippingPreviewAsync(3, attributes);

        Assert.Equal(ShippingPreviewJson, result!.Value.GetRawText());
        Assert.Equal("shipping-review-token-3", result.Value.GetProperty("review").GetString());
        JsonElement changes = result.Value.GetProperty("changes");
        Assert.Equal(2, changes.GetArrayLength());
        Assert.Equal(42, changes[0].GetProperty("topic_id").GetInt32());
        Assert.Equal(57, changes[1].GetProperty("topic_id").GetInt32());
        Assert.Equal("kept", changes[0].GetProperty("server_note").GetString());
        Assert.Equal("kept-57", changes[1].GetProperty("server_note").GetString());
        Assert.Equal("kept", result.Value.GetProperty("server_extra").GetString());
        Assert.False(result.Value.TryGetProperty("outer_extra", out _));
        Assert.Equal(2, attributes.Count);
        Assert.Equal(new[] { 42, 57 }, Assert.IsType<int[]>(attributes["idea_ids"]));
        Assert.Equal(false, attributes["ship_posts_on_publish"]);
        RecordedRequest request = Assert.Single(handler.Requests);
        AssertJsonRequest(request, HttpMethod.Post, url, """{"idea_ids":[42,57],"ship_posts_on_publish":false}""");
        Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
        Assert.DoesNotContain("shipping_review", request.BodyText, StringComparison.Ordinal);
        Assert.All(handler.Requests, item =>
        {
            Assert.Equal(HttpMethod.Post, item.Method);
            Assert.EndsWith("/news_centers/3/news_items/shipping_preview", item.Url, StringComparison.Ordinal);
            Assert.DoesNotContain("/publish", item.Url, StringComparison.Ordinal);
        });
    }

    [Fact]
    [Trait("Operation", "news_items.shipping_preview")]
    [Trait("Case", "RES-428")]
    public async Task ShippingPreviewOmitsBooleanRejectsLocalInputsAndCoversDuplicate422PermissionsAndWriteRetries()
    {
        const string url = "https://api.getgist.com/news_centers/3/news_items/shipping_preview";
        const string encodedUrl = "https://api.getgist.com/news_centers/launch%2F3%20%2B%40%2Ev1/news_items/shipping_preview";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"preview\":" + ShippingPreviewJson + "}")
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, InvalidShippingBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, ReadOnlyBody)
            .EnqueueResponse(HttpStatusCode.Unauthorized, OAuthBody)
            .EnqueueResponse(HttpStatusCode.TooManyRequests, RateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"preview\":" + ShippingPreviewJson + "}")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, UnavailableBody)
            .EnqueueException(() => new TimeoutException("read timeout"));
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-news");
        using var retryingScope = Scope(handler, options, hooks);

        foreach (object? id in new object?[] { null, "", " " })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.NewsItems.ShippingPreviewAsync(
                    id,
                    new Dictionary<string, object?> { ["idea_ids"] = new[] { 42 } }));
            Assert.Equal("news_center_id is required", error.Message);
        }

        foreach (object? id in new object?[] { ".", ".." })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.NewsItems.ShippingPreviewAsync(
                    id,
                    new Dictionary<string, object?> { ["idea_ids"] = new[] { 42 } }));
            Assert.Equal("news_center_id is invalid", error.Message);
        }

        var withReview = new Dictionary<string, object?>
        {
            ["idea_ids"] = new[] { 42 },
            ["shipping_review"] = "never-send",
        };
        ArgumentException rejected = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.NewsItems.ShippingPreviewAsync(3, withReview));
        Assert.Equal("shipping_review is not accepted", rejected.Message);
        Assert.Equal(2, withReview.Count);
        Assert.Equal(new[] { 42 }, Assert.IsType<int[]>(withReview["idea_ids"]));
        Assert.Equal("never-send", withReview["shipping_review"]);
        Assert.Empty(handler.Requests);
        Assert.IsType<NewsItemsResource>(scope.Client.NewsItems);
        Assert.Same(scope.Client.NewsItems, scope.Client.NewsItems);

        var omittedAttributes = new Dictionary<string, object?> { ["idea_ids"] = new[] { 57, 42 } };
        JsonElement? omitted = await scope.Client.NewsItems.ShippingPreviewAsync(3, omittedAttributes);
        Assert.Equal(ShippingPreviewJson, omitted!.Value.GetRawText());
        Assert.Single(omittedAttributes);
        Assert.Equal(new[] { 57, 42 }, Assert.IsType<int[]>(omittedAttributes["idea_ids"]));

        UnprocessableEntityException invalid = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.NewsItems.ShippingPreviewAsync(
                "launch/3 +@.v1",
                new Dictionary<string, object?> { ["idea_ids"] = new[] { 42, 42 } }));
        Assert.Equal(422, invalid.Status);
        Assert.Equal("invalid_record", invalid.Code);
        Assert.Equal("Invalid News shipping parameters", invalid.Message);
        JsonElement detail = Assert.Single(invalid.Errors);
        Assert.Equal("invalid_record", detail.GetProperty("code").GetString());
        Assert.Equal("Invalid News shipping parameters", detail.GetProperty("message").GetString());

        PermissionException readonlyError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.NewsItems.ShippingPreviewAsync(
                3,
                new Dictionary<string, object?>
                {
                    ["idea_ids"] = new[] { 7 },
                    ["ship_posts_on_publish"] = false,
                }));
        Assert.Equal(403, readonlyError.Status);
        Assert.Equal("action_forbidden", readonlyError.Code);
        Assert.Equal("This API key is read only", readonlyError.Message);

        AuthenticationException oauthError = await Assert.ThrowsAsync<AuthenticationException>(
            () => oauthScope.Client.NewsItems.ShippingPreviewAsync(
                3,
                new Dictionary<string, object?> { ["idea_ids"] = new[] { 8 } }));
        Assert.Equal(401, oauthError.Status);
        Assert.Equal("authentication_failed", oauthError.Code);
        Assert.Equal("Invalid access token", oauthError.Message);

        JsonElement? retried = await retryingScope.Client.NewsItems.ShippingPreviewAsync(
            3,
            new Dictionary<string, object?>
            {
                ["idea_ids"] = new[] { 101, 102 },
                ["ship_posts_on_publish"] = false,
            });
        Assert.Equal(ShippingPreviewJson, retried!.Value.GetRawText());

        ServerException unavailable = await Assert.ThrowsAsync<ServerException>(
            () => retryingScope.Client.NewsItems.ShippingPreviewAsync(
                3,
                new Dictionary<string, object?> { ["idea_ids"] = new[] { 201 } }));
        Assert.Equal(503, unavailable.Status);
        Assert.Equal("Unavailable", unavailable.Message);

        ConnectionException timeout = await Assert.ThrowsAsync<ConnectionException>(
            () => retryingScope.Client.NewsItems.ShippingPreviewAsync(
                3,
                new Dictionary<string, object?> { ["idea_ids"] = new[] { 202 } }));
        Assert.IsType<TimeoutException>(timeout.InnerException);

        Assert.Single(hooks.Pauses);
        Assert.Equal(8, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            url,
            """{"idea_ids":[57,42]}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            encodedUrl,
            """{"idea_ids":[42,42]}""");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            url,
            """{"idea_ids":[7],"ship_posts_on_publish":false}""",
            "sk-gist-read-only");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            url,
            """{"idea_ids":[8]}""",
            "oauth-no-news");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            url,
            """{"idea_ids":[101,102],"ship_posts_on_publish":false}""");
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Post,
            url,
            """{"idea_ids":[101,102],"ship_posts_on_publish":false}""");
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Post,
            url,
            """{"idea_ids":[201]}""");
        AssertJsonRequest(
            handler.Requests[7],
            HttpMethod.Post,
            url,
            """{"idea_ids":[202]}""");
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.EndsWith("/news_items/shipping_preview", request.Url, StringComparison.Ordinal);
            Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
            Assert.DoesNotContain("shipping_review", request.BodyText, StringComparison.Ordinal);
            Assert.DoesNotContain("/publish", request.Url, StringComparison.Ordinal);
        });
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", scope.Client.NewsItems.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.NewsItems.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-news", oauthScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-news", oauthScope.Client.NewsItems.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("oauth-no-news", oauthError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", timeout.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", unavailable.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShippingPreviewHonorsPreCanceledTokenAndCancellationDuringIoWithoutRetry()
    {
        var attributes = new Dictionary<string, object?> { ["idea_ids"] = new[] { 42 } };
        var preCanceledHandler = new MockHttpHandler();
        using var preCanceledScope = Scope(preCanceledHandler);
        using var preCanceled = new CancellationTokenSource();
        preCanceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => preCanceledScope.Client.NewsItems.ShippingPreviewAsync(3, attributes, preCanceled.Token));
        Assert.Empty(preCanceledHandler.Requests);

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
        Task call = scope.Client.NewsItems.ShippingPreviewAsync(3, attributes, cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.Single(handler.Requests);
        Assert.Empty(hooks.Pauses);
    }
}
