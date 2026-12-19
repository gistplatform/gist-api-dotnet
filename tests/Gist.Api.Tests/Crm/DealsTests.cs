using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

public sealed class DealsTests
{
    [Fact]
    [Trait("Case", "RES-135")]
    [Trait("Operation", "deals.list")]
    public async Task ListRejectsExternalIdLookupBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.ListAsync(CrmTestSupport.Query(("external_id", "ext-1"), ("status", "open"))));

        Assert.Equal("external_id looks up one record; use deals.find_by", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-136")]
    [Trait("Operation", "deals.list")]
    public async Task ListRequestsFilterParamsAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"deals":[{"id":1,"name":"Acme"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.Deals.ListAsync(CrmTestSupport.Query(
            ("pipeline_id", 3),
            ("stage_id", 7),
            ("status", "open"),
            ("contact_id", 5)));

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":1,"name":"Acme"}""",
            handler,
            "https://api.getgist.com/deals?pipeline_id=3&stage_id=7&status=open&contact_id=5");
        Assert.Empty(page.Pages);
    }

    [Fact]
    [Trait("Case", "RES-137")]
    [Trait("Operation", "deals.find")]
    public async Task FindFetchesDealByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"deal":{"id":11,"name":"Acme"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? deal = await scope.Client.Deals.FindAsync(11);

        Assert.Equal("""{"id":11,"name":"Acme"}""", deal!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/deals/11");
    }

    [Fact]
    [Trait("Case", "RES-138")]
    [Trait("Operation", "deals.find")]
    public async Task FindRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.FindAsync(null));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.FindAsync("."));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-139")]
    [Trait("Operation", "deals.find_by")]
    public async Task FindByRaisesNotFoundWhenNoDealMatches()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.NotFound,
            """{"errors":[{"code":"not_found","message":"Couldn't find Deal"}]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Deals.FindByAsync(externalId: "missing"));

        Assert.Equal("Couldn't find Deal", error.Message);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/deals?external_id=missing");
    }

    [Fact]
    [Trait("Case", "RES-140")]
    [Trait("Operation", "deals.find_by")]
    public async Task FindByFetchesDealByExternalIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"deal":{"id":11,"external_id":"ext-1"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? deal = await scope.Client.Deals.FindByAsync(externalId: "ext-1");

        Assert.Equal("""{"id":11,"external_id":"ext-1"}""", deal!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/deals?external_id=ext-1");
    }

    [Fact]
    [Trait("Case", "RES-141")]
    [Trait("Operation", "deals.find_by")]
    public async Task FindByRejectsBlankExternalIdBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException emptyError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.FindByAsync(externalId: ""));
        Assert.Equal("external_id must not be blank", emptyError.Message);

        ArgumentException whitespaceError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.FindByAsync(externalId: " "));
        Assert.Equal("external_id must not be blank", whitespaceError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-142")]
    [Trait("Operation", "deals.create")]
    public async Task CreatePostsAttributesAndUnwrapsDealEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"deal":{"id":11,"name":"Acme"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? deal = await scope.Client.Deals.CreateAsync(
            CrmTestSupport.Query(("name", "Acme"), ("pipeline_id", 3)));

        Assert.Equal("""{"id":11,"name":"Acme"}""", deal!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/deals",
            """{"name":"Acme","pipeline_id":3}""");
    }

    [Fact]
    [Trait("Case", "RES-143")]
    [Trait("Operation", "deals.update")]
    public async Task UpdatePatchesAttributesAndUnwrapsDealEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"deal":{"id":11,"status":"won"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? deal = await scope.Client.Deals.UpdateAsync(
            11,
            CrmTestSupport.Query(("status", "won")));

        Assert.Equal("""{"id":11,"status":"won"}""", deal!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/deals/11",
            """{"status":"won"}""");
    }

    [Fact]
    [Trait("Case", "RES-144")]
    [Trait("Operation", "deals.update")]
    public async Task UpdateRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);
        Dictionary<string, object?> attributes = CrmTestSupport.Query(("status", "won"));

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.UpdateAsync(null, attributes));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.UpdateAsync(".", attributes));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-145")]
    [Trait("Operation", "deals.delete")]
    public async Task DeleteDeletesDealByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"deal":{"id":11,"deleted":true}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? deal = await scope.Client.Deals.DeleteAsync(11);

        Assert.Equal("""{"id":11,"deleted":true}""", deal!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/deals/11");
    }

    [Fact]
    [Trait("Case", "RES-146")]
    [Trait("Operation", "deals.delete")]
    public async Task DeleteRejectsNullAndDotIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.DeleteAsync(null));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Deals.DeleteAsync("."));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-147")]
    [Trait("Operation", "deals.create")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Deals.CreateAsync(CrmTestSupport.Query(("name", "Acme"))));

        Assert.Equal("x", error.Message);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/deals",
            """{"name":"Acme"}""");
    }
}
