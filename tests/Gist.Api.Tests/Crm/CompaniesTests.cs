using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

public sealed class CompaniesTests
{
    [Fact]
    [Trait("Case", "RES-045")]
    [Trait("Operation", "companies.list")]
    public async Task ListRejectsSingleRecordLookupFieldsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException externalIdError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.ListAsync(CrmTestSupport.Query(("external_id", "ext-1"))));
        Assert.Equal("external_id looks up one record; use companies.find_by", externalIdError.Message);

        ArgumentException domainError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.ListAsync(CrmTestSupport.Query(("domain", "acme.com"), ("page", 2))));
        Assert.Equal("domain looks up one record; use companies.find_by", domainError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-046")]
    [Trait("Operation", "companies.list")]
    public async Task ListRequestsQueryParamsAndReturnsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"companies":[{"id":1,"name":"Acme"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.Companies.ListAsync(CrmTestSupport.Query(("page", 2), ("per_page", 10)));

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":1,"name":"Acme"}""",
            handler,
            "https://api.getgist.com/companies?page=2&per_page=10");
        Assert.Empty(page.Pages);
        Assert.False(page.HasNextPage);
    }

    [Fact]
    [Trait("Case", "RES-047")]
    [Trait("Operation", "companies.find")]
    public async Task FindFetchesCompanyByIdAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"company":{"id":5,"name":"Acme"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? company = await scope.Client.Companies.FindAsync(5);

        Assert.Equal("""{"id":5,"name":"Acme"}""", company!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/companies/5");
    }

    [Fact]
    [Trait("Case", "RES-048")]
    [Trait("Operation", "companies.find")]
    public async Task FindRejectsNullAndBlankIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindAsync(null));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindAsync(""));
        Assert.Equal("id is required", blankError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-049")]
    [Trait("Operation", "companies.find")]
    public async Task FindRejectsDotPathIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindAsync("."));
        Assert.Equal("id is invalid", dotError.Message);

        ArgumentException doubleDotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindAsync(".."));
        Assert.Equal("id is invalid", doubleDotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-050")]
    [Trait("Operation", "companies.find_by")]
    public async Task FindByRaisesNotFoundWhenNoCompanyMatches()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.NotFound,
            """{"errors":[{"code":"not_found","message":"Couldn't find Company"}]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.Companies.FindByAsync(externalId: "missing"));

        Assert.Equal("Couldn't find Company", error.Message);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/companies?external_id=missing");
    }

    [Fact]
    [Trait("Case", "RES-051")]
    [Trait("Operation", "companies.find_by")]
    public async Task FindByFindsCompanyByExternalId()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"company":{"id":7,"external_id":"ext-1"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? company = await scope.Client.Companies.FindByAsync(externalId: "ext-1");

        Assert.Equal("""{"id":7,"external_id":"ext-1"}""", company!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/companies?external_id=ext-1");
    }

    [Fact]
    [Trait("Case", "RES-052")]
    [Trait("Operation", "companies.find_by")]
    public async Task FindByFindsCompanyByPercentEncodedDomain()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"company":{"id":7,"domain":"acme+test.com"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? company = await scope.Client.Companies.FindByAsync(domain: "acme+test.com");

        Assert.Equal("""{"id":7,"domain":"acme+test.com"}""", company!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/companies?domain=acme%2Btest.com");
    }

    [Fact]
    [Trait("Case", "RES-053")]
    [Trait("Operation", "companies.find_by")]
    public async Task FindByRequiresExactlyOneOfExternalIdOrDomain()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException neitherError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindByAsync());
        Assert.Equal("pass exactly one of external_id or domain", neitherError.Message);

        ArgumentException bothError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindByAsync(externalId: "ext-1", domain: "acme.com"));
        Assert.Equal("pass exactly one of external_id or domain", bothError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-054")]
    [Trait("Operation", "companies.find_by")]
    public async Task FindByRejectsPresentButBlankIdentifiers()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException blankExternalId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindByAsync(externalId: ""));
        Assert.Equal("external_id must not be blank", blankExternalId.Message);

        ArgumentException whitespaceExternalId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindByAsync(externalId: " ", domain: "acme.com"));
        Assert.Equal("external_id must not be blank", whitespaceExternalId.Message);

        ArgumentException blankDomain = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindByAsync(domain: "  "));
        Assert.Equal("domain must not be blank", blankDomain.Message);

        ArgumentException whitespaceDomain = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.FindByAsync(externalId: "ext-1", domain: ""));
        Assert.Equal("domain must not be blank", whitespaceDomain.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-055")]
    [Trait("Operation", "companies.create")]
    public async Task CreatePostsAttributesAndUnwrapsCompanyEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"company":{"id":9,"name":"Acme"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? company = await scope.Client.Companies.CreateAsync(CrmTestSupport.Query(("name", "Acme")));

        Assert.Equal("""{"id":9,"name":"Acme"}""", company!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/companies",
            """{"name":"Acme"}""");
    }

    [Fact]
    [Trait("Case", "RES-056")]
    [Trait("Operation", "companies.create")]
    public async Task CreateSendsSameBodyForPositionalStringKeyedMap()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"company":{"id":9,"name":"Acme"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? company = await scope.Client.Companies.CreateAsync(new Dictionary<string, object?>
        {
            ["name"] = "Acme",
        });

        Assert.Equal("""{"id":9,"name":"Acme"}""", company!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/companies",
            """{"name":"Acme"}""");
    }

    [Fact]
    [Trait("Case", "RES-057")]
    [Trait("Operation", "companies.create")]
    public async Task CreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Companies.CreateAsync(CrmTestSupport.Query(("name", "Acme"))));

        Assert.Equal("x", error.Message);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/companies",
            """{"name":"Acme"}""");
    }

    [Fact]
    [Trait("Case", "RES-058")]
    [Trait("Operation", "companies.update")]
    public async Task UpdatePatchesJsonAttributesAndUnwrapsCompanyEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"company":{"id":5,"name":"Renamed"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? company = await scope.Client.Companies.UpdateAsync(
            5,
            CrmTestSupport.Query(("name", "Renamed")));

        Assert.Equal("""{"id":5,"name":"Renamed"}""", company!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/companies/5",
            """{"name":"Renamed"}""");
    }

    [Fact]
    [Trait("Case", "RES-059")]
    [Trait("Operation", "companies.update")]
    public async Task UpdateRejectsNullBlankAndDotPathIds()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);
        Dictionary<string, object?> attributes = CrmTestSupport.Query(("name", "A"));

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.UpdateAsync(null, attributes));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.UpdateAsync("", attributes));
        Assert.Equal("id is required", blankError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.UpdateAsync(".", attributes));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-060")]
    [Trait("Operation", "companies.delete")]
    public async Task DeleteCompanyByIdAndUnwrapsCompanyEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"company":{"id":5,"deleted":true}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? company = await scope.Client.Companies.DeleteAsync(5);

        Assert.Equal("""{"id":5,"deleted":true}""", company!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/companies/5");
    }

    [Fact]
    [Trait("Case", "RES-061")]
    [Trait("Operation", "companies.delete")]
    public async Task DeleteRejectsNullBlankAndDotPathIds()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.DeleteAsync(null));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.DeleteAsync(""));
        Assert.Equal("id is required", blankError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.DeleteAsync("."));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-062")]
    [Trait("Operation", "companies.contacts")]
    public async Task ContactsFetchesCompanyContactsWithQueryParamsAsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"contacts":[{"id":11,"email":"a@example.com"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.Companies.ContactsAsync(5, CrmTestSupport.Query(("page", 2)));

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":11,"email":"a@example.com"}""",
            handler,
            "https://api.getgist.com/companies/5/contacts?page=2");
        Assert.Empty(page.Pages);
    }

    [Fact]
    [Trait("Case", "RES-063")]
    [Trait("Operation", "companies.contacts")]
    public async Task ContactsRejectsNullBlankAndDotCompanyIds()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.ContactsAsync(null));
        Assert.Equal("id is required", nullError.Message);

        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.ContactsAsync(""));
        Assert.Equal("id is required", blankError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Companies.ContactsAsync("."));
        Assert.Equal("id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }
}
