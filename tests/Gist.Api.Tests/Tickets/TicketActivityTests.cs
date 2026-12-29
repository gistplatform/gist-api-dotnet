using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Tickets;

public sealed class TicketActivityTests
{
    private const string NoteJson =
        """{"id":21,"ticket_id":7,"message_type":"note","is_inbound":false,"created_at":1735000200,"updated_at":1735000200,"channel":"api","author":{"type":"teammate","id":5,"email":"ada@example.com"},"body":"Stock checked"}""";

    private const string BotNoteJson =
        """{"id":22,"ticket_id":7,"message_type":"note","is_inbound":false,"created_at":1735000200,"updated_at":1735000200,"channel":"api","author":{"type":"bot"},"body":"Automated note"}""";

    private const string HumanNoteJson =
        """{"id":23,"ticket_id":7,"message_type":"note","is_inbound":false,"created_at":1735000200,"updated_at":1735000200,"channel":"api","author":{"type":"teammate","id":5,"email":"ada@example.com"},"body":"Reviewing"}""";

    private const string TicketJson =
        """{"id":7,"number":42,"kind":"internal","title":"Refund escalation","description":null,"ticket_type":{"id":9,"name":"Refund request","icon":"refund"},"ticket_state":{"id":3,"category":"submitted","team_label":"New","customer_label":"Received"},"fields":[],"contact":null,"company_id":null,"team_assigned_id":null,"teammate_assigned_id":null,"open":true,"state":"open","snoozed_until":null,"conversation_id":null,"linked_conversation_id":42,"shared":false,"created_by":{"id":5,"name":"Ada"},"created_at":1735000000,"updated_at":1735000100,"state_changed_at":1735000000,"first_resolved_at":null,"last_resolved_at":null,"url":"https://api.getgist.com/tickets/7"}""";

    private static readonly string AssignedTicketJson = TicketJson.Replace(
        "\"team_assigned_id\":null,\"teammate_assigned_id\":null",
        "\"team_assigned_id\":null,\"teammate_assigned_id\":5",
        StringComparison.Ordinal);

    private static readonly string TeamAssignedTicketJson = TicketJson.Replace(
        "\"team_assigned_id\":null,\"teammate_assigned_id\":null",
        "\"team_assigned_id\":9,\"teammate_assigned_id\":null",
        StringComparison.Ordinal);

    private static readonly string ClosedTicketJson = TicketJson.Replace(
        "\"state\":\"open\"",
        "\"state\":\"closed\"",
        StringComparison.Ordinal);

    private static readonly string SnoozedTicketJson = TicketJson.Replace(
        "\"state\":\"open\",\"snoozed_until\":null",
        "\"state\":\"snoozed\",\"snoozed_until\":1800000000",
        StringComparison.Ordinal);

    private static TestClientScope Scope(
        MockHttpHandler handler,
        GistClientOptions? options = null,
        TestHooks? hooks = null)
        => new(handler, options ?? new GistClientOptions(), (hooks ?? new TestHooks()).Build());

    private static string[] Records(Page page)
        => page.Records.Select(record => record.GetRawText()).ToArray();

