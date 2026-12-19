using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class PagingTests
{
    private const string SharedErrorsFixture = """{"errors":["Something went wrong. Please try again later."]}""";

    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient(
        GistClientOptions? options = null,
        MockHttpHandler? handler = null)
    {
        return TestClientFactory.Create("tok", options, handler);
    }

    private static List<int> Ids(IEnumerable<JsonElement> records)
        => records.Select(record => record.GetProperty("id").GetInt32()).ToList();

    private static string NextPageBody(string next, string teams = """[{"id":1}]""")
        => "{\"teams\":" + teams + ",\"pages\":{\"next\":\"" + next + "\"}}";

    [Fact]
    [Trait("Case", "CORE-061")]
    public async Task ListWrapsRecordsAndBehavesLikeCollection()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"teams":[{"id":1,"name":"Support"},{"id":2,"name":"Sales"}]}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");

        Assert.Equal(2, page.Count);
        Assert.NotEmpty(page);
        Assert.Equal("Support", page[0].GetProperty("name").GetString());
        Assert.Equal(new[] { 1, 2 }, Ids(page));
        Assert.Equal(new[] { 1, 2 }, Ids(page.Records.ToArray()));
    }

    [Fact]
    [Trait("Case", "CORE-062")]
    public async Task ListRecordCopyReturnsCopy()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":1}]}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");
        var copy = page.Records.ToList();
        copy.Add(JsonDocument.Parse("""{"id":2}""").RootElement.Clone());

        Assert.Single(page.Records);
        Assert.Equal(2, copy.Count);
        Assert.Throws<NotSupportedException>(() => ((IList<JsonElement>)page.Records).Add(default));
    }

    [Fact]
    [Trait("Case", "CORE-063")]
    public async Task ListTreatsNonArrayRecordsValueAsEmpty()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":{}}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");

        Assert.Empty(page);
        Assert.Empty(page.Records);
        Assert.False(page.HasNextPage);
    }

    [Fact]
    [Trait("Case", "CORE-064")]
    public async Task ListTreatsNonObjectBodyAsEmpty()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "null");
        handler.EnqueueResponse(HttpStatusCode.OK, "[]");

        Page nullPage = await client.GetPageAsync("/teams", null, "teams");
        Page arrayPage = await client.GetPageAsync("/teams", null, "teams");

        Assert.Empty(nullPage);
        Assert.Empty(arrayPage);
        Assert.Empty(nullPage.Pages);
        Assert.Empty(arrayPage.Pages);
    }

    [Fact]
    [Trait("Case", "CORE-065")]
    public async Task ListReadsPaginationMetadataFromPages()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("https://api.getgist.com/teams?page=2", "[]"));

        Page page = await client.GetPageAsync("/teams", null, "teams");

        Assert.Equal("https://api.getgist.com/teams?page=2", page.Pages["next"].GetString());
        Assert.True(page.HasNextPage);
    }

    [Fact]
    [Trait("Case", "CORE-066")]
    public async Task ListFallsBackToPageForPaginationMetadata()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"teams":[],"pages":null,"page":{"next":"https://api.getgist.com/teams?page=2"}}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");

        Assert.Equal("https://api.getgist.com/teams?page=2", page.Pages["next"].GetString());
        Assert.True(page.HasNextPage);
    }

    [Fact]
    [Trait("Case", "CORE-067")]
    public async Task ListUsesEmptyPagesWhenMetadataAbsent()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[]}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");

        Assert.Empty(page.Pages);
        Assert.False(page.HasNextPage);
        Assert.Null(await page.NextPageAsync());
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-068")]
    public async Task ListRequiresNextToBeNonEmptyString()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[],"pages":{"next":""}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[],"pages":{"next":123}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("https://api.getgist.com/teams?page=2", "[]"));

        Page empty = await client.GetPageAsync("/teams", null, "teams");
        Page number = await client.GetPageAsync("/teams", null, "teams");
        Page link = await client.GetPageAsync("/teams", null, "teams");

        Assert.False(empty.HasNextPage);
        Assert.False(number.HasNextPage);
        Assert.True(link.HasNextPage);
    }

    [Fact]
    [Trait("Case", "CORE-069")]
    public async Task ListNextPageFetchesThroughPageRequestAndKeepsRecordsKey()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}]}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { 2 }, Ids(second!));
        Assert.False(second!.HasNextPage);
        Assert.Null(await second!.NextPageAsync());
        Assert.Equal(2, handler.Requests.Count);
        RecordedRequest secondRequest = handler.Requests[1];
        Assert.Equal(HttpMethod.Get, secondRequest.Method);
        Assert.Equal("https://api.getgist.com/teams?page=2", secondRequest.Url);
        Assert.Empty(secondRequest.Body);
        Assert.Null(secondRequest.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "CORE-070")]
    public async Task ListNextPagePassesMethodAndRequestBodyWhenFollowingPages()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}]}""");

        Page first = await client.PostPageAsync(
            "/teams",
            null,
            new Dictionary<string, object?> { ["a"] = 1 },
            "teams");
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { 2 }, Ids(second!));
        Assert.Equal(2, handler.Requests.Count);
        RecordedRequest nextRequest = handler.Requests[1];
        Assert.Equal(HttpMethod.Post, nextRequest.Method);
        Assert.Equal("https://api.getgist.com/teams?page=2", nextRequest.Url);
        Assert.Equal("""{"a":1}""", nextRequest.BodyText);
        Assert.Equal("application/json", nextRequest.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "CORE-071")]
    public async Task ListRepresentationReportsOnlySizeAndHasNextPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"teams":[{"name":"Ada"}],"pages":{"next":"https://api.getgist.com/teams?page=2"}}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");
        string text = page.ToString();

        Assert.Contains("size=1", text);
        Assert.Contains("next_page=true", text);
        Assert.DoesNotContain("Ada", text);
    }

    [Fact]
    [Trait("Case", "CORE-072")]
    public async Task AutomaticIterationYieldsRecordsFromAllPagesInOrder()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2", """[{"id":1},{"id":2}]"""));
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=3", """[{"id":3}]"""));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":4}],"pages":{}}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        var ids = new List<int>();
        await foreach (JsonElement record in first.AutoPagingAsync())
        {
            ids.Add(record.GetProperty("id").GetInt32());
        }

        Assert.Equal(new[] { 1, 2, 3, 4 }, ids);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal("https://api.getgist.com/teams", handler.Requests[0].Url);
        Assert.Equal("https://api.getgist.com/teams?page=2", handler.Requests[1].Url);
        Assert.Equal("https://api.getgist.com/teams?page=3", handler.Requests[2].Url);
        Assert.All(handler.Requests.Skip(1), request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Empty(request.Body);
            Assert.Null(request.ContentHeader("Content-Type"));
        });
    }

    [Fact]
    [Trait("Case", "CORE-073")]
    public async Task AutomaticIterationReturnsLazyIterator()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}]}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        IAsyncEnumerable<JsonElement> iterator = first.AutoPagingAsync();
        Assert.Equal(new[] { 1 }, Ids(first));
        Assert.Single(handler.Requests);

        var ids = new List<int>();
        await foreach (JsonElement record in iterator)
        {
            ids.Add(record.GetProperty("id").GetInt32());
        }

        Assert.Equal(new[] { 1, 2 }, ids);
    }

    [Fact]
    [Trait("Case", "CORE-074")]
    public async Task AutomaticIterationStopsWhenNextLinkRepeatsLinkJustFetched()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2", """[{"id":2}]"""));

        Page first = await client.GetPageAsync("/teams", null, "teams");
        var ids = new List<int>();
        await foreach (JsonElement record in first.AutoPagingAsync())
        {
            ids.Add(record.GetProperty("id").GetInt32());
        }

        Assert.Equal(new[] { 1, 2 }, ids);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    [Trait("Case", "CORE-075")]
    public async Task TeamsListReturnsPageWithPaginationMetadata()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"teams":[{"id":1,"name":"Support"}],"pages":{"next":"https://api.getgist.com/teams?page=2"}}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");

        Assert.Equal("Support", Assert.Single(page.Records).GetProperty("name").GetString());
        Assert.True(page.HasNextPage);
    }

    [Fact]
    [Trait("Case", "CORE-076")]
    public async Task TeamsListHandlesEmptyTeamsObject()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":{}}""");

        Page page = await client.GetPageAsync("/teams", null, "teams");

        Assert.Empty(page);
        Assert.Empty(page.Records);
        Assert.False(page.HasNextPage);
    }

    [Fact]
    [Trait("Case", "CORE-077")]
    public async Task TeamsListFollowsPageModeNextLink()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("https://api.getgist.com/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}],"pages":{}}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { 2 }, Ids(second!));
        Assert.False(second!.HasNextPage);
        Assert.Null(await second!.NextPageAsync());
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("https://api.getgist.com/teams?page=2", handler.Requests[1].Url);
    }

    [Fact]
    [Trait("Case", "CORE-078")]
    public async Task TeamsListFollowsCursorModeNextLinkWithQueryParameters()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"teams":[{"id":1}],"page":{"next":"https://api.getgist.com/teams?starting_after=abc&order_by=updated_at"}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}],"page":{}}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { 2 }, Ids(second!));
        Assert.False(second!.HasNextPage);
        Assert.Equal("https://api.getgist.com/teams?starting_after=abc&order_by=updated_at", handler.Requests[1].Url);
    }

    [Fact]
    [Trait("Case", "CORE-079")]
    public async Task TeamsListRequestsNextLinksOnAnotherHostAgainstBaseUrl()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("https://evil.example/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}],"pages":{}}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { 2 }, Ids(second!));
        Assert.Equal("https://api.getgist.com/teams?page=2", handler.Requests[1].Url);
        Assert.DoesNotContain(handler.Requests, request => request.Url.Contains("evil.example", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Case", "CORE-080")]
    public async Task TeamsListAutoPagesThroughThreePages()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=3", """[{"id":2}]"""));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":3}],"pages":{}}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        var ids = new List<int>();
        await foreach (JsonElement record in first.AutoPagingAsync())
        {
            ids.Add(record.GetProperty("id").GetInt32());
        }

        Assert.Equal(new[] { 1, 2, 3 }, ids);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal("https://api.getgist.com/teams?page=2", handler.Requests[1].Url);
        Assert.Equal("https://api.getgist.com/teams?page=3", handler.Requests[2].Url);
    }

    [Fact]
    [Trait("Case", "CORE-081")]
    public async Task TeamsListAutoPagingStopsWhenNextLinkRepeatsEarlierInChain()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page_a"));
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page_b", """[{"id":2}]"""));
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page_a", """[{"id":3}]"""));

        Page first = await client.GetPageAsync("/teams", null, "teams");
        var ids = new List<int>();
        await foreach (JsonElement record in first.AutoPagingAsync())
        {
            ids.Add(record.GetProperty("id").GetInt32());
        }

        Assert.Equal(new[] { 1, 2, 3 }, ids);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(1, handler.Requests.Count(request => request.Url == "https://api.getgist.com/teams?page_a"));
    }

    [Fact]
    [Trait("Case", "CORE-082")]
    public async Task PaginationLinkAtEvilComUsesBaseUrl()
        => await AssertPaginationLinkRequestedAgainstBaseUrl("@evil.com/x", "https://api.getgist.com/@evil.com/x");

    [Fact]
    [Trait("Case", "CORE-083")]
    public async Task PaginationLinkDotEvilComUsesBaseUrl()
        => await AssertPaginationLinkRequestedAgainstBaseUrl(".evil.com/x", "https://api.getgist.com/.evil.com/x");

    [Fact]
    [Trait("Case", "CORE-084")]
    public async Task PaginationLinkEvilUsesBaseUrl()
        => await AssertPaginationLinkRequestedAgainstBaseUrl("evil", "https://api.getgist.com/evil");

    [Fact]
    [Trait("Case", "CORE-085")]
    public async Task PaginationLinkDotDotPathIsRequestedLiterally()
        => await AssertPaginationLinkRequestedAgainstBaseUrl("x/../@evil.com", "https://api.getgist.com/x/../@evil.com");

    [Fact]
    [Trait("Case", "CORE-086")]
    public async Task PaginationLinkForeignHostUsesBaseUrl()
        => await AssertPaginationLinkRequestedAgainstBaseUrl("https://evil.com/teams?page=2", "https://api.getgist.com/teams?page=2");

    [Fact]
    [Trait("Case", "CORE-087")]
    public async Task ProtocolRelativePaginationLinkUsesBaseUrl()
        => await AssertPaginationLinkRequestedAgainstBaseUrl("//evil.com/x", "https://api.getgist.com/x");

    [Fact]
    [Trait("Case", "CORE-088")]
    public async Task PaginationLinkMailtoRaisesBaseError()
        => await AssertInvalidPaginationLinkRaisesOnlyAfterInitialRequest("mailto:x");

    [Fact]
    [Trait("Case", "CORE-089")]
    public async Task PaginationLinkOpaqueHostPortRaisesBaseError()
        => await AssertInvalidPaginationLinkRaisesOnlyAfterInitialRequest("evil.com:80/x");

    [Fact]
    [Trait("Case", "CORE-090")]
    public async Task PaginationLinkFtpRaisesBaseError()
        => await AssertInvalidPaginationLinkRaisesOnlyAfterInitialRequest("ftp://api.getgist.com/teams");

    [Fact]
    [Trait("Case", "CORE-091")]
    public async Task UnparseablePaginationLinkRaisesBaseErrorWithoutToken()
        => await AssertInvalidPaginationLinkRaisesOnlyAfterInitialRequest("http://exa mple.com/teams");

    private static async Task AssertPaginationLinkRequestedAgainstBaseUrl(string link, string expectedUrl)
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody(link));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}],"pages":{}}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        Page? second = await first.NextPageAsync();

        Assert.NotNull(second);
        Assert.Equal(new[] { 2 }, Ids(second!));
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(expectedUrl, handler.Requests[1].OriginalString);
    }

    private static async Task AssertInvalidPaginationLinkRaisesOnlyAfterInitialRequest(string link)
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody(link, "[]"));

        Page first = await client.GetPageAsync("/teams", null, "teams");

        GistException error = await Assert.ThrowsAsync<GistException>(() => first.NextPageAsync());
        Assert.Contains("Invalid pagination link", error.Message);
        Assert.DoesNotContain("tok", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-031")]
    public async Task ListCallRaisesWhenRecordsKeyMissingAndSuccessHasErrors()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);

        await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.GetPageAsync("/contacts", null, "contacts"));

        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-032")]
    public async Task FollowingNextPageLinkThatReturnsSuccessErrorsRaises()
    {
        foreach (bool automatic in new[] { false, true })
        {
            var (client, handler, httpClient) = CreateClient();
            using var _ = client;
            using var __ = httpClient;
            handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("https://api.getgist.com/contacts?page=2", """[{"id":1}]"""));
            handler.EnqueueResponse(HttpStatusCode.OK, SharedErrorsFixture);

            Page first = await client.GetPageAsync("/contacts", null, "contacts");
            if (!automatic)
            {
                await Assert.ThrowsAsync<UnprocessableEntityException>(() => first.NextPageAsync());
            }
            else
            {
                await Assert.ThrowsAsync<UnprocessableEntityException>(async () =>
                {
                    await foreach (JsonElement _ in first.AutoPagingAsync())
                    {
                    }
                });
            }

            Assert.Equal(2, handler.Requests.Count);
            Assert.Equal("https://api.getgist.com/contacts", handler.Requests[0].Url);
            Assert.Equal("https://api.getgist.com/contacts?page=2", handler.Requests[1].Url);
        }
    }

    [Fact]
    public async Task OrdinaryPageOperationsPerformNoIoAndNextPageCancellationPreventsFetch()
    {
        var (client, handler, httpClient) = CreateClient();
        using var clientScope = client;
        using var httpScope = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("https://api.getgist.com/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}]}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        _ = first.Count;
        _ = first[0];
        _ = first.Pages;
        _ = first.HasNextPage;
        _ = first.ToString();
        foreach (JsonElement record in first)
        {
            Assert.Equal(JsonValueKind.Object, record.ValueKind);
        }

        Assert.Single(handler.Requests);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.NextPageAsync(cancellation.Token));
        Assert.Single(handler.Requests);

        Page? second = await first.NextPageAsync();
        Assert.NotNull(second);
        Assert.Equal(new[] { 2 }, Ids(second!));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task AutoPagingStopsOnCancellationAndEarlyExitWithoutPrefetch()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, NextPageBody("/teams?page=2"));
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":9}]}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        await foreach (JsonElement record in first.AutoPagingAsync())
        {
            Assert.Equal(1, record.GetProperty("id").GetInt32());
            break;
        }

        Assert.Single(handler.Requests);
        using var cancellation = new CancellationTokenSource();
        IAsyncEnumerator<JsonElement> enumerator = first.AutoPagingAsync(cancellation.Token).GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync());
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await enumerator.MoveNextAsync());
        await enumerator.DisposeAsync();
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task PaginationLinksPreserveBasePathPrefixOnceAndRawQuery()
    {
        var (client, handler, httpClient) = CreateClient(
            options: new GistClientOptions { BaseUrl = "https://x.test/api" });
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"teams":[{"id":1}],"pages":{"next":"https://x.test/api/teams?starting_after=a%2Bb&order_by=updated_at"}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}],"pages":{"next":"/api/teams?page=2"}}""");
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":3}],"pages":{}}""");

        Page first = await client.GetPageAsync("/teams", null, "teams");
        Page? second = await first.NextPageAsync();
        Page? third = await second!.NextPageAsync();

        Assert.NotNull(third);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal("https://x.test/api/teams", handler.Requests[0].OriginalString);
        Assert.Equal("https://x.test/api/teams?starting_after=a%2Bb&order_by=updated_at", handler.Requests[1].OriginalString);
        Assert.Equal("https://x.test/api/teams?page=2", handler.Requests[2].OriginalString);
    }
}
