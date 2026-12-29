using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Feedback;

public sealed class InsightsTests
{
    private const string InsightJson =
        """{"id":42,"origin":"external","quote":"Export all results","kind":"asked","said_at":"2026-12-01T09:00:00.000Z","source_name":"Requests","source_url":"https://example.org/cases/12","external_id":"case-12","conversation_id":null,"message_id":null,"quote_start":null,"quote_length":null,"idea_id":7,"contact_id":9,"found_by_ai":false}""";

    private const string NativeInsightJson =
        """{"id":43,"origin":"gist","quote":"Export","kind":"asked","said_at":"2026-12-02T10:00:00.000Z","source_name":null,"source_url":null,"external_id":null,"conversation_id":42,"message_id":7,"quote_start":0,"quote_length":6,"idea_id":7,"contact_id":9,"found_by_ai":false}""";

    private const string SecondInsightJson =
        """{"id":44,"origin":"external","quote":"Export selected rows","kind":"asked","said_at":"2026-12-01T09:00:00.000Z","source_name":"Requests","source_url":"https://example.org/cases/12","external_id":"case-12","conversation_id":null,"message_id":null,"quote_start":null,"quote_length":null,"idea_id":7,"contact_id":9,"found_by_ai":false}""";

    private const string UpdatedInsightJson =
        """{"id":42,"origin":"external","quote":"Export all rows","kind":"struggled","said_at":"2026-12-02T10:00:00.000Z","source_name":"Support call","source_url":"https://example.org/cases/13","external_id":"case-13","conversation_id":null,"message_id":null,"quote_start":null,"quote_length":null,"idea_id":8,"contact_id":9,"found_by_ai":false}""";

    private static readonly string ClearedInsightJson = InsightJson
        .Replace("\"idea_id\":7", "\"idea_id\":null", StringComparison.Ordinal)
        .Replace(
            "\"source_url\":\"https://example.org/cases/12\"",
            "\"source_url\":null",
            StringComparison.Ordinal);

    private const string CreatePayloadJson =
        """{"origin":"external","kind":"asked","quote":"Export","said_at":"2026-12-01T09:00:00Z"}""";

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
    [Trait("Operation", "insights.list")]
    [Trait("Case", "RES-389")]
    public async Task ListSendsFiltersAndPagingAndReturnsInsightsPage()
    {
        const string url = "https://api.getgist.com/insights?q=Export+report&origin=external&source_name=Support+call&kind=asked&idea_id=7&page=2&per_page=20";
        string pageJson = "{\"first\":\"" + url + "\",\"last\":\"" + url + "\"}";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"insights\":[" + InsightJson + "],\"total_count\":1,\"pages\":" + pageJson + "}");
        using var scope = Scope(handler);
        var query = new Dictionary<string, object?>
        {
            ["q"] = "Export report",
            ["origin"] = "external",
            ["source_name"] = "Support call",
            ["kind"] = "asked",
            ["idea_id"] = 7,
            ["page"] = 2,
            ["per_page"] = 20,
        };

        Page page = await scope.Client.Insights.ListAsync(query);

        Assert.Equal(new[] { InsightJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(url, page.Pages["first"].GetString());
        Assert.Equal(url, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        Assert.Equal(7, query.Count);
        Assert.Equal("Export report", query["q"]);
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "insights.list")]
    [Trait("Case", "RES-390")]
    public async Task ListAppliesDateFiltersAcrossNextPageAndKeepsTotalCountOnWire()
    {
        const string firstUrl = "https://api.getgist.com/insights?from=2026-01-01&to=2026-02-01&page=1&per_page=1";
        const string nextUrl = "https://api.getgist.com/insights?from=2026-01-01&to=2026-02-01&page=2&per_page=1";
        string firstBody = "{\"insights\":[" + InsightJson
            + "],\"total_count\":2,\"pages\":{\"first\":\"" + firstUrl
            + "\",\"next\":\"" + nextUrl + "\",\"last\":\"" + nextUrl + "\"}}";
        string nextBody = "{\"insights\":[" + SecondInsightJson + "],\"total_count\":2,\"pages\":{}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(HttpStatusCode.OK, nextBody);
        using var scope = Scope(handler);

        Page firstPage = await scope.Client.Insights.ListAsync(new Dictionary<string, object?>
        {
            ["from"] = "2026-01-01",
            ["to"] = "2026-02-01",
            ["page"] = 1,
            ["per_page"] = 1,
        });

        Assert.Equal(new[] { InsightJson }, Records(firstPage));
        Assert.Equal(3, firstPage.Pages.Count);
        Assert.Equal(firstUrl, firstPage.Pages["first"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["next"].GetString());
        Assert.Equal(nextUrl, firstPage.Pages["last"].GetString());
        Assert.True(firstPage.HasNextPage);
        Assert.Null(typeof(Page).GetProperty("TotalCount"));
        AssertGet(Assert.Single(handler.Requests), firstUrl);

        Page? lastPage = await firstPage.NextPageAsync();

        Assert.NotNull(lastPage);
        Assert.Equal(new[] { SecondInsightJson }, Records(lastPage!));
        Assert.Empty(lastPage!.Pages);
        Assert.False(lastPage.HasNextPage);
        Assert.Null(await lastPage.NextPageAsync());
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
    }

    [Fact]
    [Trait("Operation", "insights.find")]
    [Trait("Case", "RES-391")]
    public async Task FindFetchesInsightByIdAndUnwrapsInsightEnvelope()
    {
        const string url = "https://api.getgist.com/insights/42";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"insight\":" + InsightJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Insights.FindAsync(42);

        Assert.Equal(InsightJson, result!.Value.GetRawText());
        Assert.Equal(7, result.Value.GetProperty("idea_id").GetInt32());
        Assert.Equal(9, result.Value.GetProperty("contact_id").GetInt32());
        Assert.False(result.Value.GetProperty("found_by_ai").GetBoolean());
        Assert.Equal("https://example.org/cases/12", result.Value.GetProperty("source_url").GetString());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("conversation_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("message_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("quote_start").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("quote_length").ValueKind);
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "insights.find")]
    [Trait("Case", "RES-392")]
    public async Task FindAllowsReadOnlyKeysAndSurfacesPermissionDenial()
    {
        const string readonlyUrl = "https://api.getgist.com/insights/42";
        const string deniedUrl = "https://api.getgist.com/insights/43";
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + InsightJson + "}")
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody);
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-insights");

