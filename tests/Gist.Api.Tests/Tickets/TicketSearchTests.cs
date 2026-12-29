using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Tickets;

public sealed class TicketSearchTests
{
    private const string TicketJson =
        """{"id":7,"number":42,"kind":"internal","title":"Refund escalation","description":null,"ticket_type":{"id":9,"name":"Refund request","icon":"refund"},"ticket_state":{"id":3,"category":"submitted","team_label":"New","customer_label":"Received"},"fields":[],"contact":null,"company_id":null,"team_assigned_id":null,"teammate_assigned_id":null,"open":true,"state":"open","snoozed_until":null,"conversation_id":null,"linked_conversation_id":42,"shared":false,"created_by":{"id":5,"name":"Ada"},"created_at":1735000000,"updated_at":1735000100,"state_changed_at":1735000000,"first_resolved_at":null,"last_resolved_at":null,"url":"https://api.getgist.com/tickets/7"}""";

    private static readonly string OtherTicketJson = TicketJson.Replace(
        "\"id\":7,\"number\":42,\"kind\":\"internal\",\"title\":\"Refund escalation\"",
        "\"id\":8,\"number\":43,\"kind\":\"internal\",\"title\":\"Billing\"",
        StringComparison.Ordinal);

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static void AssertPost(
        RecordedRequest request,
        string url,
        string body,
        string token = "tok")
    {
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal($"Bearer {token}", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal(body, request.BodyText);
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    [Trait("Case", "RES-339")]
    public async Task SearchPostsNestedFilterQueryWithTimeFiltersAndReturnsTicketsPage()
    {
        const string filterPayload =
            """{"filter_query":[{"criteria":[{"key":"kind","operator":"=","value":"internal"},{"key":"title","operator":"~","value":"refund"}]},{"criteria":[{"key":"ticket_state_id","operator":"IN","value":[3,5]}]}]}""";
        const string url =
            "https://api.getgist.com/tickets/search?page=2&per_page=10&order_by=created_at&order=asc&created_since=1735000000&updated_since=1735000100";
        object[] filter =
        [
            new Dictionary<string, object?>
            {
                ["criteria"] = new object[]
                {
                    new Dictionary<string, object?> { ["key"] = "kind", ["operator"] = "=", ["value"] = "internal" },
                    new Dictionary<string, object?> { ["key"] = "title", ["operator"] = "~", ["value"] = "refund" },
                },
            },
            new Dictionary<string, object?>
            {
                ["criteria"] = new object[]
                {
                    new Dictionary<string, object?>
                    {
                        ["key"] = "ticket_state_id",
                        ["operator"] = "IN",
                        ["value"] = new[] { 3, 5 },
                    },
                },
            },
        ];
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"tickets\":[" + TicketJson + "],\"pages\":{\"first\":\"" + url + "\",\"last\":\"" + url + "\"}}");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("sk-gist-read-only", httpClient);

        Page page = await client.Tickets.SearchAsync(
            filter,
            new Dictionary<string, object?>
            {
                ["page"] = 2,
                ["per_page"] = 10,
                ["order_by"] = "created_at",
                ["order"] = "asc",
                ["created_since"] = 1735000000L,
                ["updated_since"] = 1735000100L,
            });

        Assert.Equal(new[] { TicketJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(url, page.Pages["first"].GetString());
        Assert.Equal(url, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        RecordedRequest request = Assert.Single(handler.Requests);
        AssertPost(request, url, filterPayload, "sk-gist-read-only");
        Assert.Equal(1, handler.RequestCount);
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    [Trait("Case", "RES-340")]
    public async Task SearchRePostsSameOriginalBodyAcrossCursorPagesAndStopsAtEmptyTicketsObject()
    {
        const string cursor = "WyJ1cGRhdGVkX2F0IiwiYXNjIiwxNzM1MDAwMDAwMDAwMDAwLDdd.1735000001000000";
        const string nextCursor = "WyJ1cGRhdGVkX2F0IiwiYXNjIiwxNzM1MDAwMDAwMDAwMDAwLDhd.1735000001000000";
        const string baseUrl =
            "https://api.getgist.com/tickets/search?order_by=updated_at&order=asc&per_page=2&created_since=1735000000&updated_since=1735000100";
        string nextUrl = baseUrl + "&starting_after=" + cursor;
        string lastUrl = baseUrl + "&starting_after=" + nextCursor;
        const string filterPayload =
            """{"filter_query":[{"criteria":[{"key":"title","operator":"~","value":"refund"}]},{"criteria":[{"key":"ticket_state_id","operator":"IN","value":[3,5]}]}]}""";
        var stateValues = new List<int> { 3, 5 };
        object[] filter =
        [
            new Dictionary<string, object?>
            {
                ["criteria"] = new object[]
                {
                    new Dictionary<string, object?> { ["key"] = "title", ["operator"] = "~", ["value"] = "refund" },
                },
            },
            new Dictionary<string, object?>
            {
                ["criteria"] = new object[]
                {
                    new Dictionary<string, object?>
                    {
                        ["key"] = "ticket_state_id",
                        ["operator"] = "IN",
                        ["value"] = stateValues,
                    },
                },
            },
        ];
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, """{"tickets":{}}""")
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"tickets\":[" + TicketJson + "],\"pages\":{\"next\":\"" + nextUrl
                + "\",\"starting_after\":\"" + cursor + "\"}}")
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"tickets\":[" + OtherTicketJson + "],\"pages\":{\"next\":\"" + lastUrl
                + "\",\"starting_after\":\"" + nextCursor + "\"}}")
            .EnqueueResponse(HttpStatusCode.OK, """{"tickets":{}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("sk-gist-read-only", httpClient);

        Page empty = await client.Tickets.SearchAsync();
        Page first = await client.Tickets.SearchAsync(
            filter,
            new Dictionary<string, object?>
            {
                ["order_by"] = "updated_at",
                ["order"] = "asc",
                ["per_page"] = 2,
                ["created_since"] = 1735000000L,
                ["updated_since"] = 1735000100L,
            });

        Assert.Equal(filterPayload, JsonSerializer.Serialize(new Dictionary<string, object?> { ["filter_query"] = filter }));
        Assert.Empty(empty);
        Assert.Empty(empty.Pages);
        Assert.False(empty.HasNextPage);
        Assert.Null(await empty.NextPageAsync());
        Assert.Equal(new[] { TicketJson }, Records(first));
        Assert.Equal(nextUrl, first.Pages["next"].GetString());
        Assert.Equal(cursor, first.Pages["starting_after"].GetString());
        Assert.True(first.HasNextPage);
        Assert.Equal(2, handler.RequestCount);

        ((Dictionary<string, object?>)((object[])((Dictionary<string, object?>)filter[0])["criteria"]!)[0]!)["value"] =
            "tampered";
        stateValues.Add(99);

        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { OtherTicketJson }, Records(second!));
        Assert.Equal(lastUrl, second!.Pages["next"].GetString());
        Assert.Equal(nextCursor, second.Pages["starting_after"].GetString());
        Assert.True(second.HasNextPage);
        Assert.Equal(3, handler.RequestCount);

        Page? third = await second.NextPageAsync();

        Assert.NotNull(third);
        Assert.Empty(third!);
        Assert.Empty(third.Pages);
        Assert.False(third.HasNextPage);
        Assert.Null(await third.NextPageAsync());
        Assert.Equal(4, handler.RequestCount);
        AssertPost(handler.Requests[0], "https://api.getgist.com/tickets/search", """{"filter_query":[]}""", "sk-gist-read-only");
        AssertPost(handler.Requests[1], baseUrl, filterPayload, "sk-gist-read-only");
        AssertPost(handler.Requests[2], nextUrl, filterPayload, "sk-gist-read-only");
        AssertPost(handler.Requests[3], lastUrl, filterPayload, "sk-gist-read-only");
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Get);
        Assert.Equal(4, handler.Requests.Select(item => item.Url).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    public async Task SearchStopsAutoPagingWhenPagesNextLinkRepeats()
    {
        const string filterPayload =
            """{"filter_query":[{"criteria":[{"key":"kind","operator":"=","value":"internal"}]}]}""";
        const string firstUrl = "https://api.getgist.com/tickets/search?per_page=1";
        const string nextUrl = firstUrl + "&starting_after=repeat";
        object[] filter =
        [
            new Dictionary<string, object?>
            {
                ["criteria"] = new object[]
                {
                    new Dictionary<string, object?> { ["key"] = "kind", ["operator"] = "=", ["value"] = "internal" },
                },
            },
        ];
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"tickets\":[" + TicketJson + "],\"pages\":{\"next\":\"" + nextUrl + "\"}}")
            .EnqueueResponse(
                HttpStatusCode.OK,
                "{\"tickets\":[" + OtherTicketJson + "],\"pages\":{\"next\":\"" + nextUrl + "\"}}");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);
        Page first = await client.Tickets.SearchAsync(
            filter,
            new Dictionary<string, object?> { ["per_page"] = 1 });
        var records = new List<string>();

        await foreach (JsonElement record in first.AutoPagingAsync())
        {
            records.Add(record.GetRawText());
        }

        Assert.Equal(new[] { TicketJson, OtherTicketJson }, records);
        Assert.Equal(2, handler.RequestCount);
        AssertPost(handler.Requests[0], firstUrl, filterPayload);
        AssertPost(handler.Requests[1], nextUrl, filterPayload);
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    public async Task SearchDoesNotRetryA503EvenWithRetriesEnabled()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"status":"error","errors":"Unavailable"}""");
        var hooks = new TestHooks();
        using var scope = new TestClientScope(
            handler,
            new GistClientOptions { MaxRetries = 2 },
            hooks.Build(),
            token: "sk-gist-read-only");

        ServerException error = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.Tickets.SearchAsync(
                Array.Empty<object?>(),
                new Dictionary<string, object?> { ["page"] = 1 }));

        Assert.Equal(503, error.Status);
        Assert.Equal("Unavailable", error.Message);
        Assert.Single(handler.Requests);
        Assert.Empty(hooks.Pauses);
        AssertPost(
            handler.Requests[0],
            "https://api.getgist.com/tickets/search?page=1",
            """{"filter_query":[]}""",
            "sk-gist-read-only");
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    public async Task SearchRaisesMappedErrorsForInvalidInputCredentialsPermissionsAndUnavailableWorkspaces()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.BadRequest,
                """{"errors":[{"code":"invalid_parameters","message":"filter_query must be an array of blocks with criteria"}]}""")
            .EnqueueResponse(
                HttpStatusCode.BadRequest,
                """{"errors":[{"code":"invalid_parameters","message":"Invalid ticket pagination"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Unauthorized,
                """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Forbidden,
                """{"errors":[{"code":"action_forbidden","message":"Forbidden"}]}""")
            .EnqueueResponse(
                HttpStatusCode.NotFound,
                """{"errors":[{"code":"not_found","field":"id","value":null,"message":"Couldn't find Ticket"}]}""")
            .EnqueueResponse(
                HttpStatusCode.OK,
                """{"errors":["Something went wrong. Please try again later."]}""");
        using var scope = new TestClientScope(
            handler,
            new GistClientOptions(),
            new TestHooks().Build());

        BadRequestException invalidFilter = await Assert.ThrowsAsync<BadRequestException>(
            () => scope.Client.Tickets.SearchAsync(
                "bad",
                new Dictionary<string, object?> { ["page"] = 1 }));
        Assert.Equal(400, invalidFilter.Status);
        Assert.Equal("invalid_parameters", invalidFilter.Code);
        Assert.Equal("filter_query must be an array of blocks with criteria", invalidFilter.Message);

        BadRequestException pagination = await Assert.ThrowsAsync<BadRequestException>(
            () => scope.Client.Tickets.SearchAsync(
                Array.Empty<object?>(),
                new Dictionary<string, object?> { ["page"] = 0 }));
        Assert.Equal(400, pagination.Status);
        Assert.Equal("invalid_parameters", pagination.Code);
        Assert.Equal("Invalid ticket pagination", pagination.Message);

        AuthenticationException unauthorized = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Tickets.SearchAsync(
                Array.Empty<object?>(),
                new Dictionary<string, object?> { ["order"] = "desc" }));
        Assert.Equal(401, unauthorized.Status);
        Assert.Equal("authentication_failed", unauthorized.Code);
        Assert.Equal("Access token is missing in the request", unauthorized.Message);

