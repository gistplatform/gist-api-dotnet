using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Tickets;

public sealed class TicketLifecycleTests
{
    private const string TicketJson =
        """{"id":7,"number":42,"kind":"internal","title":"Refund escalation","description":null,"ticket_type":{"id":9,"name":"Refund request","icon":"refund"},"ticket_state":{"id":3,"category":"submitted","team_label":"New","customer_label":"Received"},"fields":[],"contact":null,"company_id":null,"team_assigned_id":null,"teammate_assigned_id":null,"open":true,"state":"open","snoozed_until":null,"conversation_id":null,"linked_conversation_id":42,"shared":false,"created_by":{"id":5,"name":"Ada"},"created_at":1735000000,"updated_at":1735000100,"state_changed_at":1735000000,"first_resolved_at":null,"last_resolved_at":null,"url":"https://api.getgist.com/tickets/7"}""";

    private static readonly string UnlinkedTicketJson = TicketJson.Replace(
        "\"linked_conversation_id\":42",
        "\"linked_conversation_id\":null",
        StringComparison.Ordinal);

    private static readonly string SharedTicketJson = TicketJson.Replace(
        "\"shared\":false",
        "\"shared\":true",
        StringComparison.Ordinal);

    private static readonly string UnlinkedTicket8Json = UnlinkedTicketJson
        .Replace("\"id\":7", "\"id\":8", StringComparison.Ordinal)
        .Replace("/tickets/7\"", "/tickets/8\"", StringComparison.Ordinal);

    private static readonly string SharedTicket8Json = SharedTicketJson
        .Replace("\"id\":7", "\"id\":8", StringComparison.Ordinal)
        .Replace("/tickets/7\"", "/tickets/8\"", StringComparison.Ordinal);

    private static readonly string DeletedTicketJson = TicketJson.Replace(
        "\"title\":\"Refund escalation\"",
        "\"title\":\"Deleted ticket\"",
        StringComparison.Ordinal);

    private static readonly string SharedTicket9Json = SharedTicketJson
        .Replace("\"id\":7", "\"id\":9", StringComparison.Ordinal)
        .Replace("/tickets/7\"", "/tickets/9\"", StringComparison.Ordinal);

    private static readonly string DeletedTicket10Json = DeletedTicketJson
        .Replace("\"id\":7", "\"id\":10", StringComparison.Ordinal)
        .Replace("/tickets/7\"", "/tickets/10\"", StringComparison.Ordinal);

    private static TestClientScope Scope(
        MockHttpHandler handler,
        GistClientOptions? options = null,
        TestHooks? hooks = null)
        => new(handler, options ?? new GistClientOptions(), (hooks ?? new TestHooks()).Build());

