using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

public sealed class PipelinesTests
{
    [Fact]
    [Trait("Case", "RES-247")]
    [Trait("Operation", "pipelines.list")]
    public async Task ListRequestsPipelinesAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"pipelines":[{"id":1,"name":"Sales"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.Pipelines.ListAsync();

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":1,"name":"Sales"}""",
            handler,
            "https://api.getgist.com/pipelines");
        Assert.Empty(page.Pages);
    }

    [Fact]
    [Trait("Case", "RES-248")]
    [Trait("Operation", "pipelines.find")]
    public async Task FindFetchesPipelineByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"pipeline":{"id":3,"name":"Sales"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? pipeline = await scope.Client.Pipelines.FindAsync(3);

        Assert.Equal("""{"id":3,"name":"Sales"}""", pipeline!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/pipelines/3");
    }

    [Fact]
    [Trait("Case", "RES-249")]
    [Trait("Operation", "pipelines.find")]
    public async Task FindRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Pipelines.FindAsync(null));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Pipelines.FindAsync("."));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-250")]
    [Trait("Operation", "pipelines.create")]
    public async Task CreatePostsAttributesAndUnwrapsPipelineEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"pipeline":{"id":3,"name":"Sales"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? pipeline = await scope.Client.Pipelines.CreateAsync(
            CrmTestSupport.Query(("name", "Sales")));

        Assert.Equal("""{"id":3,"name":"Sales"}""", pipeline!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/pipelines",
            """{"name":"Sales"}""");
    }

    [Fact]
    [Trait("Case", "RES-251")]
    [Trait("Operation", "pipelines.update")]
    public async Task UpdatePatchesAttributesAndUnwrapsPipelineEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"pipeline":{"id":3,"name":"Renamed"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? pipeline = await scope.Client.Pipelines.UpdateAsync(
            3,
            CrmTestSupport.Query(("name", "Renamed")));

        Assert.Equal("""{"id":3,"name":"Renamed"}""", pipeline!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/pipelines/3",
            """{"name":"Renamed"}""");
    }

    [Fact]
    [Trait("Case", "RES-252")]
    [Trait("Operation", "pipelines.update")]
    public async Task UpdateRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);
        Dictionary<string, object?> attributes = CrmTestSupport.Query(("name", "Renamed"));

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Pipelines.UpdateAsync(null, attributes));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Pipelines.UpdateAsync(".", attributes));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-253")]
    [Trait("Operation", "pipelines.delete")]
    public async Task DeleteDeletesPipelineByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"pipeline":{"id":3,"deleted":true}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? pipeline = await scope.Client.Pipelines.DeleteAsync(3);

        Assert.Equal("""{"id":3,"deleted":true}""", pipeline!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/pipelines/3");
    }

    [Fact]
    [Trait("Case", "RES-254")]
    [Trait("Operation", "pipelines.delete")]
    public async Task DeleteRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Pipelines.DeleteAsync(null));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Pipelines.DeleteAsync("."));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-255")]
    [Trait("Operation", "pipelines.delete")]
    public async Task DeleteRaisesPlainApiExceptionWithConflictMessageOn409()
    {
        const string body = """{"errors":[{"code":"conflict","message":"Pipeline has deals"}]}""";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.Conflict, body);
        using var scope = CrmTestSupport.CreateScope(handler);

        ApiException error = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.Pipelines.DeleteAsync(3));

        Assert.IsType<ApiException>(error);
        Assert.Equal(409, error.Status);
        Assert.Equal("Pipeline has deals", error.Message);
        Assert.Equal("conflict", error.Code);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/pipelines/3");
    }

    [Fact]
    [Trait("Case", "RES-256")]
    [Trait("Operation", "pipelines.create")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Pipelines.CreateAsync(CrmTestSupport.Query(("name", "Sales"))));

        Assert.Equal("x", error.Message);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/pipelines",
            """{"name":"Sales"}""");
    }
}
