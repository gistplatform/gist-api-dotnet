using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Contacts;

public sealed class SegmentsResourceTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient()
        => TestClientFactory.Create();

    [Fact]
    [Trait("Case", "RES-257")]
    [Trait("Operation", "segments.list")]
    public async Task SegmentsListPassesListParamsAndReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"segments":[{"id":1,"name":"Active"}],"pages":{}}""");

        Page page = await client.Segments.ListAsync(new Dictionary<string, object?>
        {
            ["page"] = 2,
            ["per_page"] = 10,
            ["include_count"] = true,
        });

        Assert.Single(page);
        Assert.Equal("""{"id":1,"name":"Active"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://api.getgist.com/segments?page=2&per_page=10&include_count=true",
            request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-258")]
    [Trait("Operation", "segments.find")]
    public async Task SegmentsFindFetchesWithQueryParamsAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"segment":{"id":7,"name":"Active"}}""");

        JsonElement? segment = await client.Segments.FindAsync(
            7,
            new Dictionary<string, object?> { ["include_count"] = true });

        Assert.Equal("""{"id":7,"name":"Active"}""", segment!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/segments/7?include_count=true", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-259")]
    [Trait("Operation", "segments.list")]
    public async Task SegmentsListRaisesAuthenticationErrorOn401()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Unauthorized, """{"message":"Unauthorized"}""");

        AuthenticationException error = await Assert.ThrowsAsync<AuthenticationException>(
            () => client.Segments.ListAsync());

        Assert.Equal(401, error.Status);
        Assert.Equal("Unauthorized", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "RES-260")]
    [Trait("Operation", "segments.find")]
    public async Task SegmentsFindRejectsNullAndBlankIdsBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Segments.FindAsync(null!));
        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Segments.FindAsync(" "));

        Assert.Equal("id is required", nullError.Message);
        Assert.Equal("id is required", blankError.Message);
        Assert.Equal(0, handler.RequestCount);
    }
}
