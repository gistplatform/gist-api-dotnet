using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class EnvelopeAndSuccessErrorTests
{
    private const string SharedErrorsFixture = """{"errors":["Something went wrong. Please try again later."]}""";

    private static TestClientScope Scope(MockHttpHandler handler, int maxRetries = 2)
        => new(handler, new GistClientOptions { MaxRetries = maxRetries }, new TestHooks().Build());

    private static Dictionary<string, object?> ContactAttributes()
        => new() { ["email"] = "a@example.com" };

    [Fact]
    [Trait("Case", "CORE-023")]
    public async Task ContactsCreateRaisesOnHttp200ErrorsBodyWithFirstMessage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.PostAsync("/contacts", ContactAttributes(), envelope: "contact"));

        Assert.Equal(200, error.Status);
        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Empty(error.Errors);
        Assert.Equal(SharedErrorsFixture, error.Body);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-024")]
    public async Task ContactsBatchCreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);
        using var scope = Scope(handler);
        var body = new Dictionary<string, object?>
        {
            ["contacts"] = new[] { new Dictionary<string, object?> { ["email"] = "a@example.com" } },
        };

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.PostAsync("/contacts/batch", body, expect: "batch_id"));

        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-025")]
    public async Task ConversationsTagRaisesGenericMessageForBareNumberErrors()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":[422]}""");
        using var scope = Scope(handler);
        var body = new Dictionary<string, object?> { ["tags"] = "a,b", ["message_id"] = 1 };

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.PostAsync("/conversations/7/tags", body, envelope: "conversation"));

        Assert.Equal("The API returned errors with HTTP 200", error.Message);
        Assert.Empty(error.Errors);
    }

    [Fact]
    [Trait("Case", "CORE-026")]
    public async Task Http200StructuredErrorsKeepObjectEntriesAndExtractFirstCodeAndMessage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"errors":[{"code":"invalid","message":"Name is invalid"}]}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.PostAsync("/conversations", new Dictionary<string, object?> { ["body"] = "hi" }, envelope: "conversation"));

        Assert.Equal("Name is invalid", error.Message);
        Assert.Equal("invalid", error.Code);
        Assert.Equal(
            """{"code":"invalid","message":"Name is invalid"}""",
            Assert.Single(error.Errors).GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-027")]
    public async Task PresentEnvelopeWinsOverErrorsKeyOnHttp200()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"contact":{"id":5},"errors":["ignored"]}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.GetAsync("/contacts/5", envelope: "contact");

        Assert.Equal("""{"id":5}""", result!.Value.GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-028")]
    public async Task EmptyErrorsListDoesNotRaiseOnHttp200()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":[]}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.GetAsync("/contacts/5", envelope: "contact");

        Assert.Equal("""{"errors":[]}""", result!.Value.GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-029")]
    public async Task MethodsWithoutExpectedKeyLeaveErrorsAloneBatchStatus()
    {
        const string body = """{"status":"completed","errors":[{"email":"bad","message":"Invalid email"}]}""";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, body);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.GetAsync("/contacts/batch/b1", envelope: null, expect: null);

        Assert.Equal(body, result!.Value.GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-030")]
    public async Task SubscribeCallsLeaveErrorsAlone()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);
        var body = new Dictionary<string, object?> { ["id"] = 3, ["email"] = "a@example.com" };

        JsonElement? result = await scope.Client.PostAsync("/campaigns", body, envelope: null, expect: null);

        Assert.Equal("""{"errors":["x"]}""", result!.Value.GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-033")]
    public async Task Http200ErrorsAreNotRetriedEvenOnGet()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);
        using var scope = Scope(handler);

        await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.GetAsync("/contacts/5", envelope: "contact"));

        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-034")]
    public async Task PatchAndDeleteHelpersRaiseOnHttp200Errors()
    {
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture)
            .EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);
        using var scope = Scope(handler);

        await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.PatchAsync(
                "/conversations/7",
                new Dictionary<string, object?> { ["state"] = "closed" },
                envelope: "conversation"));
        await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.DeleteAsync("/tags/3", envelope: "tag"));

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-035")]
    public async Task TopLevelStringErrorsValueRaisesWithThatStringAsMessage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":"Invalid email"}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.GetAsync("/contacts/5", envelope: "contact"));

        Assert.Equal("Invalid email", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-036")]
    public async Task NonEmptyErrorsObjectRaisesWithGenericHttp200Message()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"errors":{"email":["is invalid"]}}""");
        using var scope = Scope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.GetAsync("/contacts/5", envelope: "contact"));

        Assert.Equal("The API returned errors with HTTP 200", error.Message);
        Assert.Empty(error.Errors);
    }

    [Fact]
    [Trait("Case", "CORE-037")]
    public async Task NonTriggeringErrorsValuesAreReturnedUnchanged()
    {
        var bodies = new[] { """{"errors":0}""", """{"errors":true}""", """{"errors":" "}""" };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, bodies[0])
            .EnqueueResponse(HttpStatusCode.OK, bodies[1])
            .EnqueueResponse(HttpStatusCode.OK, bodies[2]);
        using var scope = Scope(handler);

        foreach (string body in bodies)
        {
            JsonElement? result = await scope.Client.GetAsync("/contacts/5", envelope: "contact");
            Assert.Equal(body, result!.Value.GetRawText());
        }
    }

    [Fact]
    [Trait("Case", "CORE-038")]
    public async Task NonObjectHttp200BodiesAreReturnedUnchanged()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, "[1]");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.GetAsync("/contacts/5", envelope: "contact");

        Assert.Equal("[1]", result!.Value.GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-039")]
    public async Task Http200ErrorsAreNotRetriedOnPost()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);
        using var scope = Scope(handler);

        await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.PostAsync("/contacts", ContactAttributes(), envelope: "contact"));

        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-040")]
    public async Task Http200ErrorsErrorIsAnApiException()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);
        using var scope = Scope(handler);

        ApiException error = await Assert.ThrowsAnyAsync<ApiException>(
            () => scope.Client.GetAsync("/contacts/5", envelope: "contact"));

        Assert.IsAssignableFrom<ApiException>(error);
    }
}