    private static void AssertJsonRequest(RecordedRequest request, HttpMethod method, string url, string body)
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal(body, request.BodyText);
    }

    private static void AssertBodylessRequest(RecordedRequest request, HttpMethod method, string url)
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
        Assert.Empty(request.Body);
    }

    [Fact]
    [Trait("Operation", "tickets.link")]
    [Trait("Case", "RES-355")]
    public async Task LinkLinksConversationWithOptionalActorAndUnwrapsTicketEnvelope()
    {
        const string url = "https://api.getgist.com/tickets/7/link";
        var attributes = new Dictionary<string, object?>
        {
            ["conversation_id"] = 42,
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + TicketJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.LinkAsync(7, attributes);

        Assert.Equal(TicketJson, result!.Value.GetRawText());
        Assert.Equal(42, result.Value.GetProperty("linked_conversation_id").GetInt32());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"conversation_id":42,"from":{"type":"bot"}}""");
        Assert.Equal(2, attributes.Count);
        Assert.Equal(42, attributes["conversation_id"]);
        Assert.Equal("bot", ((Dictionary<string, object?>)attributes["from"]!)["type"]);
    }

    [Fact]
    [Trait("Operation", "tickets.link")]
    [Trait("Case", "RES-356")]
    public async Task LinkRejectsConversationWithDifferentContact()
    {
        const string url = "https://api.getgist.com/tickets/7/link";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.UnprocessableEntity,
            """{"errors":[{"code":"other_contact","message":"Choose a conversation with the same contact."}]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.LinkAsync(7, new Dictionary<string, object?> { ["conversation_id"] = 43 }));

        Assert.Equal(422, error.Status);
        Assert.Equal("other_contact", error.Code);
        Assert.Equal("Choose a conversation with the same contact.", error.Message);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"conversation_id":43}""");
    }

    [Fact]
    [Trait("Operation", "tickets.unlink")]
    [Trait("Case", "RES-357")]
    public async Task UnlinkSendsConversationIdAndOptionalActorInDeleteJsonBodyAndUnwrapsTicketEnvelope()
    {
        const string url = "https://api.getgist.com/tickets/7/link";
        var attributes = new Dictionary<string, object?>
        {
            ["conversation_id"] = 42,
            ["teammate_id"] = 5,
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + UnlinkedTicketJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.UnlinkAsync(7, attributes);

        Assert.Equal(UnlinkedTicketJson, result!.Value.GetRawText());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("linked_conversation_id").ValueKind);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            url,
            """{"conversation_id":42,"teammate_id":5}""");
        Assert.Equal(2, attributes.Count);
        Assert.Equal(42, attributes["conversation_id"]);
        Assert.Equal(5, attributes["teammate_id"]);
    }

    [Fact]
    [Trait("Operation", "tickets.unlink")]
    [Trait("Case", "RES-358")]
    public async Task UnlinkKeepsConversationIdOutOfQueryAndSurfacesSharedTicketRefusal()
    {
        const string unlinkUrl = "https://api.getgist.com/tickets/8/link";
        const string sharedUrl = "https://api.getgist.com/tickets/9/link";
        var attributes = new Dictionary<string, object?> { ["conversation_id"] = 42 };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + UnlinkedTicket8Json + "}")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"shared","message":"A shared ticket cannot be unlinked or moved."}]}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.UnlinkAsync(8, attributes);
        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.UnlinkAsync(9, attributes));

        Assert.Equal(UnlinkedTicket8Json, result!.Value.GetRawText());
        Assert.Equal(JsonValueKind.Null, result.Value.GetProperty("linked_conversation_id").ValueKind);
        Assert.Equal(422, error.Status);
        Assert.Equal("shared", error.Code);
        Assert.Equal("A shared ticket cannot be unlinked or moved.", error.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Delete, unlinkUrl, """{"conversation_id":42}""");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Delete, sharedUrl, """{"conversation_id":42}""");
        Assert.All(handler.Requests, request => Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal));
        Assert.Single(attributes);
        Assert.Equal(42, attributes["conversation_id"]);
    }

    [Fact]
    [Trait("Operation", "tickets.share")]
    [Trait("Case", "RES-359")]
    public async Task ShareSharesTicketWithOptionalActorAndUnwrapsTicketEnvelope()
    {
        const string url = "https://api.getgist.com/tickets/7/share";
        var attributes = new Dictionary<string, object?>
        {
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + SharedTicketJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.ShareAsync(7, attributes);

        Assert.Equal(SharedTicketJson, result!.Value.GetRawText());
        Assert.True(result.Value.GetProperty("shared").GetBoolean());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"from":{"type":"bot"}}""");
        Assert.Single(attributes);
        Assert.Equal("bot", ((Dictionary<string, object?>)attributes["from"]!)["type"]);
    }

    [Fact]
    [Trait("Operation", "tickets.share")]
    [Trait("Case", "RES-360")]
    public async Task ShareAllowsOmittedActorAttrsAndSurfacesAlreadySharedRefusal()
    {
        const string url = "https://api.getgist.com/tickets/8/share";
        const string refusedUrl = "https://api.getgist.com/tickets/7/share";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + SharedTicket8Json + "}")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"already_shared","message":"This conversation already shares a ticket."}]}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.ShareAsync(8);
        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.ShareAsync(7));

        Assert.Equal(SharedTicket8Json, result!.Value.GetRawText());
        Assert.True(result.Value.GetProperty("shared").GetBoolean());
        Assert.Equal(422, error.Status);
        Assert.Equal("already_shared", error.Code);
        Assert.Equal("This conversation already shares a ticket.", error.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, url, "{}");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Post, refusedUrl, "{}");
    }

    [Fact]
    [Trait("Operation", "tickets.delete")]
    [Trait("Case", "RES-361")]
    public async Task DeleteSendsNoBodyAndReturnsDeletedTicket()
    {
        const string url = "https://api.getgist.com/tickets/7";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + DeletedTicketJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.DeleteAsync(7);

        Assert.Equal(DeletedTicketJson, result!.Value.GetRawText());
        Assert.Equal(7, result.Value.GetProperty("id").GetInt32());
        AssertBodylessRequest(Assert.Single(handler.Requests), HttpMethod.Delete, url);
    }

    [Fact]
    [Trait("Operation", "tickets.delete")]
    [Trait("Case", "RES-362")]
    public async Task DeleteAcceptsActorBodyAndNeverReplaysDeleteAfterLostResponse()
    {
        const string url = "https://api.getgist.com/tickets/7";
        var attributes = new Dictionary<string, object?>
        {
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + DeletedTicketJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.DeleteAsync(7, attributes);

        Assert.Equal(DeletedTicketJson, result!.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            url,
            """{"from":{"type":"bot"}}""");
        Assert.Single(attributes);
        Assert.Equal("bot", ((Dictionary<string, object?>)attributes["from"]!)["type"]);

        var lostHandler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
        var lostHooks = new TestHooks();
        using var lostScope = Scope(lostHandler, new GistClientOptions { MaxRetries = 2 }, lostHooks);
        ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(
            () => lostScope.Client.Tickets.DeleteAsync(8));

        Assert.IsType<TimeoutException>(error.InnerException);
        AssertBodylessRequest(Assert.Single(lostHandler.Requests), HttpMethod.Delete, "https://api.getgist.com/tickets/8");
        Assert.Empty(lostHooks.Pauses);
    }

    [Fact]
    public async Task LifecycleRejectsInvalidTicketIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var conversation = new Dictionary<string, object?> { ["conversation_id"] = 42 };

        foreach (object? id in required)
        {
            ArgumentException link = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.LinkAsync(id, conversation));
            Assert.Equal("ticket_id is required", link.Message);
            ArgumentException unlink = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.UnlinkAsync(id, conversation));
            Assert.Equal("ticket_id is required", unlink.Message);
            ArgumentException share = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.ShareAsync(id));
            Assert.Equal("ticket_id is required", share.Message);
            ArgumentException delete = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.DeleteAsync(id));
            Assert.Equal("id is required", delete.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException link = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.LinkAsync(id, conversation));
            Assert.Equal("ticket_id is invalid", link.Message);
            ArgumentException unlink = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.UnlinkAsync(id, conversation));
            Assert.Equal("ticket_id is invalid", unlink.Message);
            ArgumentException share = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.ShareAsync(id));
            Assert.Equal("ticket_id is invalid", share.Message);
            ArgumentException delete = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.DeleteAsync(id));
            Assert.Equal("id is invalid", delete.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task LifecycleMapsValidationAuthPermissionUnavailableAndCustomerRefusals()
    {
        const string unlinkUrl = "https://api.getgist.com/tickets/7/link";
        const string linkUrl = "https://api.getgist.com/tickets/8/link";
        const string shareUrl = "https://api.getgist.com/tickets/9/share";
        const string deleteUrl = "https://api.getgist.com/tickets/10";
        const string customerUrl = "https://api.getgist.com/tickets/11/link";
        const string planUrl = "https://api.getgist.com/tickets/12/share";
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.BadRequest,
                """{"errors":[{"code":"invalid_parameters","message":"Provide conversation_id in the JSON body."}]}""")
            .EnqueueResponse(
                HttpStatusCode.Unauthorized,
                """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Forbidden,
                """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""")
            .EnqueueResponse(
                HttpStatusCode.NotFound,
                """{"errors":[{"code":"not_found","field":"id","value":"10","message":"Couldn't find Ticket"}]}""")
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"use_conversation","message":"Use the conversation for this customer ticket."}]}""")
            .EnqueueResponse(
                HttpStatusCode.Forbidden,
                """{"errors":[{"code":"plan_required","message":"Sharing requires a paid plan."}]}""");
        using var scope = Scope(handler);

        BadRequestException unlink = await Assert.ThrowsAsync<BadRequestException>(
            () => scope.Client.Tickets.UnlinkAsync(7, new Dictionary<string, object?> { ["conversation_id"] = 42 }));
        AuthenticationException auth = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.Tickets.LinkAsync(8, new Dictionary<string, object?> { ["conversation_id"] = 42 }));
        PermissionException forbidden = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Tickets.ShareAsync(9));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Tickets.DeleteAsync(10));
        UnprocessableEntityException customer = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.LinkAsync(11, new Dictionary<string, object?> { ["conversation_id"] = 43 }));
        PermissionException plan = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Tickets.ShareAsync(12));

        Assert.Equal(400, unlink.Status);
        Assert.Equal("invalid_parameters", unlink.Code);
        Assert.Equal("Provide conversation_id in the JSON body.", unlink.Message);
        Assert.Equal(401, auth.Status);
        Assert.Equal("authentication_failed", auth.Code);
        Assert.Equal("Access token is missing in the request", auth.Message);
        Assert.Equal(403, forbidden.Status);
        Assert.Equal("action_forbidden", forbidden.Code);
        Assert.Equal("This API key is read only", forbidden.Message);
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Ticket", missing.Message);
        Assert.Equal(422, customer.Status);
        Assert.Equal("use_conversation", customer.Code);
        Assert.Equal("Use the conversation for this customer ticket.", customer.Message);
        Assert.Equal(403, plan.Status);
        Assert.Equal("plan_required", plan.Code);
        Assert.Equal("Sharing requires a paid plan.", plan.Message);
        Assert.Equal(6, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Delete, unlinkUrl, """{"conversation_id":42}""");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Post, linkUrl, """{"conversation_id":42}""");
        AssertJsonRequest(handler.Requests[2], HttpMethod.Post, shareUrl, "{}");
        AssertBodylessRequest(handler.Requests[3], HttpMethod.Delete, deleteUrl);
        AssertJsonRequest(handler.Requests[4], HttpMethod.Post, customerUrl, """{"conversation_id":43}""");
        AssertJsonRequest(handler.Requests[5], HttpMethod.Post, planUrl, "{}");
    }

    [Fact]
    public async Task LifecycleRetries429OnAllFourWrites()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + TicketJson + "}")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + UnlinkedTicket8Json + "}")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + SharedTicket9Json + "}")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"ticket\":" + DeletedTicket10Json + "}");
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        JsonElement? linked = await scope.Client.Tickets.LinkAsync(
            7,
            new Dictionary<string, object?> { ["conversation_id"] = 42 });
        JsonElement? unlinked = await scope.Client.Tickets.UnlinkAsync(
            8,
            new Dictionary<string, object?> { ["conversation_id"] = 42 });
        JsonElement? shared = await scope.Client.Tickets.ShareAsync(9);
        JsonElement? deleted = await scope.Client.Tickets.DeleteAsync(10);

        Assert.Equal(TicketJson, linked!.Value.GetRawText());
        Assert.Equal(UnlinkedTicket8Json, unlinked!.Value.GetRawText());
        Assert.Equal(SharedTicket9Json, shared!.Value.GetRawText());
        Assert.Equal(DeletedTicket10Json, deleted!.Value.GetRawText());
        Assert.Equal(8, handler.Requests.Count);
        Assert.Equal(4, hooks.Pauses.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, "https://api.getgist.com/tickets/7/link", """{"conversation_id":42}""");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Post, "https://api.getgist.com/tickets/7/link", """{"conversation_id":42}""");
        AssertJsonRequest(handler.Requests[2], HttpMethod.Delete, "https://api.getgist.com/tickets/8/link", """{"conversation_id":42}""");
        AssertJsonRequest(handler.Requests[3], HttpMethod.Delete, "https://api.getgist.com/tickets/8/link", """{"conversation_id":42}""");
        AssertJsonRequest(handler.Requests[4], HttpMethod.Post, "https://api.getgist.com/tickets/9/share", "{}");
        AssertJsonRequest(handler.Requests[5], HttpMethod.Post, "https://api.getgist.com/tickets/9/share", "{}");
        AssertBodylessRequest(handler.Requests[6], HttpMethod.Delete, "https://api.getgist.com/tickets/10");
        AssertBodylessRequest(handler.Requests[7], HttpMethod.Delete, "https://api.getgist.com/tickets/10");
    }

    [Fact]
    public async Task LifecycleWritesAreNotRetriedAfterLostResponseOr503()
    {
        Func<GistClient, Task>[] calls =
        [
            client => client.Tickets.LinkAsync(7, new Dictionary<string, object?> { ["conversation_id"] = 42 }),
            client => client.Tickets.UnlinkAsync(8, new Dictionary<string, object?> { ["conversation_id"] = 42 }),
            client => client.Tickets.ShareAsync(9),
            client => client.Tickets.DeleteAsync(10),
        ];
        HttpMethod[] methods = [HttpMethod.Post, HttpMethod.Delete, HttpMethod.Post, HttpMethod.Delete];
        string[] urls =
        [
            "https://api.getgist.com/tickets/7/link",
            "https://api.getgist.com/tickets/8/link",
            "https://api.getgist.com/tickets/9/share",
            "https://api.getgist.com/tickets/10",
        ];
        string?[] bodies =
        [
            """{"conversation_id":42}""",
            """{"conversation_id":42}""",
            "{}",
            null,
        ];

        for (int index = 0; index < calls.Length; index++)
        {
            var lostHandler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
            var lostHooks = new TestHooks();
            using var lostScope = Scope(lostHandler, new GistClientOptions { MaxRetries = 2 }, lostHooks);

            ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => calls[index](lostScope.Client));

            Assert.IsType<TimeoutException>(error.InnerException);
            RecordedRequest lostRequest = Assert.Single(lostHandler.Requests);
            if (bodies[index] is null)
            {
                AssertBodylessRequest(lostRequest, methods[index], urls[index]);
            }
            else
            {
                AssertJsonRequest(lostRequest, methods[index], urls[index], bodies[index]!);
            }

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
            if (bodies[index] is null)
            {
                AssertBodylessRequest(unavailableRequest, methods[index], urls[index]);
            }
            else
            {
                AssertJsonRequest(unavailableRequest, methods[index], urls[index], bodies[index]!);
            }

            Assert.Empty(unavailableHooks.Pauses);
        }
    }

    [Fact]
    public async Task LifecycleHonorsPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;
        var conversation = new Dictionary<string, object?> { ["conversation_id"] = 42 };

        Task[] calls =
        [
            scope.Client.Tickets.LinkAsync(7, conversation, token),
            scope.Client.Tickets.UnlinkAsync(7, conversation, token),
            scope.Client.Tickets.ShareAsync(7, cancellationToken: token),
            scope.Client.Tickets.DeleteAsync(7, cancellationToken: token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task LifecyclePropagatesCancellationDuringIoWithoutRetry()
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

        await AssertCanceledAsync((scope, token) => scope.Client.Tickets.LinkAsync(
            7,
            new Dictionary<string, object?> { ["conversation_id"] = 42 },
            token));
        await AssertCanceledAsync((scope, token) => scope.Client.Tickets.UnlinkAsync(
            7,
            new Dictionary<string, object?> { ["conversation_id"] = 42 },
            token));
        await AssertCanceledAsync((scope, token) => scope.Client.Tickets.ShareAsync(7, cancellationToken: token));
        await AssertCanceledAsync((scope, token) => scope.Client.Tickets.DeleteAsync(7, cancellationToken: token));
    }
}
