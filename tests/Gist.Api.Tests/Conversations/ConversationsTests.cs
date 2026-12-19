using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Conversations;

public sealed class ConversationsTests
{
    private static Dictionary<string, object?> Attrs(params (string Key, object? Value)[] entries)
    {
        var attributes = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach ((string key, object? value) in entries)
        {
            attributes[key] = value;
        }

        return attributes;
    }

    private static void AssertGet(RecordedRequest request, string url)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    private static void AssertJsonRequest(RecordedRequest request, HttpMethod method, string url, string body)
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal(body, request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "conversations.list")]
    [Trait("Case", "RES-101")]
    public async Task ListRequestsQueryParamsAndReturnsList()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversations":[{"id":1,"status":"open"}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Conversations.ListAsync(Attrs(("status", "open"), ("page", 2)));

        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/conversations?status=open&page=2");
        Assert.Equal(new[] { """{"id":1,"status":"open"}""" }, page.Select(record => record.GetRawText()).ToArray());
        Assert.False(page.HasNextPage);
    }

    [Fact]
    [Trait("Operation", "conversations.list")]
    [Trait("Case", "RES-102")]
    public async Task ListTreatsEmptyConversationsObjectAsEmptyList()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"conversations":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Conversations.ListAsync();

        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/conversations");
        Assert.Empty(page);
        Assert.False(page.HasNextPage);
    }

    [Fact]
    [Trait("Operation", "conversations.list")]
    [Trait("Case", "RES-103")]
    public async Task ListSendsStartingAfterAndOrderByParams()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversations":[{"id":2}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Conversations.ListAsync(Attrs(("starting_after", "abc"), ("order_by", "updated_at")));

        AssertGet(
            Assert.Single(handler.Requests),
            "https://api.getgist.com/conversations?starting_after=abc&order_by=updated_at");
        Assert.Equal(new[] { """{"id":2}""" }, page.Select(record => record.GetRawText()).ToArray());
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-104")]
    public async Task SearchPostsFilterQueryWithQueryParamsAndReturnsList()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversations":[{"id":1}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        object filterQuery = new[]
        {
            new Dictionary<string, object?> { ["field"] = "state", ["operator"] = "=", ["value"] = "open" },
        };

        Page page = await client.Conversations.SearchAsync(filterQuery, Attrs(("per_page", 1)));

        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/search?per_page=1",
            """{"filter_query":[{"field":"state","operator":"=","value":"open"}]}""");
        Assert.Equal(new[] { """{"id":1}""" }, page.Select(record => record.GetRawText()).ToArray());
        Assert.False(page.HasNextPage);
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-105")]
    public async Task SearchDefaultsFilterQueryToEmptyArray()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversations":[],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Conversations.SearchAsync();

        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/search",
            """{"filter_query":[]}""");
        Assert.Empty(page);
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-106")]
    public async Task SearchRePostsSameBodyWhenFollowingPagesNext()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":1}],"pages":{"next":"https://api.getgist.com/conversations/search?page=2&per_page=1"}}""")
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":2}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        object filterQuery = new[]
        {
            new Dictionary<string, object?> { ["field"] = "state", ["operator"] = "=", ["value"] = "open" },
        };

        Page first = await client.Conversations.SearchAsync(filterQuery, Attrs(("per_page", 1)));
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { """{"id":2}""" }, second.Select(record => record.GetRawText()).ToArray());
        Assert.Equal(2, handler.RequestCount);
        const string expectedBody = """{"filter_query":[{"field":"state","operator":"=","value":"open"}]}""";
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/search?per_page=1",
            expectedBody);
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/search?page=2&per_page=1",
            expectedBody);
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-107")]
    public async Task SearchAutoPagesResultsOverPost()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":1}],"pages":{"next":"https://api.getgist.com/conversations/search?page=2&per_page=1"}}""")
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":2}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        object filterQuery = new[]
        {
            new Dictionary<string, object?> { ["field"] = "state", ["operator"] = "=", ["value"] = "open" },
        };
        Page first = await client.Conversations.SearchAsync(filterQuery, Attrs(("per_page", 1)));
        var records = new List<string>();

        await foreach (JsonElement record in first.AutoPagingAsync())
        {
            records.Add(record.GetRawText());
            if (records.Count == 1)
            {
                Assert.Equal(1, handler.RequestCount);
            }
        }

        Assert.Equal(new[] { """{"id":1}""", """{"id":2}""" }, records);
        Assert.Equal(2, handler.RequestCount);
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/search?page=2&per_page=1",
            """{"filter_query":[{"field":"state","operator":"=","value":"open"}]}""");
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-108")]
    public async Task SearchFollowsCursorLinkAndPostsSameBody()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":1}],"pages":{"next":"https://api.getgist.com/conversations/search?starting_after=xyz"}}""")
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":2}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page first = await client.Conversations.SearchAsync();
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { """{"id":2}""" }, second.Select(record => record.GetRawText()).ToArray());
        Assert.Equal(2, handler.RequestCount);
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/search?starting_after=xyz",
            """{"filter_query":[]}""");
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-109")]
    public async Task SearchPostsForeignNextLinkAgainstApiOrigin()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":1}],"pages":{"next":"https://evil.example/conversations/search?page=2"}}""")
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"conversations":[{"id":2}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page first = await client.Conversations.SearchAsync();
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { """{"id":2}""" }, second.Select(record => record.GetRawText()).ToArray());
        Assert.Equal(2, handler.RequestCount);
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/search?page=2",
            """{"filter_query":[]}""");
        Assert.DoesNotContain(handler.Requests, request => request.Url.Contains("evil.example", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-110")]
    public async Task SearchDoesNotRetryA503()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"status":"error","errors":"Unavailable"}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ServerException error = await Assert.ThrowsAsync<ServerException>(() => client.Conversations.SearchAsync());

        Assert.Equal("Unavailable", error.Message);
        Assert.Equal(1, handler.RequestCount);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, "https://api.getgist.com/conversations/search", """{"filter_query":[]}""");
    }

    [Fact]
    [Trait("Operation", "conversations.search")]
    [Trait("Case", "RES-111")]
    public async Task SearchTreatsEmptyConversationsObjectAsEmptyList()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"conversations":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Conversations.SearchAsync();

        Assert.Empty(page);
        Assert.Equal(1, handler.RequestCount);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, "https://api.getgist.com/conversations/search", """{"filter_query":[]}""");
    }

    [Fact]
    [Trait("Operation", "conversations.find")]
    [Trait("Case", "RES-112")]
    public async Task FindFetchesByIdAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"title":"Help"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.FindAsync(5);

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"title":"Help"}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/conversations/5");
    }

    [Fact]
    [Trait("Operation", "conversations.find")]
    [Trait("Case", "RES-113")]
    public async Task FindRejectsNullIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Conversations.FindAsync(null));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "conversations.create")]
    [Trait("Case", "RES-114")]
    public async Task CreatePostsAttributesAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"conversation":{"id":3,"subject":"Help"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.CreateAsync(Attrs(("subject", "Help")));

        Assert.NotNull(result);
        Assert.Equal("""{"id":3,"subject":"Help"}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations",
            """{"subject":"Help"}""");
    }

    [Fact]
    [Trait("Operation", "conversations.update")]
    [Trait("Case", "RES-115")]
    public async Task UpdatePatchesAttributesAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"title":"Renamed"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.UpdateAsync(5, Attrs(("title", "Renamed")));

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"title":"Renamed"}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/conversations/5",
            """{"title":"Renamed"}""");
    }

    [Fact]
    [Trait("Operation", "conversations.update")]
    [Trait("Case", "RES-116")]
    public async Task UpdateRejectsNullIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Conversations.UpdateAsync(null, Attrs(("title", "x"))));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "conversations.update")]
    [Trait("Case", "RES-117")]
    public async Task UpdateSendsSnoozeStateAttributes()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"state":"snoozed"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.UpdateAsync(
            5,
            Attrs(("state", "snoozed"), ("snooze_until", 1800000000L), ("teammate_id", 9)));

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"state":"snoozed"}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/conversations/5",
            """{"state":"snoozed","snooze_until":1800000000,"teammate_id":9}""");
    }

    [Fact]
    [Trait("Operation", "conversations.delete")]
    [Trait("Case", "RES-118")]
    public async Task DeleteDeletesByIdAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"deleted":true}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.DeleteAsync(5);

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"deleted":true}""", result.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/conversations/5", request.Url);
        Assert.Empty(request.Body);
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "conversations.messages")]
    [Trait("Case", "RES-119")]
    public async Task MessagesListsMessagesWithQueryParamsAsList()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"messages":[{"id":11,"body":"Hi"}],"pages":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Conversations.MessagesAsync(5, Attrs(("page", 3)));

        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/conversations/5/messages?page=3");
        Assert.Equal(new[] { """{"id":11,"body":"Hi"}""" }, page.Select(record => record.GetRawText()).ToArray());
    }

    [Fact]
    [Trait("Operation", "conversations.messages")]
    [Trait("Case", "RES-120")]
    public async Task MessagesRejectsNullIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Conversations.MessagesAsync(null));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "conversations.reply")]
    [Trait("Case", "RES-121")]
    public async Task ReplyPostsMessageAndUnwrapsMessageEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"message":{"id":12,"body":"Hello"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.ReplyAsync(5, Attrs(("body", "Hello")));

        Assert.NotNull(result);
        Assert.Equal("""{"id":12,"body":"Hello"}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/5/messages",
            """{"body":"Hello"}""");
    }

    [Fact]
    [Trait("Operation", "conversations.reply")]
    [Trait("Case", "RES-122")]
    public async Task ReplyRejectsBlankIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Conversations.ReplyAsync("", Attrs(("body", "Hello"))));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "conversations.reply")]
    [Trait("Case", "RES-123")]
    public async Task ReplySendsKeywordFormAsMessageBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"message":{"id":12}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.ReplyAsync(
            5,
            Attrs(("message_type", "note"), ("body", "x")));

        Assert.NotNull(result);
        Assert.Equal("""{"id":12}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/5/messages",
            """{"message_type":"note","body":"x"}""");
    }

    [Fact]
    [Trait("Operation", "conversations.reply")]
    [Trait("Case", "RES-124")]
    public async Task ReplySendsPositionalMapAsMessageBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"message":{"id":12}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        var attributes = new Dictionary<string, object?> { ["message_type"] = "note", ["body"] = "x" };

        JsonElement? result = await client.Conversations.ReplyAsync(5, attributes);

        Assert.NotNull(result);
        Assert.Equal("""{"id":12}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/5/messages",
            """{"message_type":"note","body":"x"}""");
    }

    [Fact]
    [Trait("Operation", "conversations.reply")]
    [Trait("Case", "RES-125")]
    public async Task ReplySendsStringKeyedMapAsMessageBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"message":{"id":12}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        IReadOnlyDictionary<string, object?> attributes = new Dictionary<string, object?>
        {
            ["message_type"] = "note",
            ["body"] = "x",
        };

        JsonElement? result = await client.Conversations.ReplyAsync(5, attributes);

        Assert.NotNull(result);
        Assert.Equal("""{"id":12}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/5/messages",
            """{"message_type":"note","body":"x"}""");
    }

    [Fact]
    [Trait("Operation", "conversations.assign")]
    [Trait("Case", "RES-126")]
    public async Task AssignPatchesAssignEndpointAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"assignee_id":9}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.AssignAsync(5, Attrs(("teammate_id", 9)));

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"assignee_id":9}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/conversations/5/assign",
            """{"teammate_id":9}""");
    }

    [Fact]
    [Trait("Operation", "conversations.assign")]
    [Trait("Case", "RES-127")]
    public async Task AssignMergesPositionalMapWithKeywordAttributes()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"assignee_id":3}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        var attributes = Attrs(("teammate_id", 9));
        attributes["assignee_id"] = 3;

        JsonElement? result = await client.Conversations.AssignAsync(5, attributes);

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"assignee_id":3}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/conversations/5/assign",
            """{"teammate_id":9,"assignee_id":3}""");
    }

    [Fact]
    [Trait("Operation", "conversations.unassign")]
    [Trait("Case", "RES-128")]
    public async Task UnassignPatchesAssignWithNullAssigneeIdOverridingCallerValue()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"assignee_id":null}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        var attributes = Attrs(("teammate_id", 9), ("assignee_id", 3));

        JsonElement? result = await client.Conversations.UnassignAsync(5, attributes);

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"assignee_id":null}""", result.Value.GetRawText());
        Assert.Equal(3, attributes["assignee_id"]);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/conversations/5/assign",
            """{"teammate_id":9,"assignee_id":null}""");
    }

    [Fact]
    [Trait("Operation", "conversations.prioritize")]
    [Trait("Case", "RES-129")]
    public async Task PrioritizePatchesPriorityEndpointAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"priority":"high"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.PrioritizeAsync(5, Attrs(("priority", "high")));

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"priority":"high"}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/conversations/5/priority",
            """{"priority":"high"}""");
    }

    [Fact]
    [Trait("Operation", "conversations.counts")]
    [Trait("Case", "RES-130")]
    public async Task CountsFetchesCountsAndUnwrapsConversationCountEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation_count":{"open":4,"closed":2}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.CountsAsync();

        Assert.NotNull(result);
        Assert.Equal("""{"open":4,"closed":2}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/conversations/count");
    }

    [Fact]
    [Trait("Operation", "conversations.team_counts")]
    [Trait("Case", "RES-131")]
    public async Task TeamCountsFetchesTeamCountsAndUnwrapsConversationCountEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation_count":{"Support":3}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.TeamCountsAsync();

        Assert.NotNull(result);
        Assert.Equal("""{"Support":3}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/conversations/count/teams");
    }

    [Fact]
    [Trait("Operation", "conversations.teammate_counts")]
    [Trait("Case", "RES-132")]
    public async Task TeammateCountsFetchesTeammateCountsAndUnwrapsConversationCountEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation_count":{"Ada":5}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.TeammateCountsAsync();

        Assert.NotNull(result);
        Assert.Equal("""{"Ada":5}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/conversations/count/teammates");
    }

    [Fact]
    [Trait("Operation", "conversations.tag")]
    [Trait("Case", "RES-133")]
    public async Task TagPostsTagsAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"tags":[{"id":1,"name":"billing"}]}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.TagAsync(5, Attrs(("tags", new[] { "billing" })));

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"tags":[{"id":1,"name":"billing"}]}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/5/tags",
            """{"tags":["billing"]}""");
    }

    [Fact]
    [Trait("Operation", "conversations.untag")]
    [Trait("Case", "RES-134")]
    public async Task UntagDeletesTagsWithJsonBodyAndUnwrapsConversationEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"conversation":{"id":5,"tags":[]}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Conversations.UntagAsync(5, Attrs(("message_id", 1), ("tag_id", 2)));

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"tags":[]}""", result.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/conversations/5/tags",
            """{"message_id":1,"tag_id":2}""");
    }
}
