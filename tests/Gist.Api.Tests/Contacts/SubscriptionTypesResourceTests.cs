using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Contacts;

public sealed class SubscriptionTypesResourceTests
{
    private const string SubscribedBody = """{"id":77,"email":"a@x.com","subscribed_status":true}""";
    private const string UnsubscribedBody = """{"id":77,"email":"a@x.com","subscribed_status":false}""";

    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient()
        => TestClientFactory.Create();

    [Fact]
    [Trait("Case", "RES-272")]
    [Trait("Operation", "subscription_types.list")]
    public async Task SubscriptionTypesListReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"subscription_types":[{"id":1,"name":"Newsletter"}],"pages":{}}""");

        Page page = await client.SubscriptionTypes.ListAsync();

        Assert.Single(page);
        Assert.Equal("""{"id":1,"name":"Newsletter"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/subscription_types", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-273")]
    [Trait("Operation", "subscription_types.find")]
    public async Task SubscriptionTypesFindFetchesByIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"subscription_type":{"id":5,"name":"Newsletter"}}""");

        JsonElement? result = await client.SubscriptionTypes.FindAsync(5);

        Assert.Equal("""{"id":5,"name":"Newsletter"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/subscription_types/5", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-274")]
    [Trait("Operation", "subscription_types.subscribe")]
    public async Task SubscriptionTypesSubscribePostsSubscribedStatusTrueAndReturnsWholeBody()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, SubscribedBody);

        JsonElement? result = await client.SubscriptionTypes.SubscribeAsync(
            5,
            new Dictionary<string, object?> { ["email"] = "a@x.com" });

        Assert.Equal(SubscribedBody, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/subscription_types/5", request.OriginalString);
        Assert.Equal("""{"email":"a@x.com","subscribed_status":true}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-275")]
    [Trait("Operation", "subscription_types.subscribe")]
    public async Task SubscriptionTypesSubscribeSendsSameBodyForKeywordAndMapAttributes()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, SubscribedBody);
        handler.EnqueueResponse(HttpStatusCode.OK, SubscribedBody);

        JsonElement? first = await client.SubscriptionTypes.SubscribeAsync(
            5,
            new Dictionary<string, object?> { ["email"] = "a@x.com" });
        JsonElement? second = await client.SubscriptionTypes.SubscribeAsync(
            5,
            new Dictionary<string, object?> { ["email"] = "a@x.com" });

        Assert.Equal(SubscribedBody, first!.Value.GetRawText());
        Assert.Equal(SubscribedBody, second!.Value.GetRawText());
        Assert.Equal(2, handler.RequestCount);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.getgist.com/subscription_types/5", request.OriginalString);
            Assert.Equal("""{"email":"a@x.com","subscribed_status":true}""", request.BodyText);
        });
    }

    [Fact]
    [Trait("Case", "RES-276")]
    [Trait("Operation", "subscription_types.subscribe")]
    public async Task SubscriptionTypesSubscribeForcesSubscribedStatusTrueOverCallerFalse()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, SubscribedBody);

        JsonElement? result = await client.SubscriptionTypes.SubscribeAsync(
            5,
            new Dictionary<string, object?> { ["email"] = "a@x.com", ["subscribed_status"] = false });

        Assert.Equal(SubscribedBody, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("""{"email":"a@x.com","subscribed_status":true}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-277")]
    [Trait("Operation", "subscription_types.unsubscribe")]
    public async Task SubscriptionTypesUnsubscribePostsSubscribedStatusFalseAndReturnsWholeBody()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, UnsubscribedBody);

        JsonElement? result = await client.SubscriptionTypes.UnsubscribeAsync(
            5,
            new Dictionary<string, object?> { ["email"] = "a@x.com" });

        Assert.Equal(UnsubscribedBody, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/subscription_types/5", request.OriginalString);
        Assert.Equal("""{"email":"a@x.com","subscribed_status":false}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-278")]
    [Trait("Operation", "subscription_types.unsubscribe")]
    public async Task SubscriptionTypesUnsubscribeForcesSubscribedStatusFalseOverCallerTrue()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, UnsubscribedBody);

        JsonElement? result = await client.SubscriptionTypes.UnsubscribeAsync(
            5,
            new Dictionary<string, object?> { ["email"] = "a@x.com", ["subscribed_status"] = true });

        Assert.Equal(UnsubscribedBody, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("""{"email":"a@x.com","subscribed_status":false}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-279")]
    [Trait("Operation", "subscription_types.find")]
    [Trait("Operation", "subscription_types.subscribe")]
    [Trait("Operation", "subscription_types.unsubscribe")]
    public async Task SubscriptionTypesIdValidationRejectsNullAndBlankIds()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        var attributes = new Dictionary<string, object?> { ["email"] = "a@x.com" };

        ArgumentException findNull = await Assert.ThrowsAsync<ArgumentException>(
            () => client.SubscriptionTypes.FindAsync(null!));
        ArgumentException findBlank = await Assert.ThrowsAsync<ArgumentException>(
            () => client.SubscriptionTypes.FindAsync(" "));
        ArgumentException subscribeNull = await Assert.ThrowsAsync<ArgumentException>(
            () => client.SubscriptionTypes.SubscribeAsync(null!, attributes));
        ArgumentException unsubscribeNull = await Assert.ThrowsAsync<ArgumentException>(
            () => client.SubscriptionTypes.UnsubscribeAsync(null!, attributes));

        Assert.Equal("id is required", findNull.Message);
        Assert.Equal("id is required", findBlank.Message);
        Assert.Equal("id is required", subscribeNull.Message);
        Assert.Equal("id is required", unsubscribeNull.Message);
        Assert.Equal(0, handler.RequestCount);
    }
}
