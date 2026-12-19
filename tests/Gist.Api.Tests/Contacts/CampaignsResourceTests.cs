using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Contacts;

public sealed class CampaignsResourceTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient()
        => TestClientFactory.Create();

    [Fact]
    [Trait("Case", "RES-027")]
    [Trait("Operation", "campaigns.list")]
    public async Task CampaignsListPassesListParamsAndReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"campaigns":[{"id":1,"name":"Launch"}],"pages":{}}""");

        Page page = await client.Campaigns.ListAsync(new Dictionary<string, object?> { ["page"] = 2 });

        Assert.Single(page);
        Assert.Equal("""{"id":1,"name":"Launch"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/campaigns?page=2", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-028")]
    [Trait("Operation", "campaigns.find")]
    public async Task CampaignsFindFetchesByIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"campaign":{"id":9,"name":"Launch"}}""");

        JsonElement? campaign = await client.Campaigns.FindAsync(9);

        Assert.Equal("""{"id":9,"name":"Launch"}""", campaign!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/campaigns/9", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-029")]
    [Trait("Operation", "campaigns.subscribe")]
    public async Task CampaignsSubscribePostsAttributesWithCampaignIdAndReturnsWholeBody()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"id":39,"email":"a@x.com"}""");

        JsonElement? result = await client.Campaigns.SubscribeAsync(
            39,
            new Dictionary<string, object?> { ["email"] = "a@x.com" });

        Assert.Equal("""{"id":39,"email":"a@x.com"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/campaigns", request.OriginalString);
        Assert.Equal("""{"email":"a@x.com","id":39}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-030")]
    [Trait("Operation", "campaigns.subscribe")]
    public async Task CampaignsSubscribeForcesIdArgumentOverCallerSuppliedId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"id":39,"email":"a@x.com"}""");

        JsonElement? result = await client.Campaigns.SubscribeAsync(
            39,
            new Dictionary<string, object?> { ["email"] = "a@x.com", ["id"] = 999 });

        Assert.Equal("""{"id":39,"email":"a@x.com"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("""{"email":"a@x.com","id":39}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-031")]
    [Trait("Operation", "campaigns.unsubscribe")]
    public async Task CampaignsUnsubscribePostsCampaignIdAndUnsubscribedTrue()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"id":3,"email":"a@example.com","unsubscribed":true}""");

        JsonElement? result = await client.Campaigns.UnsubscribeAsync(
            3,
            new Dictionary<string, object?> { ["email"] = "a@example.com" });

        Assert.Equal(
            """{"id":3,"email":"a@example.com","unsubscribed":true}""",
            result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/campaigns", request.OriginalString);
        Assert.Equal(
            """{"email":"a@example.com","id":3,"unsubscribed":true}""",
            request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-032")]
    [Trait("Operation", "campaigns.unsubscribe")]
    public async Task CampaignsUnsubscribeForcesIdAndUnsubscribedOverCallerValues()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"id":3}""");

        JsonElement? result = await client.Campaigns.UnsubscribeAsync(
            3,
            new Dictionary<string, object?>
            {
                ["email"] = "a@example.com",
                ["id"] = 999,
                ["unsubscribed"] = false,
            });

        Assert.Equal("""{"id":3}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(
            """{"email":"a@example.com","id":3,"unsubscribed":true}""",
            request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-033")]
    [Trait("Operation", "campaigns.find")]
    [Trait("Operation", "campaigns.subscribe")]
    [Trait("Operation", "campaigns.unsubscribe")]
    public async Task CampaignsIdValidationRejectsNullAndBlankIds()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        var attributes = new Dictionary<string, object?> { ["email"] = "a@x.com" };

        ArgumentException[] errors =
        [
            await Assert.ThrowsAsync<ArgumentException>(() => client.Campaigns.FindAsync(null!)),
            await Assert.ThrowsAsync<ArgumentException>(() => client.Campaigns.FindAsync(" ")),
            await Assert.ThrowsAsync<ArgumentException>(() => client.Campaigns.SubscribeAsync(null!, attributes)),
            await Assert.ThrowsAsync<ArgumentException>(() => client.Campaigns.UnsubscribeAsync(null!, attributes)),
            await Assert.ThrowsAsync<ArgumentException>(() => client.Campaigns.UnsubscribeAsync(" ", attributes)),
        ];

        Assert.All(errors, error => Assert.Equal("id is required", error.Message));
        Assert.Equal(0, handler.RequestCount);
    }
}