        PermissionException forbidden = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Tickets.SearchAsync(
                Array.Empty<object?>(),
                new Dictionary<string, object?> { ["order"] = "asc" }));
        Assert.Equal(403, forbidden.Status);
        Assert.Equal("action_forbidden", forbidden.Code);
        Assert.Equal("Forbidden", forbidden.Message);

        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Tickets.SearchAsync(
                Array.Empty<object?>(),
                new Dictionary<string, object?> { ["per_page"] = 1 }));
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Ticket", missing.Message);

        UnprocessableEntityException successErrors = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.SearchAsync(
                Array.Empty<object?>(),
                new Dictionary<string, object?> { ["per_page"] = 2 }));
        Assert.Equal(200, successErrors.Status);
        Assert.Equal("Something went wrong. Please try again later.", successErrors.Message);

        Assert.Equal(6, handler.RequestCount);
        AssertPost(
            handler.Requests[0],
            "https://api.getgist.com/tickets/search?page=1",
            """{"filter_query":"bad"}""");
        AssertPost(
            handler.Requests[1],
            "https://api.getgist.com/tickets/search?page=0",
            """{"filter_query":[]}""");
        AssertPost(
            handler.Requests[2],
            "https://api.getgist.com/tickets/search?order=desc",
            """{"filter_query":[]}""");
        AssertPost(
            handler.Requests[3],
            "https://api.getgist.com/tickets/search?order=asc",
            """{"filter_query":[]}""");
        AssertPost(
            handler.Requests[4],
            "https://api.getgist.com/tickets/search?per_page=1",
            """{"filter_query":[]}""");
        AssertPost(
            handler.Requests[5],
            "https://api.getgist.com/tickets/search?per_page=2",
            """{"filter_query":[]}""");
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    public async Task SearchHonorsPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = new TestClientScope(
            handler,
            new GistClientOptions(),
            new TestHooks().Build());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => scope.Client.Tickets.SearchAsync(cancellationToken: cancellation.Token));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    public async Task SearchPropagatesCancellationDuringIoWithoutRetry()
    {
        const string body =
            """{"filter_query":[{"criteria":[{"key":"kind","operator":"=","value":"internal"}]}]}""";
        var handler = new MockHttpHandler();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        handler.Enqueue(async (request, cancellationToken) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var hooks = new TestHooks();
        using var scope = new TestClientScope(
            handler,
            new GistClientOptions { MaxRetries = 2 },
            hooks.Build());
        using var cancellation = new CancellationTokenSource();
        object[] filter =
        [
            new Dictionary<string, object?>
            {
                ["criteria"] = new object[]
                {
                    new Dictionary<string, object?> { ["key"] = "kind", ["operator"] = "=", ["value"] = "internal" },
                },
            },
        ];

        Task<Page> task = scope.Client.Tickets.SearchAsync(
            filter,
            new Dictionary<string, object?> { ["page"] = 1 },
            cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Single(handler.Requests);
        Assert.Empty(hooks.Pauses);
        AssertPost(
            handler.Requests[0],
            "https://api.getgist.com/tickets/search?page=1",
            body);
    }

    [Fact]
    [Trait("Operation", "tickets.search")]
    public async Task SearchPagingHonorsCancellationWithoutPrefetch()
    {
        const string nextUrl = "https://api.getgist.com/tickets/search?page=2";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"tickets\":[" + TicketJson + "],\"pages\":{\"next\":\"" + nextUrl + "\"}}");
        using var scope = new TestClientScope(
            handler,
            new GistClientOptions(),
            new TestHooks().Build());
        Page first = await scope.Client.Tickets.SearchAsync();
        using var nextCancellation = new CancellationTokenSource();
        nextCancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => first.NextPageAsync(nextCancellation.Token));

        Assert.Single(handler.Requests);
        using var iterationCancellation = new CancellationTokenSource();
        var records = new List<string>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (JsonElement record in first.AutoPagingAsync(iterationCancellation.Token))
            {
                records.Add(record.GetRawText());
                iterationCancellation.Cancel();
            }
        });
        Assert.Equal(new[] { TicketJson }, records);
        Assert.Single(handler.Requests);
    }
}
