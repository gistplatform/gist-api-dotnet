using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

public sealed class StagesTests
{
    [Fact]
    [Trait("Case", "RES-261")]
    [Trait("Operation", "stages.list")]
    public async Task ListRequestsPipelineStagesAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"stages":[{"id":1,"name":"Qualified"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.Stages.ListAsync(3);

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":1,"name":"Qualified"}""",
            handler,
            "https://api.getgist.com/pipelines/3/stages");
        Assert.Empty(page.Pages);
    }

    [Fact]
    [Trait("Case", "RES-262")]
    [Trait("Operation", "stages.list")]
    public async Task ListRejectsNullAndDotPipelineId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.ListAsync(null));
        Assert.Equal("pipeline_id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.ListAsync("."));
        Assert.Equal("pipeline_id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-263")]
    [Trait("Operation", "stages.find")]
    public async Task FindFetchesStageByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"stage":{"id":7,"name":"Qualified"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? stage = await scope.Client.Stages.FindAsync(3, 7);

        Assert.Equal("""{"id":7,"name":"Qualified"}""", stage!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/pipelines/3/stages/7");
    }

    [Fact]
    [Trait("Case", "RES-264")]
    [Trait("Operation", "stages.find")]
    public async Task FindRejectsInvalidPipelineIdOrId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullPipeline = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.FindAsync(null, 7));
        Assert.Equal("pipeline_id is required", nullPipeline.Message);

        ArgumentException dotPipeline = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.FindAsync(".", 7));
        Assert.Equal("pipeline_id is invalid", dotPipeline.Message);

        ArgumentException nullId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.FindAsync(3, null));
        Assert.Equal("id is required", nullId.Message);

        ArgumentException dotId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.FindAsync(3, "."));
        Assert.Equal("id is invalid", dotId.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-265")]
    [Trait("Operation", "stages.create")]
    public async Task CreatePostsAttributesUnderPipelineAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"stage":{"id":7,"name":"Qualified"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? stage = await scope.Client.Stages.CreateAsync(
            3,
            CrmTestSupport.Query(("name", "Qualified")));

        Assert.Equal("""{"id":7,"name":"Qualified"}""", stage!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/pipelines/3/stages",
            """{"name":"Qualified"}""");
    }

    [Fact]
    [Trait("Case", "RES-266")]
    [Trait("Operation", "stages.create")]
    public async Task CreateRejectsNullAndDotPipelineId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);
        Dictionary<string, object?> attributes = CrmTestSupport.Query(("name", "Qualified"));

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.CreateAsync(null, attributes));
        Assert.Equal("pipeline_id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.CreateAsync(".", attributes));
        Assert.Equal("pipeline_id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-267")]
    [Trait("Operation", "stages.update")]
    public async Task UpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"stage":{"id":7,"name":"Won"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? stage = await scope.Client.Stages.UpdateAsync(
            3,
            7,
            CrmTestSupport.Query(("name", "Won")));

        Assert.Equal("""{"id":7,"name":"Won"}""", stage!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/pipelines/3/stages/7",
            """{"name":"Won"}""");
    }

    [Fact]
    [Trait("Case", "RES-268")]
    [Trait("Operation", "stages.update")]
    public async Task UpdateRejectsInvalidPipelineIdOrId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);
        Dictionary<string, object?> attributes = CrmTestSupport.Query(("name", "Won"));

        ArgumentException nullPipeline = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.UpdateAsync(null, 7, attributes));
        Assert.Equal("pipeline_id is required", nullPipeline.Message);

        ArgumentException dotPipeline = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.UpdateAsync(".", 7, attributes));
        Assert.Equal("pipeline_id is invalid", dotPipeline.Message);

        ArgumentException nullId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.UpdateAsync(3, null, attributes));
        Assert.Equal("id is required", nullId.Message);

        ArgumentException dotId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.UpdateAsync(3, ".", attributes));
        Assert.Equal("id is invalid", dotId.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-269")]
    [Trait("Operation", "stages.delete")]
    public async Task DeleteDeletesStageByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"stage":{"id":7,"deleted":true}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? stage = await scope.Client.Stages.DeleteAsync(3, 7);

        Assert.Equal("""{"id":7,"deleted":true}""", stage!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/pipelines/3/stages/7");
    }

    [Fact]
    [Trait("Case", "RES-270")]
    [Trait("Operation", "stages.delete")]
    public async Task DeleteRejectsInvalidPipelineIdOrId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullPipeline = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.DeleteAsync(null, 7));
        Assert.Equal("pipeline_id is required", nullPipeline.Message);

        ArgumentException dotPipeline = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.DeleteAsync(".", 7));
        Assert.Equal("pipeline_id is invalid", dotPipeline.Message);

        ArgumentException nullId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.DeleteAsync(3, null));
        Assert.Equal("id is required", nullId.Message);

        ArgumentException dotId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Stages.DeleteAsync(3, "."));
        Assert.Equal("id is invalid", dotId.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-271")]
    [Trait("Operation", "stages.create")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Stages.CreateAsync(3, CrmTestSupport.Query(("name", "Qualified"))));

        Assert.Equal("x", error.Message);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/pipelines/3/stages",
            """{"name":"Qualified"}""");
    }
}
