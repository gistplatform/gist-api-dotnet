using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

public sealed class CompanyPropertiesTests
{
    [Fact]
    [Trait("Case", "RES-064")]
    [Trait("Operation", "company_properties.list")]
    public async Task ListRequestsPropertiesAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"company_properties":[{"id":1,"name":"Industry"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.CompanyProperties.ListAsync();

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":1,"name":"Industry"}""",
            handler,
            "https://api.getgist.com/company_properties");
        Assert.Empty(page.Pages);
    }

    [Fact]
    [Trait("Case", "RES-065")]
    [Trait("Operation", "company_properties.create")]
    public async Task CreatePostsAttributesAndUnwrapsCompanyPropertyEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"company_property":{"id":9,"name":"Industry"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? property = await scope.Client.CompanyProperties.CreateAsync(
            CrmTestSupport.Query(("name", "Industry")));

        Assert.Equal("""{"id":9,"name":"Industry"}""", property!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/company_properties",
            """{"name":"Industry"}""");
    }

    [Fact]
    [Trait("Case", "RES-066")]
    [Trait("Operation", "company_properties.create")]
    public async Task CreateSendsSameBodyForPositionalStringKeyedMap()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"company_property":{"id":9,"name":"Industry"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? property = await scope.Client.CompanyProperties.CreateAsync(
            new Dictionary<string, object?> { ["name"] = "Industry" });

        Assert.Equal("""{"id":9,"name":"Industry"}""", property!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/company_properties",
            """{"name":"Industry"}""");
    }

    [Fact]
    [Trait("Case", "RES-067")]
    [Trait("Operation", "company_properties.create")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.CompanyProperties.CreateAsync(CrmTestSupport.Query(("name", "Industry"))));

        Assert.Equal("x", error.Message);
        Assert.Equal(1, handler.RequestCount);
    }
}