    private static void AssertGet(RecordedRequest request, string url)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    private static void AssertJsonRequest(RecordedRequest request, HttpMethod method, string url, string body)
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal(body, request.BodyText);
    }

    [Fact]
    [Trait("Operation", "tickets.messages")]
    [Trait("Case", "RES-347")]
    public async Task MessagesRequestsNotesWithPagingFiltersAndReturnsMessagesPage()
    {
        const string url =
            "https://api.getgist.com/tickets/7/messages?page=2&per_page=50&order_by=created_at&order=desc";
        string pageJson = "{\"first\":\"" + url + "\",\"last\":\"" + url + "\"}";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"messages\":[" + NoteJson + "],\"pages\":" + pageJson + "}");
        using var scope = Scope(handler);

        Page page = await scope.Client.Tickets.MessagesAsync(7, new Dictionary<string, object?>
        {
            ["page"] = 2,
            ["per_page"] = 50,
            ["order_by"] = "created_at",
            ["order"] = "desc",
        });

        Assert.Equal(new[] { NoteJson }, Records(page));
        Assert.Equal(2, page.Pages.Count);
        Assert.Equal(url, page.Pages["first"].GetString());
        Assert.Equal(url, page.Pages["last"].GetString());
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        RecordedRequest request = Assert.Single(handler.Requests);
        AssertGet(request, url);
        Assert.Equal(1, handler.RequestCount);
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Url.Contains("/conversations/", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "tickets.messages")]
    [Trait("Case", "RES-348")]
    public async Task MessagesPreservesCursorOrderAndReturnsEmptyMessagesArrayPage()
    {
        const string cursor = "WyJ1cGRhdGVkX2F0IiwiYXNjIiwxNzM1MDAwMTUwMDAwMDAwLDdd.1735000200000000";
        const string nextCursor = "WyJ1cGRhdGVkX2F0IiwiYXNjIiwxNzM1MDAwMTAwMDAwMDAwLDZd.1735000200000000";
        const string url =
            "https://api.getgist.com/tickets/7/messages?per_page=1&order_by=updated_at&order=asc&starting_after="
            + cursor;
        const string nextUrl =
            "https://api.getgist.com/tickets/7/messages?per_page=1&order_by=updated_at&order=asc&starting_after="
            + nextCursor;
        string firstBody = "{\"messages\":[" + NoteJson + "],\"pages\":{\"next\":\"" + nextUrl
            + "\",\"starting_after\":\"" + cursor + "\"}}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, firstBody)
            .EnqueueResponse(HttpStatusCode.OK, """{"messages":[],"pages":{}}""");
        using var scope = Scope(handler);

        Page firstPage = await scope.Client.Tickets.MessagesAsync(7, new Dictionary<string, object?>
        {
            ["per_page"] = 1,
            ["order_by"] = "updated_at",
            ["order"] = "asc",
            ["starting_after"] = cursor,
        });

        Assert.Equal(new[] { NoteJson }, Records(firstPage));
        Assert.Equal(2, firstPage.Pages.Count);
        Assert.Equal(nextUrl, firstPage.Pages["next"].GetString());
        Assert.Equal(cursor, firstPage.Pages["starting_after"].GetString());
        Assert.True(firstPage.HasNextPage);
        Assert.Equal(1, handler.RequestCount);
        Assert.EndsWith(".1735000200000000", handler.Requests[0].Url, StringComparison.Ordinal);

        Page? emptyPage = await firstPage.NextPageAsync();

        Assert.NotNull(emptyPage);
        Assert.Empty(emptyPage!);
        Assert.Empty(emptyPage!.Pages);
        Assert.False(emptyPage.HasNextPage);
        Assert.Null(await emptyPage.NextPageAsync());
        Assert.Equal(2, handler.Requests.Count);
        AssertGet(handler.Requests[0], url);
        AssertGet(handler.Requests[1], nextUrl);
        Assert.EndsWith(".1735000200000000", handler.Requests[1].Url, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Operation", "tickets.add_note")]
    [Trait("Case", "RES-349")]
    public async Task AddNotePostsPrivateNoteWithActorAndUnwrapsMessageEnvelope()
    {
        const string url = "https://api.getgist.com/tickets/7/messages";
        var attributes = new Dictionary<string, object?>
        {
            ["teammate_id"] = 5,
            ["body"] = "Stock checked",
            ["message_type"] = "note",
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"message\":" + NoteJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.AddNoteAsync(7, attributes);

        Assert.Equal(NoteJson, result!.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"teammate_id":5,"body":"Stock checked","message_type":"note"}""");
        Assert.Equal(3, attributes.Count);
        Assert.Equal(5, attributes["teammate_id"]);
        Assert.Equal("Stock checked", attributes["body"]);
        Assert.Equal("note", attributes["message_type"]);
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Url.Contains("/conversations/", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "tickets.add_note")]
    [Trait("Case", "RES-350")]
    public async Task AddNoteAcceptsBotAndEmailActorsAndRejectsPublicReply()
    {
        const string url = "https://api.getgist.com/tickets/7/messages";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"message\":" + BotNoteJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"message\":" + HumanNoteJson + "}")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"internal_ticket_notes_only","message":"Internal tickets accept notes only."}]}""");
        using var scope = Scope(handler);

        JsonElement? bot = await scope.Client.Tickets.AddNoteAsync(7, new Dictionary<string, object?>
        {
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
            ["body"] = "Automated note",
        });
        JsonElement? human = await scope.Client.Tickets.AddNoteAsync(7, new Dictionary<string, object?>
        {
            ["email"] = "ada@example.com",
            ["body"] = "Reviewing",
        });
        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.AddNoteAsync(7, new Dictionary<string, object?>
            {
                ["teammate_id"] = 5,
                ["body"] = "Public?",
                ["message_type"] = "reply",
            }));

        Assert.Equal(BotNoteJson, bot!.Value.GetRawText());
        Assert.Equal("bot", bot.Value.GetProperty("author").GetProperty("type").GetString());
        Assert.Equal(HumanNoteJson, human!.Value.GetRawText());
        Assert.Equal("teammate", human.Value.GetProperty("author").GetProperty("type").GetString());
        Assert.Equal("ada@example.com", human.Value.GetProperty("author").GetProperty("email").GetString());
        Assert.Equal(422, error.Status);
        Assert.Equal("internal_ticket_notes_only", error.Code);
        Assert.Equal("Internal tickets accept notes only.", error.Message);
        Assert.Equal(3, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            url,
            """{"from":{"type":"bot"},"body":"Automated note"}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            url,
            """{"email":"ada@example.com","body":"Reviewing"}""");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            url,
            """{"teammate_id":5,"body":"Public?","message_type":"reply"}""");
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Url.Contains("/conversations/", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Operation", "tickets.assign")]
    [Trait("Case", "RES-351")]
    public async Task AssignAssignsTeammateAndUnwrapsTicketEnvelope()
    {
        const string url = "https://api.getgist.com/tickets/7/assign";
        var attributes = new Dictionary<string, object?>
        {
            ["assignee_id"] = 5,
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + AssignedTicketJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.AssignAsync(7, attributes);

        Assert.Equal(AssignedTicketJson, result!.Value.GetRawText());
        Assert.Equal(5, result.Value.GetProperty("teammate_assigned_id").GetInt32());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("team_assigned_id").ValueKind);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            url,
            """{"assignee_id":5,"from":{"type":"bot"}}""");
        Assert.Equal(2, attributes.Count);
        Assert.Equal(5, attributes["assignee_id"]);
        Assert.Equal("bot", ((Dictionary<string, object?>)attributes["from"]!)["type"]);
    }

    [Fact]
    [Trait("Operation", "tickets.assign")]
    [Trait("Case", "RES-352")]
    public async Task AssignAssignsTeamAndClearsAssignmentWithExplicitNull()
    {
        const string url = "https://api.getgist.com/tickets/7/assign";
        var clearAttributes = new Dictionary<string, object?> { ["assignee_id"] = null };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + TeamAssignedTicketJson + "}")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + TicketJson + "}");
        using var scope = Scope(handler);

        JsonElement? team = await scope.Client.Tickets.AssignAsync(7, new Dictionary<string, object?>
        {
            ["assignee_id"] = 9,
            ["assignee_type"] = "team",
        });
        JsonElement? cleared = await scope.Client.Tickets.AssignAsync(7, clearAttributes);

        Assert.Equal(TeamAssignedTicketJson, team!.Value.GetRawText());
        Assert.Equal(9, team.Value.GetProperty("team_assigned_id").GetInt32());
        Assert.Equal(JsonValueKind.Null, team.Value.GetProperty("teammate_assigned_id").ValueKind);
        Assert.Equal(TicketJson, cleared!.Value.GetRawText());
        Assert.Equal(JsonValueKind.Null, cleared.Value.GetProperty("team_assigned_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, cleared.Value.GetProperty("teammate_assigned_id").ValueKind);
        Assert.Contains("assignee_id", clearAttributes.Keys);
        Assert.Null(clearAttributes["assignee_id"]);
        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Patch,
            url,
            """{"assignee_id":9,"assignee_type":"team"}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Patch,
            url,
            """{"assignee_id":null}""");
    }

    [Fact]
    [Trait("Operation", "tickets.change_status")]
    [Trait("Case", "RES-353")]
    public async Task ChangeStatusClosesTicketAndUnwrapsTicketEnvelope()
    {
        const string url = "https://api.getgist.com/tickets/7/status";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + ClosedTicketJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.ChangeStatusAsync(7, new Dictionary<string, object?>
        {
            ["state"] = "closed",
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        });

        Assert.Equal(ClosedTicketJson, result!.Value.GetRawText());
        Assert.Equal("closed", result.Value.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("snoozed_until").ValueKind);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            url,
            """{"state":"closed","from":{"type":"bot"}}""");
    }

    [Fact]
    [Trait("Operation", "tickets.change_status")]
    [Trait("Case", "RES-354")]
    public async Task ChangeStatusSnoozesUntilExplicitTimestampAndSurfacesCustomerTicketRefusal()
    {
        const string snoozeUrl = "https://api.getgist.com/tickets/7/status";
        const string customerUrl = "https://api.getgist.com/tickets/8/status";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + SnoozedTicketJson + "}")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"use_conversation","message":"Use the conversation for this customer ticket."}]}""");
        using var scope = Scope(handler);

        JsonElement? snoozed = await scope.Client.Tickets.ChangeStatusAsync(
            7,
            new Dictionary<string, object?>
            {
                ["state"] = "snoozed",
                ["snooze_until"] = 1800000000,
                ["email"] = "ada@example.com",
            });
        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.ChangeStatusAsync(8, new Dictionary<string, object?>
            {
                ["state"] = "closed",
                ["teammate_id"] = 5,
            }));

        Assert.Equal(SnoozedTicketJson, snoozed!.Value.GetRawText());
        Assert.Equal("snoozed", snoozed.Value.GetProperty("state").GetString());
        Assert.Equal(1800000000L, snoozed.Value.GetProperty("snoozed_until").GetInt64());
        Assert.Equal(422, error.Status);
        Assert.Equal("use_conversation", error.Code);
        Assert.Equal("Use the conversation for this customer ticket.", error.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Patch,
            snoozeUrl,
            """{"state":"snoozed","snooze_until":1800000000,"email":"ada@example.com"}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Patch,
            customerUrl,
            """{"state":"closed","teammate_id":5}""");
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Url.Contains("/conversations/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PrivateActivityRejectsInvalidTicketIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var query = new Dictionary<string, object?> { ["page"] = 1 };
        var attributes = new Dictionary<string, object?> { ["body"] = "Note" };

        foreach (object? id in required)
        {
            ArgumentException messages = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.MessagesAsync(id, query));
            Assert.Equal("ticket_id is required", messages.Message);
            ArgumentException note = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.AddNoteAsync(id, attributes));
            Assert.Equal("ticket_id is required", note.Message);
            ArgumentException assign = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.AssignAsync(id, new Dictionary<string, object?> { ["assignee_id"] = 5 }));
            Assert.Equal("ticket_id is required", assign.Message);
            ArgumentException status = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.ChangeStatusAsync(id, new Dictionary<string, object?> { ["state"] = "closed" }));
            Assert.Equal("ticket_id is required", status.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException messages = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.MessagesAsync(id, query));
            Assert.Equal("ticket_id is invalid", messages.Message);
            ArgumentException note = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.AddNoteAsync(id, attributes));
            Assert.Equal("ticket_id is invalid", note.Message);
            ArgumentException assign = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.AssignAsync(id, new Dictionary<string, object?> { ["assignee_id"] = 5 }));
            Assert.Equal("ticket_id is invalid", assign.Message);
            ArgumentException status = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.ChangeStatusAsync(id, new Dictionary<string, object?> { ["state"] = "closed" }));
            Assert.Equal("ticket_id is invalid", status.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task PrivateActivityMapsPagingAuthPermissionUnavailableAndValidationErrors()
    {
        const string noteUrl = "https://api.getgist.com/tickets/8/messages";
        const string authBody = """{"email":"ada@example.com","body":"Note"}""";
        const string blankBody = """{"teammate_id":5,"body":" "}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.BadRequest,
                """{"errors":[{"code":"invalid_parameters","message":"Invalid ticket pagination"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Unauthorized,
                """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Forbidden,
                """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""")
            .EnqueueResponse(
                HttpStatusCode.NotFound,
                """{"errors":[{"code":"not_found","field":"id","value":"9","message":"Couldn't find Ticket"}]}""")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"not_valid","field":"body","message":"Write a note within the message limit."}]}""")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"use_conversation","message":"Use the conversation for this customer ticket."}]}""");
        using var scope = Scope(handler);

        BadRequestException pagination = await Assert.ThrowsAsync<BadRequestException>(
            () => scope.Client.Tickets.MessagesAsync(7, new Dictionary<string, object?> { ["page"] = 0 }));
        AuthenticationException unauthorized = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Tickets.AddNoteAsync(8, new Dictionary<string, object?>
            {
                ["email"] = "ada@example.com",
                ["body"] = "Note",
            }));
        PermissionException forbidden = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Tickets.AssignAsync(7, new Dictionary<string, object?> { ["assignee_id"] = 5 }));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Tickets.ChangeStatusAsync(9, new Dictionary<string, object?> { ["state"] = "closed" }));
        UnprocessableEntityException invalid = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.AddNoteAsync(8, new Dictionary<string, object?>
            {
                ["teammate_id"] = 5,
                ["body"] = " ",
            }));
        UnprocessableEntityException customer = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.MessagesAsync(10));

        Assert.Equal(400, pagination.Status);
        Assert.Equal("invalid_parameters", pagination.Code);
        Assert.Equal("Invalid ticket pagination", pagination.Message);
        Assert.Equal(401, unauthorized.Status);
        Assert.Equal("authentication_failed", unauthorized.Code);
        Assert.Equal("Access token is missing in the request", unauthorized.Message);
        Assert.Equal(403, forbidden.Status);
        Assert.Equal("action_forbidden", forbidden.Code);
        Assert.Equal("This API key is read only", forbidden.Message);
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Ticket", missing.Message);
        Assert.Equal(422, invalid.Status);
        Assert.Equal("not_valid", invalid.Code);
        Assert.Equal("Write a note within the message limit.", invalid.Message);
        Assert.Equal(422, customer.Status);
        Assert.Equal("use_conversation", customer.Code);
        Assert.Equal("Use the conversation for this customer ticket.", customer.Message);
        Assert.Equal(6, handler.Requests.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/tickets/7/messages?page=0");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Post, noteUrl, authBody);
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7/assign",
            """{"assignee_id":5}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/9/status",
            """{"state":"closed"}""");
        AssertJsonRequest(handler.Requests[4], HttpMethod.Post, noteUrl, blankBody);
        AssertGet(handler.Requests[5], "https://api.getgist.com/tickets/10/messages");
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Url.Contains("/conversations/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PrivateActivityRetries429OnWritesAndGetTransientFailures()
    {
        const string noteBody = """{"teammate_id":5,"body":"Retry note"}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, """{"status":"error","errors":"Unavailable"}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"messages":[],"pages":{}}""")
            .EnqueueException(() => new TimeoutException("read timeout"))
            .EnqueueResponse(HttpStatusCode.OK, """{"messages":[],"pages":{}}""")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"message\":" + NoteJson + "}")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + AssignedTicketJson + "}")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + ClosedTicketJson + "}");
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        Page messages = await scope.Client.Tickets.MessagesAsync(7);
        Page timeoutMessages = await scope.Client.Tickets.MessagesAsync(6);
        JsonElement? added = await scope.Client.Tickets.AddNoteAsync(7, new Dictionary<string, object?>
        {
            ["teammate_id"] = 5,
            ["body"] = "Retry note",
        });
        JsonElement? assigned = await scope.Client.Tickets.AssignAsync(
            7,
            new Dictionary<string, object?> { ["assignee_id"] = 5 });
        JsonElement? status = await scope.Client.Tickets.ChangeStatusAsync(
            7,
            new Dictionary<string, object?> { ["state"] = "closed" });

        Assert.Empty(messages);
        Assert.Empty(timeoutMessages);
        Assert.Equal(NoteJson, added!.Value.GetRawText());
        Assert.Equal(5, assigned!.Value.GetProperty("teammate_assigned_id").GetInt32());
        Assert.Equal("closed", status!.Value.GetProperty("state").GetString());
        Assert.Equal(10, handler.Requests.Count);
        Assert.Equal(5, hooks.Pauses.Count);
        AssertGet(handler.Requests[0], "https://api.getgist.com/tickets/7/messages");
        AssertGet(handler.Requests[1], "https://api.getgist.com/tickets/7/messages");
        AssertGet(handler.Requests[2], "https://api.getgist.com/tickets/6/messages");
        AssertGet(handler.Requests[3], "https://api.getgist.com/tickets/6/messages");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            "https://api.getgist.com/tickets/7/messages",
            noteBody);
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Post,
            "https://api.getgist.com/tickets/7/messages",
            noteBody);
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7/assign",
            """{"assignee_id":5}""");
        AssertJsonRequest(
            handler.Requests[7],
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7/assign",
            """{"assignee_id":5}""");
        AssertJsonRequest(
            handler.Requests[8],
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7/status",
            """{"state":"closed"}""");
        AssertJsonRequest(
            handler.Requests[9],
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7/status",
            """{"state":"closed"}""");
        Assert.DoesNotContain(
            handler.Requests,
            item => item.Url.Contains("/conversations/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PrivateActivityWritesAreNotRetriedAfterLostResponseOr503()
    {
        Func<GistClient, Task>[] calls =
        [
            client => client.Tickets.AddNoteAsync(7, new Dictionary<string, object?>
            {
                ["teammate_id"] = 5,
                ["body"] = "Lost",
            }),
            client => client.Tickets.AssignAsync(8, new Dictionary<string, object?> { ["assignee_id"] = 5 }),
            client => client.Tickets.ChangeStatusAsync(9, new Dictionary<string, object?> { ["state"] = "closed" }),
        ];
        HttpMethod[] methods = [HttpMethod.Post, HttpMethod.Patch, HttpMethod.Patch];
        string[] urls =
        [
            "https://api.getgist.com/tickets/7/messages",
            "https://api.getgist.com/tickets/8/assign",
            "https://api.getgist.com/tickets/9/status",
        ];
        string[] bodies =
        [
            """{"teammate_id":5,"body":"Lost"}""",
            """{"assignee_id":5}""",
            """{"state":"closed"}""",
        ];

        for (int index = 0; index < calls.Length; index++)
        {
            var lostHandler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
            var lostHooks = new TestHooks();
            using var lostScope = Scope(lostHandler, new GistClientOptions { MaxRetries = 2 }, lostHooks);

            ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
                () => calls[index](lostScope.Client));

            Assert.IsType<TimeoutException>(error.InnerException);
            RecordedRequest lostRequest = Assert.Single(lostHandler.Requests);
            AssertJsonRequest(lostRequest, methods[index], urls[index], bodies[index]);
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
            RecordedRequest unavailableRequest = Assert.Single(unavailableHandler.Requests);
            AssertJsonRequest(unavailableRequest, methods[index], urls[index], bodies[index]);
            Assert.Empty(unavailableHooks.Pauses);
        }
    }

    [Fact]
    public async Task PrivateActivityHonorsPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;

        Task[] calls =
        [
            scope.Client.Tickets.MessagesAsync(7, cancellationToken: token),
            scope.Client.Tickets.AddNoteAsync(
                7,
                new Dictionary<string, object?> { ["body"] = "Canceled" },
                token),
            scope.Client.Tickets.AssignAsync(
                7,
                new Dictionary<string, object?> { ["assignee_id"] = 5 },
                token),
            scope.Client.Tickets.ChangeStatusAsync(
                7,
                new Dictionary<string, object?> { ["state"] = "closed" },
                token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task PrivateActivityPropagatesCancellationDuringIoWithoutRetry()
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
            scope.Client.Tickets.MessagesAsync(7, cancellationToken: token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Tickets.AddNoteAsync(
                7,
                new Dictionary<string, object?> { ["body"] = "Canceled" },
                token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Tickets.AssignAsync(
                7,
                new Dictionary<string, object?> { ["assignee_id"] = 5 },
                token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Tickets.ChangeStatusAsync(
                7,
                new Dictionary<string, object?> { ["state"] = "closed" },
                token));
    }
}
