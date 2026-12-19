using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Conversations;

public sealed class TeamsTests
{
    private static void AssertGet(RecordedRequest request, string url)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "teams.list")]
    [Trait("Case", "RES-305")]
    public async Task ListUnwrapsTeamsIntoListAndExposesNextPageLink()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"teams":[{"id":1,"name":"Support"}],"pages":{"next":"https://api.getgist.com/teams?page=2"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        Page page = await client.Teams.ListAsync();

        Assert.Equal(new[] { """{"id":1,"name":"Support"}""" }, page.Select(record => record.GetRawText()).ToArray());
        Assert.True(page.HasNextPage);
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teams");
    }

    [Fact]
    [Trait("Operation", "teams.find")]
    [Trait("Case", "RES-306")]
    public async Task FindFetchesByIdAndUnwrapsTeamEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"team":{"id":5,"name":"Support"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Teams.FindAsync(5);

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"name":"Support"}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teams/5");
    }

    [Fact]
    [Trait("Operation", "teams.find")]
    [Trait("Case", "RES-307")]
    public async Task FindReturnsWholeBodyWhenResponseHasNoTeamKey()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"id":5,"name":"Support"}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Teams.FindAsync(5);

        Assert.NotNull(result);
        Assert.Equal("""{"id":5,"name":"Support"}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teams/5");
    }

    [Fact]
    [Trait("Operation", "teams.find")]
    [Trait("Case", "RES-308")]
    public async Task FindRejectsNullIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Teams.FindAsync(null));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "teams.find")]
    [Trait("Case", "RES-309")]
    public async Task FindRejectsBlankIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        foreach (string id in new[] { " ", "" })
        {
            ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Teams.FindAsync(id));
            Assert.Equal("id is required", error.Message);
        }

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Operation", "teams.find")]
    [Trait("Case", "RES-310")]
    public async Task FindPercentEncodesIdInPath()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"team":{"id":"a/b"}}""");
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient);

        JsonElement? result = await client.Teams.FindAsync("a/b");

        Assert.NotNull(result);
        Assert.Equal("""{"id":"a/b"}""", result.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), "https://api.getgist.com/teams/a%2Fb");
    }
}
