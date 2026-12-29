using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Tickets;

public sealed class TicketWriteTests
{
    private const string CustomerTicketJson =
        """{"id":7,"number":42,"kind":"customer","title":"Refund","description":"Charged twice","company_id":12,"team_assigned_id":null,"linked_conversation_id":null,"provider_extra":{"kept":true}}""";

    private const string InternalTicketJson =
        """{"id":8,"number":43,"kind":"internal","title":"Stock","team_assigned_id":6,"teammate_assigned_id":5}""";

    private const string NullTeamTicketJson =
        """{"id":9,"number":44,"kind":"internal","title":"Stock","team_assigned_id":null,"teammate_assigned_id":5}""";

    private const string FollowUpTicketJson =
        """{"id":10,"number":45,"kind":"customer","title":"Follow up","team_assigned_id":null,"teammate_assigned_id":null}""";

    private const string ConvertedTicketJson =
        """{"id":7,"number":42,"kind":"customer","title":"Charged twice","conversation_id":42,"team_assigned_id":null,"teammate_assigned_id":null}""";

    private static TestClientScope Scope(MockHttpHandler handler, TestHooks? hooks = null)
        => new(handler, new GistClientOptions(), (hooks ?? new TestHooks()).Build());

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
    [Trait("Operation", "tickets.create")]
    [Trait("Case", "RES-341")]
    public async Task CreatePostsCustomerTicketWithContactMessageActorAndFieldsAndUnwraps201Ticket()
    {
        var fields = new Dictionary<string, object?> { ["14"] = "Size", ["15"] = true };
        var contact = new Dictionary<string, object?> { ["email"] = "ada@example.com" };
        var message = new Dictionary<string, object?>
        {
            ["body"] = "I was charged twice",
            ["from"] = new Dictionary<string, object?> { ["type"] = "contact" },
        };
        var attributes = new Dictionary<string, object?>
        {
            ["ticket_type_id"] = 9,
            ["ticket_state_id"] = 3,
            ["company_id"] = 12,
            ["title"] = "Refund",
            ["description"] = "Charged twice",
            ["fields"] = fields,
            ["skip_notifications"] = false,
            ["contact"] = contact,
            ["message"] = message,
            ["teammate_id"] = 5,
        };
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"ticket\":" + CustomerTicketJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.CreateAsync(attributes);

        Assert.Equal(CustomerTicketJson, result!.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/tickets",
            """{"ticket_type_id":9,"ticket_state_id":3,"company_id":12,"title":"Refund","description":"Charged twice","fields":{"14":"Size","15":true},"skip_notifications":false,"contact":{"email":"ada@example.com"},"message":{"body":"I was charged twice","from":{"type":"contact"}},"teammate_id":5}""");
        Assert.Equal(2, fields.Count);
        Assert.Equal("Size", fields["14"]);
        Assert.Equal(true, fields["15"]);
        Assert.Equal("ada@example.com", contact["email"]);
        Assert.Equal("I was charged twice", message["body"]);
        Assert.Equal("contact", ((Dictionary<string, object?>)message["from"]!)["type"]);
        Assert.Equal(5, attributes["teammate_id"]);
    }