        JsonElement? result = await readonlyScope.Client.Insights.FindAsync(42);
        PermissionException error = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Insights.FindAsync(43));

        Assert.Equal(InsightJson, result!.Value.GetRawText());
        Assert.Equal(403, error.Status);
        Assert.Equal("action_forbidden", error.Code);
        Assert.Equal("Feedback access denied", error.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], readonlyUrl, "sk-gist-read-only");
        AssertGet(handler.Requests[1], deniedUrl, "oauth-no-insights");
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Operation", "insights.create")]
    [Trait("Case", "RES-393")]
    public async Task CreateCapturesExternalEvidenceAndUnwrapsInsightEnvelope()
    {
        const string url = "https://api.getgist.com/insights";
        const string body =
            """{"origin":"external","kind":"asked","quote":"Export all results","said_at":"2026-12-01T09:00:00Z","source_name":"Requests","source_url":"https://example.org/cases/12","external_id":"case-12","idea_id":7,"contact_id":9,"request_id":"case-12"}""";
        var attributes = new Dictionary<string, object?>
        {
            ["origin"] = "external",
            ["kind"] = "asked",
            ["quote"] = "Export all results",
            ["said_at"] = "2026-12-01T09:00:00Z",
            ["source_name"] = "Requests",
            ["source_url"] = "https://example.org/cases/12",
            ["external_id"] = "case-12",
            ["idea_id"] = 7,
            ["contact_id"] = 9,
            ["request_id"] = "case-12",
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"insight\":" + InsightJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Insights.CreateAsync(attributes);

        Assert.Equal(InsightJson, result!.Value.GetRawText());
        Assert.Equal(10, attributes.Count);
        Assert.Equal("external", attributes["origin"]);
        Assert.Equal("case-12", attributes["request_id"]);
        AssertJsonRequest(Assert.Single(handler.Requests), HttpMethod.Post, url, body);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get
                || request.Url.Contains('?', StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "insights.create")]
    [Trait("Case", "RES-394")]
    public async Task CreateCapturesGistQuoteWithZeroOffsetsAndSurfacesDisabledExternalCaptureAndRequestIdConflicts()
    {
        const string url = "https://api.getgist.com/insights";
        const string conflictBody =
            """{"errors":[{"code":"not_unique","field":"request_id","value":null,"message":"Request already used"}]}""";
        const string disabledBody =
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Insight"}]}""";
        var gistAttributes = new Dictionary<string, object?>
        {
            ["origin"] = "gist",
            ["conversation_id"] = 42,
            ["message_id"] = 7,
            ["quote"] = "Export",
            ["quote_start"] = 0,
            ["quote_length"] = 6,
            ["kind"] = "asked",
            ["idea_id"] = 7,
            ["request_id"] = "gist-1",
        };
        var conflictAttributes = new Dictionary<string, object?>
        {
            ["origin"] = "gist",
            ["conversation_id"] = 42,
            ["message_id"] = 7,
            ["quote"] = "Export",
            ["quote_start"] = 0,
            ["quote_length"] = 6,
            ["kind"] = "struggled",
            ["idea_id"] = 7,
            ["request_id"] = "gist-1",
        };
        var disabledAttributes = new Dictionary<string, object?>
        {
            ["origin"] = "external",
            ["kind"] = "asked",
            ["quote"] = "Export",
            ["said_at"] = "2026-12-01T09:00:00Z",
            ["request_id"] = "disabled-1",
        };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + NativeInsightJson + "}")
            .EnqueueResponse(HttpStatusCode.Conflict, conflictBody)
            .EnqueueResponse(HttpStatusCode.NotFound, disabledBody);
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        JsonElement? result = await scope.Client.Insights.CreateAsync(gistAttributes);
        ApiException conflict = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.Insights.CreateAsync(conflictAttributes));
        NotFoundException disabled = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Insights.CreateAsync(disabledAttributes));

        Assert.Equal(NativeInsightJson, result!.Value.GetRawText());
        Assert.Equal("Export", result.Value.GetProperty("quote").GetString());
        Assert.Equal(0, result.Value.GetProperty("quote_start").GetInt32());
        Assert.Equal(6, result.Value.GetProperty("quote_length").GetInt32());
        Assert.Equal(42, result.Value.GetProperty("conversation_id").GetInt32());
        Assert.Equal(7, result.Value.GetProperty("message_id").GetInt32());
        Assert.False(result.Value.TryGetProperty("request_id", out _));
        Assert.Equal(9, gistAttributes.Count);
        Assert.Equal(0, gistAttributes["quote_start"]);
        Assert.Equal(6, gistAttributes["quote_length"]);
        Assert.Equal("gist-1", gistAttributes["request_id"]);
        Assert.Equal(typeof(ApiException), conflict.GetType());
        Assert.Equal(409, conflict.Status);
        Assert.Equal("not_unique", conflict.Code);
        Assert.Equal("Request already used", conflict.Message);
        JsonElement structured = Assert.Single(conflict.Errors);
        Assert.Equal("request_id", structured.GetProperty("field").GetString());
        Assert.Equal(JsonValueKind.Null, structured.GetProperty("value").ValueKind);
        Assert.Equal(9, conflictAttributes.Count);
        Assert.Equal("struggled", conflictAttributes["kind"]);
        Assert.Equal(404, disabled.Status);
        Assert.Equal("not_found", disabled.Code);
        Assert.Equal("Couldn't find Insight", disabled.Message);
        Assert.Equal(5, disabledAttributes.Count);
        Assert.Equal("disabled-1", disabledAttributes["request_id"]);
        Assert.Equal(3, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            url,
            """{"origin":"gist","conversation_id":42,"message_id":7,"quote":"Export","quote_start":0,"quote_length":6,"kind":"asked","idea_id":7,"request_id":"gist-1"}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            url,
            """{"origin":"gist","conversation_id":42,"message_id":7,"quote":"Export","quote_start":0,"quote_length":6,"kind":"struggled","idea_id":7,"request_id":"gist-1"}""");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            url,
            """{"origin":"external","kind":"asked","quote":"Export","said_at":"2026-12-01T09:00:00Z","request_id":"disabled-1"}""");
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get
                || request.Url.Contains('?', StringComparison.Ordinal));
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Operation", "insights.update")]
    [Trait("Case", "RES-395")]
    public async Task UpdatePatchesExternalInsightFieldsAndUnwrapsInsightEnvelope()
    {
        const string url = "https://api.getgist.com/insights/42";
        const string body =
            """{"kind":"struggled","quote":"Export all rows","said_at":"2026-12-02T10:00:00Z","source_name":"Support call","source_url":"https://example.org/cases/13","external_id":"case-13","contact_id":9,"idea_id":8}""";
        var attributes = new Dictionary<string, object?>
        {
            ["kind"] = "struggled",
            ["quote"] = "Export all rows",
            ["said_at"] = "2026-12-02T10:00:00Z",
            ["source_name"] = "Support call",
            ["source_url"] = "https://example.org/cases/13",
            ["external_id"] = "case-13",
            ["contact_id"] = 9,
            ["idea_id"] = 8,
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"insight\":" + UpdatedInsightJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Insights.UpdateAsync(42, attributes);

        Assert.Equal(UpdatedInsightJson, result!.Value.GetRawText());
        Assert.Equal("struggled", result.Value.GetProperty("kind").GetString());
        Assert.Equal("Export all rows", result.Value.GetProperty("quote").GetString());
        Assert.Equal(8, result.Value.GetProperty("idea_id").GetInt32());
        Assert.Equal(8, attributes.Count);
        Assert.Equal("case-13", attributes["external_id"]);
        AssertJsonRequest(Assert.Single(handler.Requests), HttpMethod.Patch, url, body);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get
                || request.Url.Contains('?', StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "insights.update")]
    [Trait("Case", "RES-396")]
    public async Task UpdatePreservesExplicitNullIdeaAndSourceUrl()
    {
        const string url = "https://api.getgist.com/insights/42";
        var attributes = new Dictionary<string, object?>
        {
            ["idea_id"] = null,
            ["source_url"] = null,
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"insight\":" + ClearedInsightJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Insights.UpdateAsync(42, attributes);

        Assert.Equal(ClearedInsightJson, result!.Value.GetRawText());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("idea_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("source_url").ValueKind);
        Assert.Equal(2, attributes.Count);
        Assert.True(attributes.ContainsKey("idea_id"));
        Assert.Null(attributes["idea_id"]);
        Assert.True(attributes.ContainsKey("source_url"));
        Assert.Null(attributes["source_url"]);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            url,
            """{"idea_id":null,"source_url":null}""");
        Assert.Contains("\"idea_id\":null", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.Contains("\"source_url\":null", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get
                || request.Url.Contains('?', StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "insights.extract")]
    [Trait("Case", "RES-397")]
    public async Task ExtractSubmitsConfirmedOrderedTranscriptAndUnwrapsQueuedExtractionWithoutPolling()
    {
        const string url = "https://api.getgist.com/insights/extractions";
        const string body =
            """{"request_id":"interview-42","confirm":true,"messages":[{"from":"teammate","text":"We export every Friday."},{"from":"customer","text":"Need a calendar for me@example.org"},{"from":"assistant","text":"I can share a sample."}]}""";
        (string From, string Text)[] expectedMessages =
        [
            ("teammate", "We export every Friday."),
            ("customer", "Need a calendar for me@example.org"),
            ("assistant", "I can share a sample."),
        ];
        object?[] messages =
        [
            new Dictionary<string, object?> { ["from"] = "teammate", ["text"] = "We export every Friday." },
            new Dictionary<string, object?> { ["from"] = "customer", ["text"] = "Need a calendar for me@example.org" },
            new Dictionary<string, object?> { ["from"] = "assistant", ["text"] = "I can share a sample." },
        ];
        var attributes = new Dictionary<string, object?>
        {
            ["request_id"] = "interview-42",
            ["confirm"] = true,
            ["messages"] = messages,
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"extraction":{"status":"queued"}}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Insights.ExtractAsync(attributes);

        Assert.Equal("""{"status":"queued"}""", result!.Value.GetRawText());
        Assert.Equal("queued", result.Value.GetProperty("status").GetString());
        Assert.Equal(3, attributes.Count);
        Assert.Equal("interview-42", attributes["request_id"]);
        Assert.Equal(true, attributes["confirm"]);
        Assert.Same(messages, attributes["messages"]);
        Assert.Equal(expectedMessages.Length, messages.Length);
        for (int index = 0; index < expectedMessages.Length; index++)
        {
            var message = Assert.IsType<Dictionary<string, object?>>(messages[index]);
            Assert.Equal(new[] { "from", "text" }, message.Keys.ToArray());
            Assert.Equal(expectedMessages[index].From, message["from"]);
            Assert.Equal(expectedMessages[index].Text, message["text"]);
        }

        RecordedRequest request = Assert.Single(handler.Requests);
        AssertJsonRequest(request, HttpMethod.Post, url, body);
        using JsonDocument sent = JsonDocument.Parse(request.BodyText);
        Assert.Equal("interview-42", sent.RootElement.GetProperty("request_id").GetString());
        Assert.True(sent.RootElement.GetProperty("confirm").GetBoolean());
        JsonElement sentMessages = sent.RootElement.GetProperty("messages");
        Assert.Equal(expectedMessages.Length, sentMessages.GetArrayLength());
        for (int index = 0; index < expectedMessages.Length; index++)
        {
            JsonElement sentMessage = sentMessages[index];
            Assert.Equal(2, sentMessage.EnumerateObject().Count());
            Assert.Equal(expectedMessages[index].From, sentMessage.GetProperty("from").GetString());
            Assert.Equal(expectedMessages[index].Text, sentMessage.GetProperty("text").GetString());
        }

        Assert.DoesNotContain(
            handler.Requests,
            item => item.Method == HttpMethod.Get
                || item.Url.Contains('?', StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "insights.extract")]
    [Trait("Case", "RES-398")]
    public async Task ExtractKeepsConfirmationAndCallerRequestIdExplicitAndSurfacesErrorsAndRetriesWithoutLeaks()
    {
        const string url = "https://api.getgist.com/insights/extractions";
        const string marker = "Need a calendar for me@example.org";
        const string messagesJson =
            """[{"from":"teammate","text":"We export every Friday."},{"from":"customer","text":"Need a calendar for me@example.org"}]""";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        const string readonlyBody =
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
        const string conflictBody =
            """{"errors":[{"code":"not_unique","field":"request_id","value":null,"message":"Request already used"}]}""";
        const string rateLimitBody = """{"message":"Too many requests"}""";
        const string completedBody =
            """{"extraction":{"status":"completed","candidates":[{"quote":"Need a calendar"}]}}""";
        const string unavailableBody = """{"status":"error","errors":"Unavailable"}""";
        object?[] messages =
        [
            new Dictionary<string, object?> { ["from"] = "teammate", ["text"] = "We export every Friday." },
            new Dictionary<string, object?> { ["from"] = "customer", ["text"] = marker },
        ];
        var missingConfirm = new Dictionary<string, object?>
        {
            ["request_id"] = "interview-43",
            ["messages"] = messages,
        };
        var falseConfirm = new Dictionary<string, object?>
        {
            ["request_id"] = "interview-44",
            ["confirm"] = false,
            ["messages"] = messages,
        };
        var noRequestId = new Dictionary<string, object?>
        {
            ["confirm"] = true,
            ["messages"] = messages,
        };
        var validAttributes = new Dictionary<string, object?>
        {
            ["request_id"] = "interview-45",
            ["confirm"] = true,
            ["messages"] = messages,
        };
        var conflictAttributes = new Dictionary<string, object?>
        {
            ["request_id"] = "interview-45",
            ["confirm"] = true,
            ["messages"] = new object?[]
            {
                new Dictionary<string, object?> { ["from"] = "customer", ["text"] = "Other transcript" },
            },
        };
        var retryAttributes = new Dictionary<string, object?>
        {
            ["request_id"] = "retry-1",
            ["confirm"] = true,
            ["messages"] = messages,
        };
        var failedAttributes = new Dictionary<string, object?>
        {
            ["request_id"] = "fail-1",
            ["confirm"] = true,
            ["messages"] = messages,
        };
        var timeoutAttributes = new Dictionary<string, object?>
        {
            ["request_id"] = "timeout-1",
            ["confirm"] = true,
            ["messages"] = messages,
        };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, readonlyBody)
            .EnqueueResponse(HttpStatusCode.Conflict, conflictBody)
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, completedBody)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody)
            .EnqueueException(() => new TimeoutException("read timeout"));
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");

        var invalidErrors = new List<UnprocessableEntityException>();
        foreach (Dictionary<string, object?> payload in new[] { missingConfirm, falseConfirm, noRequestId })
        {
            invalidErrors.Add(await Assert.ThrowsAsync<UnprocessableEntityException>(
                () => scope.Client.Insights.ExtractAsync(payload)));
        }

        PermissionException readonlyError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Insights.ExtractAsync(validAttributes));
        ApiException conflictError = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.Insights.ExtractAsync(conflictAttributes));
        JsonElement? retryResult = await scope.Client.Insights.ExtractAsync(retryAttributes);
        ServerException unavailableError = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.Insights.ExtractAsync(failedAttributes));
        ConnectionException timeoutError = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.Insights.ExtractAsync(timeoutAttributes));

        foreach (UnprocessableEntityException error in invalidErrors)
        {
            Assert.Equal(422, error.Status);
            Assert.Equal("invalid_record", error.Code);
            Assert.Equal("Invalid Feedback parameters", error.Message);
            Assert.DoesNotContain(marker, error.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("tok", error.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("sk-gist-read-only", error.ToString(), StringComparison.Ordinal);
        }

        Assert.Equal(403, readonlyError.Status);
        Assert.Equal("action_forbidden", readonlyError.Code);
        Assert.Equal("This API key is read only", readonlyError.Message);
        Assert.DoesNotContain(marker, readonlyError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyError.ToString(), StringComparison.Ordinal);
        Assert.Equal(typeof(ApiException), conflictError.GetType());
        Assert.Equal(409, conflictError.Status);
        Assert.Equal("not_unique", conflictError.Code);
        Assert.Equal("Request already used", conflictError.Message);
        JsonElement conflictDetail = Assert.Single(conflictError.Errors);
        Assert.Equal("request_id", conflictDetail.GetProperty("field").GetString());
        Assert.DoesNotContain(marker, conflictError.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            """{"status":"completed","candidates":[{"quote":"Need a calendar"}]}""",
            retryResult!.Value.GetRawText());
        Assert.Equal("completed", retryResult.Value.GetProperty("status").GetString());
        Assert.Equal(
            "Need a calendar",
            retryResult.Value.GetProperty("candidates")[0].GetProperty("quote").GetString());
        Assert.Equal(503, unavailableError.Status);
        Assert.Equal("Unavailable", unavailableError.Message);
        Assert.DoesNotContain(marker, unavailableError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", unavailableError.ToString(), StringComparison.Ordinal);
        Assert.IsType<TimeoutException>(timeoutError.InnerException);
        Assert.DoesNotContain(marker, timeoutError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", timeoutError.ToString(), StringComparison.Ordinal);
        Assert.Equal(2, messages.Length);
        var firstMessage = Assert.IsType<Dictionary<string, object?>>(messages[0]);
        Assert.Equal("teammate", firstMessage["from"]);
        Assert.Equal("We export every Friday.", firstMessage["text"]);
        var secondMessage = Assert.IsType<Dictionary<string, object?>>(messages[1]);
        Assert.Equal("customer", secondMessage["from"]);
        Assert.Equal(marker, secondMessage["text"]);
        Assert.Equal(2, missingConfirm.Count);
        Assert.Equal(3, falseConfirm.Count);
        Assert.Equal(false, falseConfirm["confirm"]);
        Assert.Equal(2, noRequestId.Count);
        Assert.Equal(3, validAttributes.Count);
        Assert.Equal(3, conflictAttributes.Count);
        Assert.Equal(3, retryAttributes.Count);
        Assert.Equal(3, failedAttributes.Count);
        Assert.Equal(3, timeoutAttributes.Count);
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", scope.Client.Insights.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(marker, scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(marker, scope.Client.Insights.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("sk-gist-read-only", readonlyScope.Client.Insights.ToString(), StringComparison.Ordinal);
        Assert.Equal(9, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            url,
            """{"request_id":"interview-43","messages":""" + messagesJson + "}");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            url,
            """{"request_id":"interview-44","confirm":false,"messages":""" + messagesJson + "}");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            url,
            """{"confirm":true,"messages":""" + messagesJson + "}");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            url,
            """{"request_id":"interview-45","confirm":true,"messages":""" + messagesJson + "}",
            "sk-gist-read-only");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            url,
            """{"request_id":"interview-45","confirm":true,"messages":[{"from":"customer","text":"Other transcript"}]}""");
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Post,
            url,
            """{"request_id":"retry-1","confirm":true,"messages":""" + messagesJson + "}");
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Post,
            url,
            """{"request_id":"retry-1","confirm":true,"messages":""" + messagesJson + "}");
        AssertJsonRequest(
            handler.Requests[7],
            HttpMethod.Post,
            url,
            """{"request_id":"fail-1","confirm":true,"messages":""" + messagesJson + "}");
        AssertJsonRequest(
            handler.Requests[8],
            HttpMethod.Post,
            url,
            """{"request_id":"timeout-1","confirm":true,"messages":""" + messagesJson + "}");
        Assert.Single(hooks.Pauses);
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Method == HttpMethod.Get
                || item.Url.Contains('?', StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "insights.extraction")]
    [Trait("Case", "RES-399")]
    public async Task ExtractionFetchesOpaqueRequestIdInAnyStateAndUnwrapsExtractionEnvelope()
    {
        const string baseUrl = "https://api.getgist.com";
        const string opaqueUrl = baseUrl + "/insights/extractions/interview%2F42%20%2B%40%2Ev1";
        const string completedUrl = baseUrl + "/insights/extractions/interview-42";
        const string failedUrl = baseUrl + "/insights/extractions/failed-42";
        const string running = """{"status":"running","candidates":[]}""";
        const string completed =
            """{"status":"completed","candidates":[{"quote":"Need a calendar","from":"customer"}]}""";
        const string failed = """{"status":"failed","error":"outcome_unknown"}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"extraction\":" + running + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"extraction\":" + completed + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"extraction\":" + failed + "}");
        using var scope = Scope(handler);

        JsonElement? runningResult = await scope.Client.Insights.ExtractionAsync("interview/42 +@.v1");
        JsonElement? completedResult = await scope.Client.Insights.ExtractionAsync("interview-42");
        JsonElement? failedResult = await scope.Client.Insights.ExtractionAsync("failed-42");

        Assert.Equal(running, runningResult!.Value.GetRawText());
        Assert.Equal("running", runningResult.Value.GetProperty("status").GetString());
        Assert.Empty(runningResult.Value.GetProperty("candidates").EnumerateArray());
        Assert.Equal(completed, completedResult!.Value.GetRawText());
        Assert.Equal("completed", completedResult.Value.GetProperty("status").GetString());
        Assert.Equal(
            "Need a calendar",
            completedResult.Value.GetProperty("candidates")[0].GetProperty("quote").GetString());
        Assert.Equal(
            "customer",
            completedResult.Value.GetProperty("candidates")[0].GetProperty("from").GetString());
        Assert.Equal(failed, failedResult!.Value.GetRawText());
        Assert.Equal("failed", failedResult.Value.GetProperty("status").GetString());
        Assert.Equal("outcome_unknown", failedResult.Value.GetProperty("error").GetString());
        Assert.Equal(3, handler.Requests.Count);
        AssertGet(handler.Requests[0], opaqueUrl);
        AssertGet(handler.Requests[1], completedUrl);
        AssertGet(handler.Requests[2], failedUrl);
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Method == HttpMethod.Post
                || item.Url.Contains('?', StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "insights.extraction")]
    [Trait("Case", "RES-400")]
    public async Task ExtractionScopesResultsToSameFullKeyAndSurfacesPermissionMissingValidationOAuthAndRetryRules()
    {
        const string baseUrl = "https://api.getgist.com";
        const string sharedUrl = baseUrl + "/insights/extractions/shared-42";
        const string invalidUrl = baseUrl + "/insights/extractions/bad%2Eid";
        const string oauthUrl = baseUrl + "/insights/extractions/oauth-42";
        const string retryUrl = baseUrl + "/insights/extractions/retry-42";
        const string completedBody =
            """{"extraction":{"status":"completed","candidates":[{"quote":"Need a calendar"}]}}""";
        const string queuedBody = """{"extraction":{"status":"queued"}}""";
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        const string missingBody =
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Insight_extraction"}]}""";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        const string unavailableBody = """{"status":"error","errors":"Unavailable"}""";
        const string authenticationBody =
            """{"errors":[{"code":"authentication_failed","message":"Invalid access token"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, completedBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.NotFound, missingBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.Unauthorized, authenticationBody)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody)
            .EnqueueResponse(HttpStatusCode.OK, queuedBody);
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var otherScope = Scope(handler, options, hooks, "other-full-key");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-extraction");
        using var retryingScope = Scope(handler, options, hooks);

        JsonElement? completedResult = await scope.Client.Insights.ExtractionAsync("shared-42");
        PermissionException readonlyError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Insights.ExtractionAsync("shared-42"));
        NotFoundException otherError = await Assert.ThrowsAsync<NotFoundException>(
            () => otherScope.Client.Insights.ExtractionAsync("shared-42"));
        UnprocessableEntityException invalidError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.ExtractionAsync("bad.id"));
        AuthenticationException oauthError = await Assert.ThrowsAsync<AuthenticationException>(
            () => oauthScope.Client.Insights.ExtractionAsync("oauth-42"));
        JsonElement? queuedResult = await retryingScope.Client.Insights.ExtractionAsync("retry-42");

        Assert.Equal(
            """{"status":"completed","candidates":[{"quote":"Need a calendar"}]}""",
            completedResult!.Value.GetRawText());
        Assert.Equal("completed", completedResult.Value.GetProperty("status").GetString());
        Assert.Equal(403, readonlyError.Status);
        Assert.Equal("action_forbidden", readonlyError.Code);
        Assert.Equal("Feedback access denied", readonlyError.Message);
        Assert.DoesNotContain("sk-gist-read-only", readonlyError.ToString(), StringComparison.Ordinal);
        Assert.Equal(404, otherError.Status);
        Assert.Equal("not_found", otherError.Code);
        Assert.Equal("Couldn't find Insight_extraction", otherError.Message);
        Assert.DoesNotContain("other-full-key", otherError.ToString(), StringComparison.Ordinal);
        Assert.Equal(422, invalidError.Status);
        Assert.Equal("invalid_record", invalidError.Code);
        Assert.Equal("Invalid Feedback parameters", invalidError.Message);
        Assert.Equal(401, oauthError.Status);
        Assert.Equal("authentication_failed", oauthError.Code);
        Assert.Equal("Invalid access token", oauthError.Message);
        Assert.DoesNotContain("oauth-no-extraction", oauthError.ToString(), StringComparison.Ordinal);
        Assert.Equal("""{"status":"queued"}""", queuedResult!.Value.GetRawText());
        Assert.Equal("queued", queuedResult.Value.GetProperty("status").GetString());
        foreach (string text in new[]
        {
            scope.Client.ToString()!,
            scope.Client.Insights.ToString()!,
            retryingScope.Client.ToString()!,
            readonlyScope.Client.ToString()!,
            otherScope.Client.ToString()!,
            oauthScope.Client.ToString()!,
        })
        {
            Assert.DoesNotContain("tok", text, StringComparison.Ordinal);
            Assert.DoesNotContain("sk-gist-read-only", text, StringComparison.Ordinal);
            Assert.DoesNotContain("other-full-key", text, StringComparison.Ordinal);
            Assert.DoesNotContain("oauth-no-extraction", text, StringComparison.Ordinal);
        }

        Assert.Equal(7, handler.Requests.Count);
        AssertGet(handler.Requests[0], sharedUrl);
        AssertGet(handler.Requests[1], sharedUrl, "sk-gist-read-only");
        AssertGet(handler.Requests[2], sharedUrl, "other-full-key");
        AssertGet(handler.Requests[3], invalidUrl);
        AssertGet(handler.Requests[4], oauthUrl, "oauth-no-extraction");
        AssertGet(handler.Requests[5], retryUrl);
        AssertGet(handler.Requests[6], retryUrl);
        Assert.Single(hooks.Pauses);
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task InsightsReaderIsStableAndDoesNotLeakCredentials()
    {
        using var scope = Scope(new MockHttpHandler());
        InsightsResource insights = scope.Client.Insights;

        Assert.IsType<InsightsResource>(insights);
        Assert.Same(insights, scope.Client.Insights);
        InsightsResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => scope.Client.Insights)));
        Assert.All(threads, item => Assert.Same(insights, item));
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task InsightsRejectInvalidIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var attributes = new Dictionary<string, object?> { ["kind"] = "asked" };

        foreach (object? id in required)
        {
            ArgumentException find = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Insights.FindAsync(id));
            Assert.Equal("id is required", find.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Insights.UpdateAsync(id, attributes));
            Assert.Equal("id is required", update.Message);
            ArgumentException extraction = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Insights.ExtractionAsync(id));
            Assert.Equal("request_id is required", extraction.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException find = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Insights.FindAsync(id));
            Assert.Equal("id is invalid", find.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Insights.UpdateAsync(id, attributes));
            Assert.Equal("id is invalid", update.Message);
            ArgumentException extraction = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Insights.ExtractionAsync(id));
            Assert.Equal("request_id is invalid", extraction.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InsightsPercentEncodePathSegmentsOnce()
    {
        const string url = "https://api.getgist.com/insights/a%2Fb%20%2B%40";
        const string extractionUrl = "https://api.getgist.com/insights/extractions/a%2Fb%20%2B%40%2Ev1";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + InsightJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + InsightJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, """{"extraction":{"status":"queued"}}""");
        using var scope = Scope(handler);

        JsonElement? found = await scope.Client.Insights.FindAsync("a/b +@");
        JsonElement? updated = await scope.Client.Insights.UpdateAsync(
            "a/b +@",
            new Dictionary<string, object?> { ["kind"] = "asked" });
        JsonElement? extraction = await scope.Client.Insights.ExtractionAsync("a/b +@.v1");

        Assert.Equal(InsightJson, found!.Value.GetRawText());
        Assert.Equal(InsightJson, updated!.Value.GetRawText());
        Assert.Equal("""{"status":"queued"}""", extraction!.Value.GetRawText());
        Assert.Equal(3, handler.Requests.Count);
        AssertGet(handler.Requests[0], url);
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Patch,
            url,
            """{"kind":"asked"}""");
        AssertGet(handler.Requests[2], extractionUrl);
    }

    [Fact]
    public async Task InsightsListFollowsSafeNextLinksLazilyAndStopsRepeatedLinks()
    {
        const string firstUrl = "https://api.getgist.com/insights?q=Export";
        const string nextUrl = "https://api.getgist.com/insights?q=Export&page=2";
        const string foreignNext = "https://evil.example/insights?q=Export&page=2";
        string firstBody = "{\"insights\":[" + InsightJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        string secondBody = "{\"insights\":[" + SecondInsightJson
            + "],\"total_count\":2,\"pages\":{\"next\":\"" + foreignNext + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(HttpStatusCode.OK, secondBody);
        using var scope = Scope(handler);

        Page firstPage = await scope.Client.Insights.ListAsync(
            new Dictionary<string, object?> { ["q"] = "Export" });

        Assert.Equal(new[] { InsightJson }, Records(firstPage));
        Assert.True(firstPage.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), firstUrl);

        var records = new List<string>();
        await foreach (JsonElement record in firstPage.AutoPagingAsync())
        {
            records.Add(record.GetRawText());
        }

        Assert.Equal(new[] { InsightJson, SecondInsightJson }, records);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], firstUrl);
        AssertGet(handler.Requests[1], nextUrl);
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Url.Contains("evil.example", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InsightsMapAuthenticationPermissionNotFoundAndValidationErrors()
    {
        const string authBody =
            """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""";
        const string readOnlyBody =
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        const string notFoundBody =
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Insight"}]}""";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        var createAttributes = new Dictionary<string, object?>
        {
            ["origin"] = "external",
            ["kind"] = "asked",
            ["quote"] = "Export",
            ["said_at"] = "2026-12-01T09:00:00Z",
        };
        var nestedAttributes = new Dictionary<string, object?>
        {
            ["origin"] = "external",
            ["kind"] = "asked",
            ["quote"] = "Export",
            ["said_at"] = "2026-12-01T09:00:00Z",
            ["metadata"] = new Dictionary<string, object?> { ["private"] = true },
        };
        var readonlyUpdate = new Dictionary<string, object?> { ["source_url"] = null };
        var oauthUpdateAttributes = new Dictionary<string, object?> { ["kind"] = "struggled" };
        var invalidUpdate = new Dictionary<string, object?> { ["origin"] = "gist" };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Unauthorized, authBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, readOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, readOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.NotFound, notFoundBody)
            .EnqueueResponse(HttpStatusCode.NotFound, notFoundBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody);
        var options = new GistClientOptions { MaxRetries = 2 };
        var hooks = new TestHooks();
        using var scope = Scope(handler, options, hooks);
        using var readonlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var oauthScope = Scope(handler, options, hooks, "oauth-no-insights");

        AuthenticationException auth = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Insights.ListAsync());
        PermissionException oauthList = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Insights.ListAsync());
        PermissionException readonlyCreate = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Insights.CreateAsync(createAttributes));
        PermissionException readonlyUpdateError = await Assert.ThrowsAsync<PermissionException>(
            () => readonlyScope.Client.Insights.UpdateAsync(42, readonlyUpdate));
        PermissionException oauthCreate = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Insights.CreateAsync(createAttributes));
        PermissionException oauthUpdate = await Assert.ThrowsAsync<PermissionException>(
            () => oauthScope.Client.Insights.UpdateAsync(42, oauthUpdateAttributes));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Insights.FindAsync(44));
        NotFoundException hiddenIdea = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Insights.ListAsync(new Dictionary<string, object?> { ["idea_id"] = 99 }));
        UnprocessableEntityException badPage = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.ListAsync(new Dictionary<string, object?> { ["page"] = 0 }));
        UnprocessableEntityException nested = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.CreateAsync(nestedAttributes));
        UnprocessableEntityException invalidPatch = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.UpdateAsync(45, invalidUpdate));

        Assert.Equal(401, auth.Status);
        Assert.Equal("authentication_failed", auth.Code);
        Assert.Equal("Access token is missing in the request", auth.Message);
        Assert.Equal(403, oauthList.Status);
        Assert.Equal("action_forbidden", oauthList.Code);
        Assert.Equal("Feedback access denied", oauthList.Message);
        Assert.Equal(403, readonlyCreate.Status);
        Assert.Equal("action_forbidden", readonlyCreate.Code);
        Assert.Equal("This API key is read only", readonlyCreate.Message);
        Assert.Equal(403, readonlyUpdateError.Status);
        Assert.Equal("action_forbidden", readonlyUpdateError.Code);
        Assert.Equal("This API key is read only", readonlyUpdateError.Message);
        Assert.Equal(403, oauthCreate.Status);
        Assert.Equal("Feedback access denied", oauthCreate.Message);
        Assert.Equal(403, oauthUpdate.Status);
        Assert.Equal("Feedback access denied", oauthUpdate.Message);
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Insight", missing.Message);
        Assert.Equal(404, hiddenIdea.Status);
        Assert.Equal("Couldn't find Insight", hiddenIdea.Message);
        Assert.Equal(422, badPage.Status);
        Assert.Equal("invalid_record", badPage.Code);
        Assert.Equal("Invalid Feedback parameters", badPage.Message);
        Assert.Equal(422, nested.Status);
        Assert.Equal("invalid_record", nested.Code);
        Assert.Equal("Invalid Feedback parameters", nested.Message);
        Assert.Equal(422, invalidPatch.Status);
        Assert.Equal("invalid_record", invalidPatch.Code);
        Assert.Equal("Invalid Feedback parameters", invalidPatch.Message);
        Assert.Equal(4, createAttributes.Count);
        Assert.Equal("external", createAttributes["origin"]);
        Assert.Equal(5, nestedAttributes.Count);
        Assert.True(nestedAttributes.ContainsKey("metadata"));
        Assert.Single(readonlyUpdate);
        Assert.True(readonlyUpdate.ContainsKey("source_url"));
        Assert.Null(readonlyUpdate["source_url"]);
        Assert.Single(oauthUpdateAttributes);
        Assert.Single(invalidUpdate);
        Assert.Equal(11, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/insights");
        AssertGet(handler.Requests[1], "https://api.getgist.com/insights", "oauth-no-insights");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/insights",
            CreatePayloadJson,
            "sk-gist-read-only");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Patch,
            "https://api.getgist.com/insights/42",
            """{"source_url":null}""",
            "sk-gist-read-only");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            "https://api.getgist.com/insights",
            CreatePayloadJson,
            "oauth-no-insights");
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Patch,
            "https://api.getgist.com/insights/42",
            """{"kind":"struggled"}""",
            "oauth-no-insights");
        AssertGet(handler.Requests[6], "https://api.getgist.com/insights/44");
        AssertGet(handler.Requests[7], "https://api.getgist.com/insights?idea_id=99");
        AssertGet(handler.Requests[8], "https://api.getgist.com/insights?page=0");
        AssertJsonRequest(
            handler.Requests[9],
            HttpMethod.Post,
            "https://api.getgist.com/insights",
            """{"origin":"external","kind":"asked","quote":"Export","said_at":"2026-12-01T09:00:00Z","metadata":{"private":true}}""");
        AssertJsonRequest(
            handler.Requests[10],
            HttpMethod.Patch,
            "https://api.getgist.com/insights/45",
            """{"origin":"gist"}""");
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    public async Task InsightsRaiseUnprocessableEntityForHttp200ErrorBodiesAcrossAllOperations()
    {
        const string errorsBody =
            """{"errors":["Something went wrong. Please try again later."]}""";
        const string extractPayload =
            """{"request_id":"interview-42","confirm":true,"messages":[{"from":"customer","text":"Need a calendar"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody)
            .EnqueueResponse(HttpStatusCode.OK, errorsBody);
        using var scope = Scope(handler);

        UnprocessableEntityException list = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.ListAsync(new Dictionary<string, object?> { ["q"] = "error200" }));
        UnprocessableEntityException find = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.FindAsync(46));
        UnprocessableEntityException create = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.CreateAsync(new Dictionary<string, object?>
            {
                ["origin"] = "external",
                ["kind"] = "asked",
                ["quote"] = "Export",
                ["said_at"] = "2026-12-01T09:00:00Z",
            }));
        UnprocessableEntityException update = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.UpdateAsync(
                47,
                new Dictionary<string, object?> { ["source_url"] = null }));
        UnprocessableEntityException extract = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.ExtractAsync(new Dictionary<string, object?>
            {
                ["request_id"] = "interview-42",
                ["confirm"] = true,
                ["messages"] = new object?[]
                {
                    new Dictionary<string, object?> { ["from"] = "customer", ["text"] = "Need a calendar" },
                },
            }));
        UnprocessableEntityException extraction = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Insights.ExtractionAsync("interview-42"));

        foreach (UnprocessableEntityException error in new[] { list, find, create, update, extract, extraction })
        {
            Assert.Equal(200, error.Status);
            Assert.Equal("Something went wrong. Please try again later.", error.Message);
        }

        Assert.Equal(6, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/insights?q=error200");
        AssertGet(handler.Requests[1], "https://api.getgist.com/insights/46");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/insights",
            CreatePayloadJson);
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Patch,
            "https://api.getgist.com/insights/47",
            """{"source_url":null}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            "https://api.getgist.com/insights/extractions",
            extractPayload);
        AssertGet(handler.Requests[5], "https://api.getgist.com/insights/extractions/interview-42");
    }

    [Fact]
    public async Task InsightsRetryGetListAnd429WritesWithoutReplayingAmbiguousWrites()
    {
        const string rateLimitBody = """{"message":"Too many requests"}""";
        const string unavailableBody = """{"status":"error","errors":"Unavailable"}""";
        var retryCreatePayload = new Dictionary<string, object?>
        {
            ["origin"] = "external",
            ["kind"] = "asked",
            ["quote"] = "Export",
            ["said_at"] = "2026-12-01T09:00:00Z",
            ["request_id"] = "retry-1",
        };
        var failedCreatePayload = new Dictionary<string, object?>
        {
            ["origin"] = "external",
            ["kind"] = "asked",
            ["quote"] = "Lost",
            ["said_at"] = "2026-12-01T09:00:00Z",
            ["request_id"] = "fail-1",
        };
        var updatePayload = new Dictionary<string, object?>
        {
            ["idea_id"] = null,
            ["source_url"] = null,
        };
        var timeoutPayload = new Dictionary<string, object?> { ["kind"] = "struggled" };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody)
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"insights\":[" + InsightJson + "],\"total_count\":1,\"pages\":{}}")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + InsightJson + "}")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + ClearedInsightJson + "}")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody)
            .EnqueueException(() => new TimeoutException("read timeout"));
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        Page list = await scope.Client.Insights.ListAsync(
            new Dictionary<string, object?> { ["q"] = "retry" });
        JsonElement? created = await scope.Client.Insights.CreateAsync(retryCreatePayload);
        JsonElement? updated = await scope.Client.Insights.UpdateAsync(42, updatePayload);
        ServerException createError = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.Insights.CreateAsync(failedCreatePayload));
        ConnectionException timeout = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.Insights.UpdateAsync(43, timeoutPayload));

        Assert.Equal(new[] { InsightJson }, Records(list));
        Assert.Equal(InsightJson, created!.Value.GetRawText());
        Assert.Equal(ClearedInsightJson, updated!.Value.GetRawText());
        Assert.Equal(503, createError.Status);
        Assert.Equal("Unavailable", createError.Message);
        Assert.IsType<TimeoutException>(timeout.InnerException);
        Assert.Equal(8, handler.Requests.Count);
        Assert.Equal(3, hooks.Pauses.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/insights?q=retry");
        AssertGet(handler.Requests[1], "https://api.getgist.com/insights?q=retry");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/insights",
            """{"origin":"external","kind":"asked","quote":"Export","said_at":"2026-12-01T09:00:00Z","request_id":"retry-1"}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            "https://api.getgist.com/insights",
            """{"origin":"external","kind":"asked","quote":"Export","said_at":"2026-12-01T09:00:00Z","request_id":"retry-1"}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Patch,
            "https://api.getgist.com/insights/42",
            """{"idea_id":null,"source_url":null}""");
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Patch,
            "https://api.getgist.com/insights/42",
            """{"idea_id":null,"source_url":null}""");
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Post,
            "https://api.getgist.com/insights",
            """{"origin":"external","kind":"asked","quote":"Lost","said_at":"2026-12-01T09:00:00Z","request_id":"fail-1"}""");
        AssertJsonRequest(
            handler.Requests[7],
            HttpMethod.Patch,
            "https://api.getgist.com/insights/43",
            """{"kind":"struggled"}""");
    }

    [Fact]
    public async Task InsightWritesAreNotRetriedAfterLostResponseOr503()
    {
        Func<GistClient, Task>[] calls =
        [
            client => client.Insights.CreateAsync(new Dictionary<string, object?>
            {
                ["origin"] = "external",
                ["kind"] = "asked",
                ["quote"] = "Lost",
                ["said_at"] = "2026-12-01T09:00:00Z",
                ["request_id"] = "lost-1",
            }),
            client => client.Insights.UpdateAsync(
                42,
                new Dictionary<string, object?> { ["kind"] = "struggled" }),
        ];
        HttpMethod[] methods = [HttpMethod.Post, HttpMethod.Patch];
        string[] urls =
        [
            "https://api.getgist.com/insights",
            "https://api.getgist.com/insights/42",
        ];
        string[] bodies =
        [
            """{"origin":"external","kind":"asked","quote":"Lost","said_at":"2026-12-01T09:00:00Z","request_id":"lost-1"}""",
            """{"kind":"struggled"}""",
        ];

        for (int index = 0; index < calls.Length; index++)
        {
            var lostHandler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
            var lostHooks = new TestHooks();
            using var lostScope = Scope(lostHandler, new GistClientOptions { MaxRetries = 2 }, lostHooks);

            ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => calls[index](lostScope.Client));

            Assert.IsType<TimeoutException>(error.InnerException);
            AssertJsonRequest(Assert.Single(lostHandler.Requests), methods[index], urls[index], bodies[index]);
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
    public async Task InsightsWritesWithOmittedAttributesSendEmptyObjects()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + InsightJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"insight\":" + InsightJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, """{"extraction":{"status":"queued"}}""");
        using var scope = Scope(handler);

        await scope.Client.Insights.CreateAsync();
        await scope.Client.Insights.UpdateAsync(42);
        await scope.Client.Insights.ExtractAsync();

        Assert.Equal(3, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, "https://api.getgist.com/insights", "{}");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Patch, "https://api.getgist.com/insights/42", "{}");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/insights/extractions",
            "{}");
    }

    [Fact]
    public async Task InsightsHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;
        var attributes = new Dictionary<string, object?> { ["kind"] = "asked" };

        Task[] calls =
        [
            scope.Client.Insights.ListAsync(cancellationToken: token),
            scope.Client.Insights.FindAsync(42, token),
            scope.Client.Insights.CreateAsync(new Dictionary<string, object?> { ["origin"] = "external" }, token),
            scope.Client.Insights.UpdateAsync(42, attributes, token),
            scope.Client.Insights.ExtractAsync(
                new Dictionary<string, object?> { ["request_id"] = "interview-42" },
                token),
            scope.Client.Insights.ExtractionAsync("interview-42", token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InsightsPropagateCancellationDuringIoWithoutRetry()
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

        var attributes = new Dictionary<string, object?> { ["kind"] = "asked" };
        await AssertCanceledAsync((scope, token) => scope.Client.Insights.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) => scope.Client.Insights.FindAsync(42, token));
        await AssertCanceledAsync((scope, token) => scope.Client.Insights.CreateAsync(
            new Dictionary<string, object?> { ["origin"] = "external" },
            token));
        await AssertCanceledAsync((scope, token) => scope.Client.Insights.UpdateAsync(42, attributes, token));
        await AssertCanceledAsync((scope, token) => scope.Client.Insights.ExtractAsync(
            new Dictionary<string, object?> { ["request_id"] = "interview-42" },
            token));
        await AssertCanceledAsync((scope, token) => scope.Client.Insights.ExtractionAsync("interview-42", token));
    }
}
