using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Contacts;

public sealed class EventsResourceTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient()
        => TestClientFactory.Create();

    [Fact]
    [Trait("Case", "RES-203")]
    [Trait("Operation", "events.list")]
    public async Task EventsListRequestsQueryParamsAndReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"events":[{"id":1,"name":"signup"}],"pages":{}}""");

        Page page = await client.Events.ListAsync(
            new Dictionary<string, object?> { ["event_type"] = "all", ["page"] = 2 });

        Assert.Single(page);
        Assert.Equal("""{"id":1,"name":"signup"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/events?event_type=all&page=2", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-204")]
    [Trait("Operation", "events.list")]
    public async Task EventsListAddsNoDefaultEventType()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"events":[],"pages":{}}""");

        Page page = await client.Events.ListAsync();

        Assert.Empty(page);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/events", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-205")]
    [Trait("Operation", "events.track")]
    public async Task EventsTrackPostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"event":{"id":8,"event_name":"signup"}}""");

        JsonElement? result = await client.Events.TrackAsync(new Dictionary<string, object?>
        {
            ["event_name"] = "signup",
            ["contact_id"] = 5,
        });

        Assert.Equal("""{"id":8,"event_name":"signup"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/events", request.OriginalString);
        Assert.Equal("""{"event_name":"signup","contact_id":5}""", request.BodyText);
    }
}
