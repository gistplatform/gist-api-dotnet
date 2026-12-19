using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Contacts;

public sealed class FormsResourceTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient()
        => TestClientFactory.Create();

    [Fact]
    [Trait("Case", "RES-206")]
    [Trait("Operation", "forms.list")]
    public async Task FormsListPassesListParamsAndReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"forms":[{"id":3,"title":"Contact us"}],"pages":{}}""");

        Page page = await client.Forms.ListAsync(new Dictionary<string, object?> { ["page"] = 2 });

        Assert.Single(page);
        Assert.Equal("""{"id":3,"title":"Contact us"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/forms?page=2", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-207")]
    [Trait("Operation", "forms.find")]
    public async Task FormsFindLooksUpByFormIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"form":{"id":12,"title":"Contact us"}}""");

        JsonElement? form = await client.Forms.FindAsync(12);

        Assert.Equal("""{"id":12,"title":"Contact us"}""", form!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/forms?form_id=12", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-208")]
    [Trait("Operation", "forms.find")]
    public async Task FormsFindEncodesFormIdWithSpacesInFormIdQuery()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"form":{"id":"abc 1"}}""");

        JsonElement? form = await client.Forms.FindAsync("abc 1");

        Assert.Equal("""{"id":"abc 1"}""", form!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.getgist.com/forms?form_id=abc+1", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-209")]
    [Trait("Operation", "forms.submissions")]
    public async Task FormsSubmissionsReturnsPageSupportingNextPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"form_subscriptions":[{"id":101,"email":"a@x.com"}],"page":{"next":"https://api.getgist.com/forms/5/submissions?page=2"}}""");
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"form_subscriptions":[{"id":102,"email":"b@x.com"}]}""");

        Page first = await client.Forms.SubmissionsAsync(5);
        Page? second = await first.NextPageAsync();

        Assert.Single(first);
        Assert.Equal("""{"id":101,"email":"a@x.com"}""", first.Records[0].GetRawText());
        Assert.True(first.HasNextPage);
        Assert.NotNull(second);
        Assert.Single(second);
        Assert.Equal("""{"id":102,"email":"b@x.com"}""", second.Records[0].GetRawText());
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal(
            "https://api.getgist.com/forms/5/submissions?page=2",
            handler.Requests[1].OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-210")]
    [Trait("Operation", "forms.submissions")]
    public async Task FormsSubmissionsPassesQueryParamsToEndpoint()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"form_subscriptions":[{"id":101}]}""");

        Page page = await client.Forms.SubmissionsAsync(
            5,
            new Dictionary<string, object?> { ["per_page"] = 10 });

        Assert.Single(page);
        Assert.Equal("""{"id":101}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/forms/5/submissions?per_page=10", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-211")]
    [Trait("Operation", "forms.subscribe")]
    public async Task FormsSubscribePostsAttributesAndReturnsWholeBody()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"id":101,"email":"a@x.com"}""");

        JsonElement? result = await client.Forms.SubscribeAsync(
            5,
            new Dictionary<string, object?> { ["email"] = "a@x.com" });

        Assert.Equal("""{"id":101,"email":"a@x.com"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/forms/5/subscribe", request.OriginalString);
        Assert.Equal("""{"email":"a@x.com"}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-212")]
    [Trait("Operation", "forms.find")]
    [Trait("Operation", "forms.subscribe")]
    [Trait("Operation", "forms.submissions")]
    public async Task FormsIdValidationRejectsNullAndBlankIds()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        var attributes = new Dictionary<string, object?> { ["email"] = "a@x.com" };

        ArgumentException findNull = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Forms.FindAsync(null!));
        ArgumentException findBlank = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Forms.FindAsync(" "));
        ArgumentException subscribeNull = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Forms.SubscribeAsync(null!, attributes));
        ArgumentException submissionsNull = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Forms.SubmissionsAsync(null!));

        Assert.Equal("id is required", findNull.Message);
        Assert.Equal("id is required", findBlank.Message);
        Assert.Equal("id is required", subscribeNull.Message);
        Assert.Equal("id is required", submissionsNull.Message);
        Assert.Equal(0, handler.RequestCount);
    }
}
