using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Tickets;

public sealed class TicketReadsTests
{
    private const string TicketTypeJson =
        """{"id":7,"name":"Refund request","description":"Customer refunds","icon":"refund","kind":"customer","states":[{"id":3,"category":"submitted","team_label":"New","customer_label":"Received","archived":false}],"fields":[{"id":11,"name":"Order","format":"text","options":[],"required_for_team":false,"required_for_customer":false,"required_to_close":false,"visible_to_customer":true,"description":null,"condition":null}]}""";

    private const string ArchivedTicketTypeJson = """{"id":8,"name":"Old refunds"}""";

    private const string StateJson =
        """{"id":3,"category":"submitted","team_label":"New","customer_label":"Received","archived":false}""";

    private const string ArchivedStateJson =
        """{"id":4,"category":"resolved","team_label":"Done","customer_label":"Finished","archived":true}""";

    private const string TicketJson =
        """{"id":7,"number":42,"kind":"internal","title":"Refund escalation","description":null,"ticket_type":{"id":9,"name":"Refund request","icon":"refund"},"ticket_state":{"id":3,"category":"submitted","team_label":"New","customer_label":"Received"},"fields":[],"contact":null,"company_id":null,"team_assigned_id":null,"teammate_assigned_id":null,"open":true,"state":"open","snoozed_until":null,"conversation_id":null,"linked_conversation_id":42,"shared":false,"created_by":{"id":5,"name":"Ada"},"created_at":1735000000,"updated_at":1735000100,"state_changed_at":1735000000,"first_resolved_at":null,"last_resolved_at":null,"url":"https://api.getgist.com/tickets/7"}""";

