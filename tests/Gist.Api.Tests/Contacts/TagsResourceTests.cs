using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Contacts;

public sealed class TagsResourceTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient()
        => TestClientFactory.Create();

    private static Dictionary<string, object?> EmailContact(string email)
        => new() { ["email"] = email };

    [Fact]
    [Trait("Case", "RES-280")]
    [Trait("Operation", "tags.list")]
    public async Task TagsListRequestsQueryParamsAndReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"tags":[{"id":1,"name":"VIP"}],"pages":{}}""");

        Page page = await client.Tags.ListAsync(new Dictionary<string, object?> { ["page"] = 2 });

        Assert.Single(page);
        Assert.Equal("""{"id":1,"name":"VIP"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/tags?page=2", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-281")]
    [Trait("Operation", "tags.create")]
    public async Task TagsCreatePostsNameAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"tag":{"id":4,"name":"VIP"}}""");

        JsonElement? tag = await client.Tags.CreateAsync("VIP");

        Assert.Equal("""{"id":4,"name":"VIP"}""", tag!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/tags", request.OriginalString);
        Assert.Equal("""{"name":"VIP"}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-282")]
    [Trait("Operation", "tags.create")]
    public async Task TagsCreateRejectsBlankNameBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Tags.CreateAsync(" "));

        Assert.Equal("name is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-283")]
    [Trait("Operation", "tags.update")]
    public async Task TagsUpdatePostsIdAndNameAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"tag":{"id":5,"name":"VIP"}}""");

        JsonElement? tag = await client.Tags.UpdateAsync(5, "VIP");

        Assert.Equal("""{"id":5,"name":"VIP"}""", tag!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/tags", request.OriginalString);
        Assert.Equal("""{"id":5,"name":"VIP"}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-284")]
    [Trait("Operation", "tags.update")]
    public async Task TagsUpdateRejectsNullIdBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Tags.UpdateAsync(null!, "VIP"));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-285")]
    [Trait("Operation", "tags.update")]
    public async Task TagsUpdateRejectsBlankNameBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Tags.UpdateAsync(5, " "));

        Assert.Equal("name is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-286")]
    [Trait("Operation", "tags.tag_contacts")]
    public async Task TagsTagContactsPostsNameContactsAndOptionalIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"tag":{"id":5,"name":"VIP"}}""");

        JsonElement? tag = await client.Tags.TagContactsAsync(
            "VIP",
            new object?[] { EmailContact("a@x.com") },
            5);

        Assert.Equal("""{"id":5,"name":"VIP"}""", tag!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/tags", request.OriginalString);
        Assert.Equal("""{"name":"VIP","contacts":[{"email":"a@x.com"}],"id":5}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-287")]
    [Trait("Operation", "tags.tag_contacts")]
    public async Task TagsTagContactsOmitsIdWhenNull()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"tag":{"id":5,"name":"VIP"}}""");

        JsonElement? tag = await client.Tags.TagContactsAsync("VIP", new object?[] { EmailContact("a@x.com") });

        Assert.Equal("""{"id":5,"name":"VIP"}""", tag!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("""{"name":"VIP","contacts":[{"email":"a@x.com"}]}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-288")]
    [Trait("Operation", "tags.tag_contacts")]
    public async Task TagsTagContactsRejectsEmptyContactsArrayBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Tags.TagContactsAsync("a", Array.Empty<object?>()));

        Assert.Equal("contacts must be a non-empty array", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-289")]
    [Trait("Operation", "tags.tag_contacts")]
    public async Task TagsTagContactsRejectsNonMapContactBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Tags.TagContactsAsync("VIP", new object?[] { "a@x.com" }));

        Assert.Equal("each contact must be a map", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-290")]
    [Trait("Operation", "tags.tag_contacts")]
    public async Task TagsTagContactsRejectsBlankNameBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Tags.TagContactsAsync(" ", new object?[] { EmailContact("a@x.com") }));

        Assert.Equal("name is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-291")]
    [Trait("Operation", "tags.untag_contacts")]
    public async Task TagsUntagContactsPostsStringKeyedContactsWithUntagTrueAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"tag":{"id":5,"name":"VIP"}}""");

        JsonElement? tag = await client.Tags.UntagContactsAsync(
            "VIP",
            new object?[] { EmailContact("a@x.com") },
            5);

        Assert.Equal("""{"id":5,"name":"VIP"}""", tag!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/tags", request.OriginalString);
        Assert.Equal("""{"name":"VIP","contacts":[{"email":"a@x.com","untag":true}],"id":5}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-292")]
    [Trait("Operation", "tags.untag_contacts")]
    public async Task TagsUntagContactsAddsUntagTrueToEveryContactWithoutMutatingInput()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"tag":{"id":5,"name":"VIP"}}""");
        Dictionary<string, object?> first = EmailContact("a@x.com");
        Dictionary<string, object?> second = EmailContact("b@x.com");

        JsonElement? tag = await client.Tags.UntagContactsAsync("VIP", new object?[] { first, second });

        Assert.Equal("""{"id":5,"name":"VIP"}""", tag!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(
            """{"name":"VIP","contacts":[{"email":"a@x.com","untag":true},{"email":"b@x.com","untag":true}]}""",
            request.BodyText);
        Assert.False(first.ContainsKey("untag"));
        Assert.False(second.ContainsKey("untag"));
    }

    [Fact]
    [Trait("Case", "RES-293")]
    [Trait("Operation", "tags.untag_contacts")]
    public async Task TagsUntagContactsRejectsNonArrayContactsBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Tags.UntagContactsAsync("a", "x"));

        Assert.Equal("contacts must be a non-empty array", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-294")]
    [Trait("Operation", "tags.untag_contacts")]
    public async Task TagsUntagContactsRejectsNonMapContactBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Tags.UntagContactsAsync("VIP", new object?[] { "a@x.com" }));

        Assert.Equal("each contact must be a map", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-295")]
    [Trait("Operation", "tags.delete")]
    public async Task TagsDeleteDeletesByIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"tag":{"id":5,"deleted":true}}""");

        JsonElement? tag = await client.Tags.DeleteAsync(5);

        Assert.Equal("""{"id":5,"deleted":true}""", tag!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/tags/5", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-296")]
    [Trait("Operation", "tags.delete")]
    public async Task TagsDeleteRejectsBlankIdBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Tags.DeleteAsync(""));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }
}