    [Fact]
    [Trait("Operation", "tickets.create")]
    [Trait("Case", "RES-342")]
    public async Task CreatePreservesOmittedTeamExplicitNullTeamAndCustomerTeammateMessageShapes()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Created, "{\"ticket\":" + InternalTicketJson + "}")
            .EnqueueResponse(HttpStatusCode.Created, "{\"ticket\":" + NullTeamTicketJson + "}")
            .EnqueueResponse(HttpStatusCode.Created, "{\"ticket\":" + FollowUpTicketJson + "}");
        using var scope = Scope(handler);

        JsonElement? first = await scope.Client.Tickets.CreateAsync(new Dictionary<string, object?>
        {
            ["ticket_type_id"] = 10,
            ["title"] = "Stock",
            ["contact"] = new Dictionary<string, object?> { ["id"] = 42 },
            ["conversation_id"] = 77,
            ["teammate_assigned_id"] = 5,
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        });
        JsonElement? second = await scope.Client.Tickets.CreateAsync(new Dictionary<string, object?>
        {
            ["ticket_type_id"] = 10,
            ["title"] = "Stock",
            ["contact"] = new Dictionary<string, object?> { ["id"] = 42 },
            ["conversation_id"] = 77,
            ["team_assigned_id"] = null,
            ["teammate_assigned_id"] = 5,
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        });
        JsonElement? third = await scope.Client.Tickets.CreateAsync(new Dictionary<string, object?>
        {
            ["ticket_type_id"] = 9,
            ["title"] = "Follow up",
            ["contact"] = new Dictionary<string, object?> { ["user_id"] = "buyer-1" },
            ["message"] = new Dictionary<string, object?>
            {
                ["body"] = "We are on it",
                ["from"] = new Dictionary<string, object?>
                {
                    ["type"] = "teammate",
                    ["email"] = "ada@example.com",
                },
            },
            ["email"] = "ada@example.com",
            ["skip_notifications"] = false,
        });

        Assert.Equal(6, first!.Value.GetProperty("team_assigned_id").GetInt32());
        Assert.Equal(JsonValueKind.Null, second!.Value.GetProperty("team_assigned_id").ValueKind);
        Assert.Equal(FollowUpTicketJson, third!.Value.GetRawText());
        Assert.Equal(3, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            "https://api.getgist.com/tickets",
            """{"ticket_type_id":10,"title":"Stock","contact":{"id":42},"conversation_id":77,"teammate_assigned_id":5,"from":{"type":"bot"}}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/tickets",
            """{"ticket_type_id":10,"title":"Stock","contact":{"id":42},"conversation_id":77,"team_assigned_id":null,"teammate_assigned_id":5,"from":{"type":"bot"}}""");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/tickets",
            """{"ticket_type_id":9,"title":"Follow up","contact":{"user_id":"buyer-1"},"message":{"body":"We are on it","from":{"type":"teammate","email":"ada@example.com"}},"email":"ada@example.com","skip_notifications":false}""");
        Assert.DoesNotContain("team_assigned_id", handler.Requests[0].BodyText, StringComparison.Ordinal);
        Assert.Contains("\"team_assigned_id\":null", handler.Requests[1].BodyText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Operation", "conversations.convert_to_ticket")]
    [Trait("Case", "RES-343")]
    public async Task ConvertToTicketPostsConversionAttributesAndUnwraps201Ticket()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"ticket\":" + ConvertedTicketJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Conversations.ConvertToTicketAsync(42, new Dictionary<string, object?>
        {
            ["ticket_type_id"] = 9,
            ["title"] = "Charged twice",
            ["skip_notifications"] = false,
            ["teammate_id"] = 5,
        });

        Assert.Equal(ConvertedTicketJson, result!.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/conversations/42/convert",
            """{"ticket_type_id":9,"title":"Charged twice","skip_notifications":false,"teammate_id":5}""");
    }

    [Fact]
    [Trait("Operation", "conversations.convert_to_ticket")]
    [Trait("Case", "RES-344")]
    public async Task ConvertToTicketRetainsExistingTicketInDuplicate409ErrorWithoutThirdAttempt()
    {
        const string payload = """{"ticket_type_id":9}""";
        string body = "{\"ticket\":" + ConvertedTicketJson + "}";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Created, body)
            .EnqueueResponse(HttpStatusCode.Conflict, body);
        using var scope = Scope(handler);

        JsonElement? first = await scope.Client.Conversations.ConvertToTicketAsync(
            42,
            new Dictionary<string, object?> { ["ticket_type_id"] = 9 });
        ApiException error = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.Conversations.ConvertToTicketAsync(
                42,
                new Dictionary<string, object?> { ["ticket_type_id"] = 9 }));

        Assert.Equal(ConvertedTicketJson, first!.Value.GetRawText());
        Assert.IsType<ApiException>(error);
        Assert.Equal(409, error.Status);
        Assert.Equal("HTTP 409", error.Message);
        Assert.Equal(body, error.Body);
        using JsonDocument conflict = JsonDocument.Parse(error.Body!);
        Assert.Equal(ConvertedTicketJson, conflict.RootElement.GetProperty("ticket").GetRawText());
        Assert.Empty(error.Errors);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(2, handler.RequestCount);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/42/convert",
            payload);
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/42/convert",
            payload);
    }

    [Fact]
    [Trait("Operation", "tickets.update")]
    [Trait("Case", "RES-345")]
    public async Task UpdatePatchesTicketAttributesAndUnwrapsTicketEnvelope()
    {
        const string updatedJson =
            """{"id":7,"title":"Recount","description":null,"company_id":12,"ticket_state_id":3,"ticket_type_id":9}""";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + updatedJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.UpdateAsync(7, new Dictionary<string, object?>
        {
            ["title"] = "Recount",
            ["description"] = null,
            ["company_id"] = 12,
            ["ticket_state_id"] = 3,
            ["ticket_type_id"] = 9,
            ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
        });

        Assert.Equal(updatedJson, result!.Value.GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7",
            """{"title":"Recount","description":null,"company_id":12,"ticket_state_id":3,"ticket_type_id":9,"from":{"type":"bot"}}""");
    }

    [Fact]
    [Trait("Operation", "tickets.update")]
    [Trait("Case", "RES-346")]
    public async Task UpdatePreservesFalseSkipNotificationsAndCustomFieldsWithoutOverrideKeys()
    {
        var fields = new Dictionary<string, object?>
        {
            ["14"] = "Billing",
            ["15"] = null,
            ["16"] = 3,
            ["17"] = false,
        };
        const string updatedJson = """{"id":7,"title":"Recount"}""";
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            "{\"ticket\":" + updatedJson + "}");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.Tickets.UpdateAsync(7, new Dictionary<string, object?>
        {
            ["title"] = "Recount",
            ["fields"] = fields,
            ["skip_notifications"] = false,
            ["from"] = new Dictionary<string, object?>
            {
                ["type"] = "teammate",
                ["teammate_id"] = 5,
            },
        });

        Assert.Equal(updatedJson, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        AssertJsonRequest(
            request,
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7",
            """{"title":"Recount","fields":{"14":"Billing","15":null,"16":3,"17":false},"skip_notifications":false,"from":{"type":"teammate","teammate_id":5}}""");
        Assert.Equal(4, fields.Count);
        Assert.Equal("Billing", fields["14"]);
        Assert.Null(fields["15"]);
        Assert.Equal(3, fields["16"]);
        Assert.Equal(false, fields["17"]);
        Assert.DoesNotContain("\"contact\"", request.BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("\"message\"", request.BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("\"team_assigned_id\"", request.BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("\"teammate_assigned_id\"", request.BodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("\"conversation_id\"", request.BodyText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateAndConvertRejectInvalidIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];

        foreach (object? id in required)
        {
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.UpdateAsync(
                    id,
                    new Dictionary<string, object?> { ["title"] = "Changed" }));
            Assert.Equal("id is required", update.Message);
            ArgumentException convert = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Conversations.ConvertToTicketAsync(
                    id,
                    new Dictionary<string, object?> { ["ticket_type_id"] = 9 }));
            Assert.Equal("conversation_id is required", convert.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Tickets.UpdateAsync(
                    id,
                    new Dictionary<string, object?> { ["title"] = "Changed" }));
            Assert.Equal("id is invalid", update.Message);
            ArgumentException convert = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.Conversations.ConvertToTicketAsync(
                    id,
                    new Dictionary<string, object?> { ["ticket_type_id"] = 9 }));
            Assert.Equal("conversation_id is invalid", convert.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task WritesMapValidationAndScopeDenialWithOneRequestEach()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(
                HttpStatusCode.UnprocessableEntity,
                """{"errors":[{"code":"not_valid","field":"title","value":null,"message":"Enter a title."}]}""")
            .EnqueueResponse(
                HttpStatusCode.Forbidden,
                """{"errors":[{"code":"action_forbidden","message":"Forbidden"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Forbidden,
                """{"errors":[{"code":"action_forbidden","message":"Forbidden"}]}""")
            .EnqueueResponse(
                HttpStatusCode.Forbidden,
                """{"errors":[{"code":"action_forbidden","message":"Forbidden"}]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException invalid = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Tickets.CreateAsync(new Dictionary<string, object?>
            {
                ["ticket_type_id"] = 9,
                ["title"] = "",
                ["contact"] = new Dictionary<string, object?> { ["id"] = 42 },
            }));
        PermissionException createDenied = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Tickets.CreateAsync(new Dictionary<string, object?>
            {
                ["ticket_type_id"] = 9,
                ["title"] = "Denied",
                ["contact"] = new Dictionary<string, object?> { ["id"] = 42 },
            }));
        PermissionException updateDenied = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Tickets.UpdateAsync(
                7,
                new Dictionary<string, object?> { ["title"] = "Denied" }));
        PermissionException convertDenied = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.Conversations.ConvertToTicketAsync(
                42,
                new Dictionary<string, object?> { ["ticket_type_id"] = 9 }));

        Assert.Equal(422, invalid.Status);
        Assert.Equal("not_valid", invalid.Code);
        Assert.Equal("Enter a title.", invalid.Message);
        Assert.Single(invalid.Errors);
        Assert.Equal("action_forbidden", createDenied.Code);
        Assert.Equal("Forbidden", createDenied.Message);
        Assert.Equal(403, updateDenied.Status);
        Assert.Equal("action_forbidden", updateDenied.Code);
        Assert.Equal(403, convertDenied.Status);
        Assert.Equal("action_forbidden", convertDenied.Code);
        Assert.Equal(4, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            "https://api.getgist.com/tickets",
            """{"ticket_type_id":9,"title":"","contact":{"id":42}}""");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/tickets",
            """{"ticket_type_id":9,"title":"Denied","contact":{"id":42}}""");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Patch,
            "https://api.getgist.com/tickets/7",
            """{"title":"Denied"}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            "https://api.getgist.com/conversations/42/convert",
            """{"ticket_type_id":9}""");
    }

    [Fact]
    public async Task WritesAreNotRetriedAfterLostResponseOr503()
    {
        Func<GistClient, Task>[] calls =
        [
            client => client.Tickets.CreateAsync(new Dictionary<string, object?>
            {
                ["ticket_type_id"] = 9,
                ["title"] = "Lost",
                ["contact"] = new Dictionary<string, object?> { ["id"] = 42 },
            }),
            client => client.Conversations.ConvertToTicketAsync(
                42,
                new Dictionary<string, object?> { ["ticket_type_id"] = 9 }),
            client => client.Tickets.UpdateAsync(
                7,
                new Dictionary<string, object?> { ["title"] = "Lost" }),
        ];
        HttpMethod[] methods = [HttpMethod.Post, HttpMethod.Post, HttpMethod.Patch];
        string[] urls =
        [
            "https://api.getgist.com/tickets",
            "https://api.getgist.com/conversations/42/convert",
            "https://api.getgist.com/tickets/7",
        ];

        for (int index = 0; index < calls.Length; index++)
        {
            var lostHandler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
            var lostHooks = new TestHooks();
            using var lostScope = new TestClientScope(
                lostHandler,
                new GistClientOptions { MaxRetries = 2 },
                lostHooks.Build());

            ConnectionException error = await Assert.ThrowsAsync<ConnectionException>(() => calls[index](lostScope.Client));

            Assert.IsType<TimeoutException>(error.InnerException);
            RecordedRequest lostRequest = Assert.Single(lostHandler.Requests);
            Assert.Equal(methods[index], lostRequest.Method);
            Assert.Equal(urls[index], lostRequest.Url);
            Assert.Empty(lostHooks.Pauses);

            var unavailableHandler = new MockHttpHandler().EnqueueResponse(
                HttpStatusCode.ServiceUnavailable,
                """{"status":"error","errors":"Unavailable"}""");
            var unavailableHooks = new TestHooks();
            using var unavailableScope = new TestClientScope(
                unavailableHandler,
                new GistClientOptions { MaxRetries = 2 },
                unavailableHooks.Build());

            ServerException unavailable = await Assert.ThrowsAsync<ServerException>(
                () => calls[index](unavailableScope.Client));

            Assert.Equal(503, unavailable.Status);
            Assert.Equal("Unavailable", unavailable.Message);
            RecordedRequest unavailableRequest = Assert.Single(unavailableHandler.Requests);
            Assert.Equal(methods[index], unavailableRequest.Method);
            Assert.Equal(urls[index], unavailableRequest.Url);
            Assert.Empty(unavailableHooks.Pauses);
        }
    }

    [Fact]
    public async Task WritesHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;

        Task[] calls =
        [
            scope.Client.Tickets.CreateAsync(
                new Dictionary<string, object?> { ["ticket_type_id"] = 9, ["title"] = "Canceled" },
                token),
            scope.Client.Conversations.ConvertToTicketAsync(
                42,
                new Dictionary<string, object?> { ["ticket_type_id"] = 9 },
                token),
            scope.Client.Tickets.UpdateAsync(
                7,
                new Dictionary<string, object?> { ["title"] = "Canceled" },
                token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task WritesPropagateCancellationDuringIoWithoutRetry()
    {
        async Task AssertCanceledAsync(Func<TestClientScope, CancellationToken, Task> call)
        {
            var handler = new MockHttpHandler();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            handler.Enqueue(async (request, cancellationToken) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.Created);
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
            scope.Client.Tickets.CreateAsync(
                new Dictionary<string, object?> { ["ticket_type_id"] = 9, ["title"] = "Canceled" },
                token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Conversations.ConvertToTicketAsync(
                42,
                new Dictionary<string, object?> { ["ticket_type_id"] = 9 },
                token));
        await AssertCanceledAsync((scope, token) =>
            scope.Client.Tickets.UpdateAsync(
                7,
                new Dictionary<string, object?> { ["title"] = "Canceled" },
                token));
    }
}