    private static TestClientScope Scope(MockHttpHandler handler)
        => new(handler, new GistClientOptions(), new TestHooks().Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static void AssertGet(RecordedRequest request, string url)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    public async Task ReadersReturnStableResourceInstances()
    {
        using var client = new GistClient("tok");
        TicketTypesResource ticketTypes = client.TicketTypes;
        TicketStatesResource ticketStates = client.TicketStates;
        TicketsResource tickets = client.Tickets;
        Assert.IsType<TicketTypesResource>(ticketTypes);
        Assert.IsType<TicketStatesResource>(ticketStates);
        Assert.IsType<TicketsResource>(tickets);
        Assert.Same(ticketTypes, client.TicketTypes);
        Assert.Same(ticketStates, client.TicketStates);
        Assert.Same(tickets, client.Tickets);
        TicketTypesResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.TicketTypes)));
        Assert.All(threads, item => Assert.Same(ticketTypes, item));
    }

    [Fact]
    [Trait("Operation", "ticket_types.list")]
    [Trait("Case", "RES-329")]
    public async Task TicketTypesListRequestsActiveTypesAndReturnsSinglePage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket_types\":[" + TicketTypeJson + "]}");
        using var scope = Scope(handler);

        Page page = await scope.Client.TicketTypes.ListAsync();

        Assert.Equal(new[] { TicketTypeJson }, Records(page));
        Assert.Empty(page.Pages);
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/ticket_types");
    }

    [Fact]
    [Trait("Operation", "ticket_types.list")]
    [Trait("Case", "RES-330")]
    public async Task TicketTypesListSelectsArchivedTypesOnlyWithArchivedTrue()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket_types\":[" + TicketTypeJson + "]}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket_types\":[" + ArchivedTicketTypeJson + "]}");
        using var scope = Scope(handler);

        Page active = await scope.Client.TicketTypes.ListAsync();
        Page archived = await scope.Client.TicketTypes.ListAsync(
            new Dictionary<string, object?> { ["archived"] = true });

        Assert.Equal(new[] { TicketTypeJson }, Records(active));
        Assert.Empty(active.Pages);
        Assert.False(active.HasNextPage);
        Assert.Null(await active.NextPageAsync());
        Assert.Equal(new[] { ArchivedTicketTypeJson }, Records(archived));
        Assert.Empty(archived.Pages);
        Assert.False(archived.HasNextPage);
        Assert.Null(await archived.NextPageAsync());
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/ticket_types");
        AssertGet(handler.Requests[1], "https://api.getgist.com/ticket_types?archived=true");
    }

    [Fact]
    [Trait("Operation", "ticket_types.find")]
    [Trait("Case", "RES-331")]
    public async Task TicketTypesFindFetchesTicketTypeAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket_type\":" + TicketTypeJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.TicketTypes.FindAsync(7);

        Assert.Equal(TicketTypeJson, result!.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/ticket_types/7");
    }

    [Fact]
    [Trait("Operation", "ticket_types.find")]
    [Trait("Case", "RES-332")]
    public async Task TicketTypesFindArchivedTypeWithArchivedTrueAndRejectsDefaultArchivedWith404()
    {
        const string errorBody =
            """{"errors":[{"code":"not_found","field":"id","value":"7","message":"Couldn't find Ticket type"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.NotFound, errorBody)
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket_type\":" + ArchivedTicketTypeJson + "}");
        using var scope = Scope(handler);

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.TicketTypes.FindAsync(7));

        Assert.Equal(404, error.Status);
        Assert.Equal("not_found", error.Code);
        Assert.Equal("Couldn't find Ticket type", error.Message);
        JsonElement? archived = await scope.Client.TicketTypes.FindAsync(
            7,
            new Dictionary<string, object?> { ["archived"] = true });
        Assert.Equal(ArchivedTicketTypeJson, archived!.Value.GetRawText());
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/ticket_types/7");
        AssertGet(handler.Requests[1], "https://api.getgist.com/ticket_types/7?archived=true");
    }

    [Fact]
    [Trait("Operation", "ticket_states.list")]
    [Trait("Case", "RES-333")]
    public async Task TicketStatesListRequestsStatesAndReturnsSinglePage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket_states\":[" + StateJson + "]}");
        using var scope = Scope(handler);

        Page page = await scope.Client.TicketStates.ListAsync();

        Assert.Equal(new[] { StateJson }, Records(page));
        Assert.Empty(page.Pages);
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/ticket_states");
    }

    [Fact]
    [Trait("Operation", "ticket_states.list")]
    [Trait("Case", "RES-334")]
    public async Task TicketStatesListIncludesArchivedStatesAndHasNoNextPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket_states\":[" + StateJson + "," + ArchivedStateJson + "]}");
        using var scope = Scope(handler);

        Page page = await scope.Client.TicketStates.ListAsync();

        Assert.Equal(new[] { StateJson, ArchivedStateJson }, Records(page));
        Assert.Empty(page.Pages);
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        RecordedRequest request = Assert.Single(handler.Requests);
        AssertGet(request, "https://api.getgist.com/ticket_states");
        Assert.DoesNotContain('?', request.Url);
    }

    [Fact]
    [Trait("Operation", "tickets.list")]
    [Trait("Case", "RES-335")]
    public async Task TicketsListFiltersByKindAndReturnsTicketsPage()
    {
        const string pageUrl =
            "https://api.getgist.com/tickets?kind=internal&page=2&per_page=50&order_by=updated_at&order=desc";
        const string pageJson =
            """{"first":"https://api.getgist.com/tickets?kind=internal&page=2&per_page=50&order_by=updated_at&order=desc","last":"https://api.getgist.com/tickets?kind=internal&page=2&per_page=50&order_by=updated_at&order=desc"}""";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"tickets\":[" + TicketJson + "],\"pages\":" + pageJson + "}");
        using var scope = Scope(handler);

        Page page = await scope.Client.Tickets.ListAsync(new Dictionary<string, object?>
        {
            ["kind"] = "internal",
            ["page"] = 2,
            ["per_page"] = 50,
            ["order_by"] = "updated_at",
            ["order"] = "desc",
        });

        Assert.Equal(new[] { TicketJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(pageUrl, page.Pages["first"].GetString());
        Assert.Equal(pageUrl, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), pageUrl);
    }

    [Fact]
    [Trait("Operation", "tickets.list")]
    [Trait("Case", "RES-336")]
    public async Task TicketsListTreatsEmptyObjectAsEmptyAndPreservesAscendingCursorSuffix()
    {
        const string emptyUrl = "https://api.getgist.com/tickets?kind=customer";
        const string cursor = "WyJ1cGRhdGVkX2F0IiwiYXNjIiwxNzM1MDAwMDAwMDAwMDAwLDdd.1735000001000000";
        const string nextCursor = "WyJ1cGRhdGVkX2F0IiwiYXNjIiwxNzM1MDAwMDAwMDAwMDAwLDhd.1735000001000000";
        const string cursorUrl =
            "https://api.getgist.com/tickets?kind=internal&order_by=updated_at&order=asc&starting_after="
            + cursor;
        const string nextUrl =
            "https://api.getgist.com/tickets?kind=internal&order_by=updated_at&order=asc&starting_after="
            + nextCursor;
        string cursorBody = "{\"tickets\":[" + TicketJson + "],\"pages\":{\"next\":\"" + nextUrl
            + "\",\"starting_after\":\"" + nextCursor + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, """{"tickets":{}}""")
            .EnqueueResponse(HttpStatusCode.OK, cursorBody)
            .EnqueueResponse(HttpStatusCode.OK, """{"tickets":{}}""");
        using var scope = Scope(handler);

        Page empty = await scope.Client.Tickets.ListAsync(
            new Dictionary<string, object?> { ["kind"] = "customer" });
        Page cursorPage = await scope.Client.Tickets.ListAsync(new Dictionary<string, object?>
        {
            ["kind"] = "internal",
            ["order_by"] = "updated_at",
            ["order"] = "asc",
            ["starting_after"] = cursor,
        });

        Assert.Empty(empty);
        Assert.Empty(empty.Pages);
        Assert.False(empty.HasNextPage);
        Assert.Null(await empty.NextPageAsync());
        Assert.Equal(new[] { TicketJson }, Records(cursorPage));
        Assert.Equal(nextUrl, cursorPage.Pages["next"].GetString());
        Assert.Equal(nextCursor, cursorPage.Pages["starting_after"].GetString());
        Assert.True(cursorPage.HasNextPage);
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], emptyUrl);
        AssertGet(handler.Requests[1], cursorUrl);
        Assert.EndsWith(".1735000001000000", handler.Requests[1].Url, StringComparison.Ordinal);

        Page? lastPage = await cursorPage.NextPageAsync();

        Assert.NotNull(lastPage);
        Assert.Empty(lastPage!);
        Assert.Empty(lastPage!.Pages);
        Assert.False(lastPage.HasNextPage);
        Assert.Null(await lastPage.NextPageAsync());
        Assert.Equal(3, handler.Requests.Count);
        AssertGet(handler.Requests[2], nextUrl);
        Assert.EndsWith(".1735000001000000", handler.Requests[2].Url, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Operation", "tickets.find")]
    [Trait("Case", "RES-337")]
    public async Task TicketsFindFetchesTicketByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + TicketJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.FindAsync(7);

        Assert.Equal(TicketJson, result!.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/tickets/7");
    }

    [Fact]
    [Trait("Operation", "tickets.find")]
    [Trait("Case", "RES-338")]
    public async Task TicketsFindRaisesNotFoundWhenWorkspaceOrTicketUnavailable()
    {
        const string errorBody =
            """{"errors":[{"code":"not_found","field":"id","value":"7","message":"Couldn't find Ticket"}]}""";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.NotFound, errorBody);
        using var scope = Scope(handler);

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Tickets.FindAsync(7));

        Assert.Equal(404, error.Status);
        Assert.Equal("not_found", error.Code);
        Assert.Equal("Couldn't find Ticket", error.Message);
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/tickets/7");
    }

    [Fact]
    [Trait("Operation", "tickets.list")]
    public async Task TicketsListForwardsSortAndUnrecognizedFiltersToServer()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"tickets":[]}""");
        using var scope = Scope(handler);

        Page page = await scope.Client.Tickets.ListAsync(new Dictionary<string, object?>
        {
            ["kind"] = "other",
            ["page"] = 0,
            ["per_page"] = 500,
            ["sort"] = "created_at",
            ["order"] = "sideways",
        });

        Assert.Empty(page);
        AssertGet(
            Assert.Single(handler.Requests),
            "https://api.getgist.com/tickets?kind=other&page=0&per_page=500&sort=created_at&order=sideways");
    }

    [Fact]
    public async Task FindRejectsInvalidIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var archivedQuery = new Dictionary<string, object?> { ["archived"] = true };

        foreach (object? id in required)
        {
            ArgumentException typeError = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.TicketTypes.FindAsync(id));
            Assert.Equal("id is required", typeError.Message);
            ArgumentException archivedError = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.TicketTypes.FindAsync(id, archivedQuery));
            Assert.Equal("id is required", archivedError.Message);
            ArgumentException ticketError = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.FindAsync(id));
            Assert.Equal("id is required", ticketError.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException typeError = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.TicketTypes.FindAsync(id));
            Assert.Equal("id is invalid", typeError.Message);
            ArgumentException archivedError = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.TicketTypes.FindAsync(id, archivedQuery));
            Assert.Equal("id is invalid", archivedError.Message);
            ArgumentException ticketError = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.FindAsync(id));
            Assert.Equal("id is invalid", ticketError.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task TicketReadsRaiseMappedErrorsForInvalidKindMissingCredentialsAndMissingScope()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.BadRequest,
                """{"errors":[{"code":"invalid_parameters","message":"Invalid kind"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Unauthorized,
                """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""")
            .EnqueueResponse(HttpStatusCode.Forbidden);
        using var scope = Scope(handler);

        BadRequestException badRequest = await Assert.ThrowsAsync<BadRequestException>(
            () => scope.Client.Tickets.ListAsync(new Dictionary<string, object?> { ["kind"] = "other" }));
        AuthenticationException unauthorized = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.TicketStates.ListAsync());
        PermissionException forbidden = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.TicketTypes.ListAsync());

        Assert.Equal(400, badRequest.Status);
        Assert.Equal("invalid_parameters", badRequest.Code);
        Assert.Equal("Invalid kind", badRequest.Message);
        Assert.Equal(401, unauthorized.Status);
        Assert.Equal("authentication_failed", unauthorized.Code);
        Assert.Equal("Access token is missing in the request", unauthorized.Message);
        Assert.Equal(403, forbidden.Status);
        Assert.Equal("HTTP 403", forbidden.Message);
        Assert.Equal(3, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/tickets?kind=other");
        AssertGet(handler.Requests[1], "https://api.getgist.com/ticket_states");
        AssertGet(handler.Requests[2], "https://api.getgist.com/ticket_types");
    }

    [Fact]
    public async Task TicketListsRaiseNotFoundWhenTicketsAreUnavailableForWorkspace()
    {
        const string errorBody = """{"errors":[{"code":"not_found","message":"Couldn't find Ticket"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.NotFound, errorBody)
            .EnqueueResponse(HttpStatusCode.NotFound, errorBody)
            .EnqueueResponse(HttpStatusCode.NotFound, errorBody);
        using var scope = Scope(handler);

        async Task AssertNotFoundAsync(Func<Task> call)
        {
            NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(call);
            Assert.Equal(404, error.Status);
            Assert.Equal("not_found", error.Code);
            Assert.Equal("Couldn't find Ticket", error.Message);
        }

        await AssertNotFoundAsync(() => scope.Client.TicketTypes.ListAsync());
        await AssertNotFoundAsync(() => scope.Client.TicketStates.ListAsync());
        await AssertNotFoundAsync(() => scope.Client.Tickets.ListAsync());
        Assert.Equal(3, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/ticket_types");
        AssertGet(handler.Requests[1], "https://api.getgist.com/ticket_states");
        AssertGet(handler.Requests[2], "https://api.getgist.com/tickets");
    }

    [Fact]
    public async Task AllTicketReadsHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;

        Task[] calls =
        [
            scope.Client.TicketTypes.ListAsync(cancellationToken: token),
            scope.Client.TicketTypes.FindAsync(7, cancellationToken: token),
            scope.Client.TicketStates.ListAsync(token),
            scope.Client.Tickets.ListAsync(cancellationToken: token),
            scope.Client.Tickets.FindAsync(7, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AllTicketReadsPropagateCancellationDuringIoWithoutRetry()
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
            scope.Client.TicketTypes.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.TicketTypes.FindAsync(7, cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.TicketStates.ListAsync(token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Tickets.ListAsync(cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Tickets.FindAsync(7, token));
    }
}
