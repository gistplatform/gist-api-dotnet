using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Contacts;

public sealed class ContactsResourceTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient()
        => TestClientFactory.Create();

    [Fact]
    [Trait("Case", "RES-068")]
    [Trait("Operation", "contacts.list")]
    public async Task ContactsListRequestsQueryParamsAndReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"contacts":[{"id":1,"email":"a@example.com"}],"pages":{}}""");

        Page page = await client.Contacts.ListAsync(new Dictionary<string, object?> { ["page"] = 2, ["per_page"] = 10 });

        Assert.Single(page);
        Assert.Equal("""{"id":1,"email":"a@example.com"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/contacts?page=2&per_page=10", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-069")]
    [Trait("Operation", "contacts.find")]
    public async Task ContactsFindFetchesByIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":5,"email":"a@example.com"}}""");

        JsonElement? contact = await client.Contacts.FindAsync(5);

        Assert.Equal("""{"id":5,"email":"a@example.com"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/contacts/5", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-070")]
    [Trait("Operation", "contacts.find")]
    public async Task ContactsFindRejectsNullAndBlankIdsBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.FindAsync(null!));
        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.FindAsync(""));

        Assert.Equal("id is required", nullError.Message);
        Assert.Equal("id is required", blankError.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-071")]
    [Trait("Operation", "contacts.find")]
    public async Task ContactsFindRaisesNotFoundOn404()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.NotFound,
            """{"errors":[{"code":"not_found","message":"Contact not found"}]}""");

        NotFoundException error = await Assert.ThrowsAsync<NotFoundException>(() => client.Contacts.FindAsync(404));

        Assert.Equal("Contact not found", error.Message);
        Assert.Equal(404, error.Status);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "RES-072")]
    [Trait("Operation", "contacts.find")]
    public async Task ContactsFindPercentEncodesSpacesInId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":"a b"}}""");

        JsonElement? contact = await client.Contacts.FindAsync("a b");

        Assert.Equal("""{"id":"a b"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.getgist.com/contacts/a%20b", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-073")]
    [Trait("Operation", "contacts.find")]
    public async Task ContactsFindPercentEncodesSlashesInId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":"a/b"}}""");

        JsonElement? contact = await client.Contacts.FindAsync("a/b");

        Assert.Equal("""{"id":"a/b"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.getgist.com/contacts/a%2Fb", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-074")]
    [Trait("Operation", "contacts.find_by")]
    public async Task ContactsFindByFindsByEmailWithPercentEncodedQuery()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":7,"email":"a+b@example.com"}}""");

        JsonElement? contact = await client.Contacts.FindByAsync(email: "a+b@example.com");

        Assert.Equal("""{"id":7,"email":"a+b@example.com"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/contacts?email=a%2Bb%40example.com", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-075")]
    [Trait("Operation", "contacts.find_by")]
    public async Task ContactsFindByFindsByUserId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":7,"user_id":"42"}}""");

        JsonElement? contact = await client.Contacts.FindByAsync(userId: 42);

        Assert.Equal("""{"id":7,"user_id":"42"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.getgist.com/contacts?user_id=42", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-076")]
    [Trait("Operation", "contacts.find_by")]
    public async Task ContactsFindByRequiresExactlyOneOfEmailOrUserId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException neither = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.FindByAsync());
        ArgumentException both = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.FindByAsync(email: "a@example.com", userId: 42));

        Assert.Equal("pass exactly one of email or user_id", neither.Message);
        Assert.Equal("pass exactly one of email or user_id", both.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-077")]
    [Trait("Operation", "contacts.find_by")]
    public async Task ContactsFindByRejectsPresentButBlankIdentifiers()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException blankEmail = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.FindByAsync(email: ""));
        ArgumentException blankEmailWithUserId = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.FindByAsync(email: "", userId: 7));
        ArgumentException blankUserId = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.FindByAsync(userId: "  "));

        Assert.Equal("email must not be blank", blankEmail.Message);
        Assert.Equal("email must not be blank", blankEmailWithUserId.Message);
        Assert.Equal("user_id must not be blank", blankUserId.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-078")]
    [Trait("Operation", "contacts.create")]
    public async Task ContactsCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"contact":{"id":9,"email":"x@example.com"}}""");

        JsonElement? contact = await client.Contacts.CreateAsync(
            new Dictionary<string, object?> { ["email"] = "x@example.com" });

        Assert.Equal("""{"id":9,"email":"x@example.com"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/contacts", request.OriginalString);
        Assert.Equal("""{"email":"x@example.com"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "RES-079")]
    [Trait("Operation", "contacts.create")]
    public async Task ContactsCreateSendsSameBodyForDictionaryMap()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"contact":{"id":9,"email":"x@example.com"}}""");

        var attributes = new Dictionary<string, object?> { ["email"] = "x@example.com" };
        JsonElement? contact = await client.Contacts.CreateAsync(attributes);

        Assert.Equal("""{"id":9,"email":"x@example.com"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("""{"email":"x@example.com"}""", request.BodyText);
    }

    [Fact]
    // C# callers supply one dictionary, with any key overrides resolved before the call.
    [Trait("Case", "RES-080")]
    [Trait("Operation", "contacts.create")]
    public async Task ContactsCreatePreservesFinalAttributeValue()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"contact":{"id":9,"name":"B"}}""");

        JsonElement? contact = await client.Contacts.CreateAsync(new Dictionary<string, object?> { ["name"] = "B" });

        Assert.Equal("""{"id":9,"name":"B"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("""{"name":"B"}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-081")]
    [Trait("Operation", "contacts.delete")]
    public async Task ContactsDeleteDeletesByIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":5,"deleted":true}}""");

        JsonElement? contact = await client.Contacts.DeleteAsync(5);

        Assert.Equal("""{"id":5,"deleted":true}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/contacts/5", request.OriginalString);
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "RES-082")]
    [Trait("Operation", "contacts.delete")]
    public async Task ContactsDeleteRejectsNullIdBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.DeleteAsync(null!));

        Assert.Equal("id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-083")]
    [Trait("Operation", "contacts.delete")]
    public async Task ContactsDeleteRejectsDotPathIdsBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException doubleDot = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.DeleteAsync(".."));
        ArgumentException dot = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.DeleteAsync("."));

        Assert.Equal("id is invalid", doubleDot.Message);
        Assert.Equal("id is invalid", dot.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-084")]
    [Trait("Operation", "contacts.delete_by")]
    public async Task ContactsDeleteByDeletesByEmailWithNoBodyAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":7,"email":"a+b@example.com"}}""");

        JsonElement? contact = await client.Contacts.DeleteByAsync(email: "a+b@example.com");

        Assert.Equal("""{"id":7,"email":"a+b@example.com"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/contacts?email=a%2Bb%40example.com", request.OriginalString);
        Assert.Empty(request.Body);
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "RES-085")]
    [Trait("Operation", "contacts.delete_by")]
    public async Task ContactsDeleteByDeletesByUserIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":7,"user_id":"42"}}""");

        JsonElement? contact = await client.Contacts.DeleteByAsync(userId: 42);

        Assert.Equal("""{"id":7,"user_id":"42"}""", contact!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/contacts?user_id=42", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-086")]
    [Trait("Operation", "contacts.delete_by")]
    public async Task ContactsDeleteByRequiresExactlyOneOfEmailOrUserId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException neither = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.DeleteByAsync());
        ArgumentException both = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.DeleteByAsync(email: "a@example.com", userId: 42));

        Assert.Equal("pass exactly one of email or user_id", neither.Message);
        Assert.Equal("pass exactly one of email or user_id", both.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-087")]
    [Trait("Operation", "contacts.delete_by")]
    public async Task ContactsDeleteByRejectsPresentButBlankIdentifiers()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException blankEmail = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.DeleteByAsync(email: ""));
        ArgumentException blankEmailWithUserId = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.DeleteByAsync(userId: 7, email: " "));
        ArgumentException blankUserId = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.DeleteByAsync(userId: " "));

        Assert.Equal("email must not be blank", blankEmail.Message);
        Assert.Equal("email must not be blank", blankEmailWithUserId.Message);
        Assert.Equal("user_id must not be blank", blankUserId.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-088")]
    [Trait("Operation", "contacts.batch_create")]
    public async Task ContactsBatchCreatePostsContactsArrayAndReturnsWholeBody()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"batch_id":"batch-1","status":"queued"}""");
        var contacts = new object?[]
        {
            new Dictionary<string, object?> { ["email"] = "a@example.com" },
            new Dictionary<string, object?> { ["email"] = "b@example.com" },
        };

        JsonElement? result = await client.Contacts.BatchCreateAsync(contacts);

        Assert.Equal("""{"batch_id":"batch-1","status":"queued"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/contacts/batch", request.OriginalString);
        Assert.Equal(
            """{"contacts":[{"email":"a@example.com"},{"email":"b@example.com"}]}""",
            request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-089")]
    [Trait("Operation", "contacts.batch_create")]
    public async Task ContactsBatchCreateRejectsNonArrayContactsBeforeIo()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.BatchCreateAsync("x"));

        Assert.Equal("contacts must be an array", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-090")]
    [Trait("Operation", "contacts.batch_status")]
    public async Task ContactsBatchStatusFetchesBatchStatusAndReturnsWholeBody()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"batch_id":"batch-1","status":"complete"}""");

        JsonElement? result = await client.Contacts.BatchStatusAsync("batch-1");

        Assert.Equal("""{"batch_id":"batch-1","status":"complete"}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/contacts/batch/batch-1", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-091")]
    [Trait("Operation", "contacts.batch_status")]
    public async Task ContactsBatchStatusRejectsMissingBatchId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.BatchStatusAsync(null!));

        Assert.Equal("batch_id is required", error.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-092")]
    [Trait("Operation", "contacts.companies")]
    public async Task ContactsCompaniesFetchesContactCompaniesAndReturnsPage()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"companies":[{"id":21,"name":"Acme"}],"pages":{}}""");

        Page page = await client.Contacts.CompaniesAsync(5);

        Assert.Single(page);
        Assert.Equal("""{"id":21,"name":"Acme"}""", page.Records[0].GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/contacts/5/companies", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-093")]
    [Trait("Operation", "contacts.companies")]
    public async Task ContactsCompaniesRejectsInvalidContactId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.CompaniesAsync(null!));
        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.CompaniesAsync(""));
        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(() => client.Contacts.CompaniesAsync("."));

        Assert.Equal("contact_id is required", nullError.Message);
        Assert.Equal("contact_id is required", blankError.Message);
        Assert.Equal("contact_id is invalid", dotError.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-094")]
    [Trait("Operation", "contacts.add_company")]
    public async Task ContactsAddCompanyPostsCompanyIdAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"company":{"id":21,"name":"Acme"}}""");

        JsonElement? company = await client.Contacts.AddCompanyAsync(
            5,
            new Dictionary<string, object?> { ["id"] = 21 });

        Assert.Equal("""{"id":21,"name":"Acme"}""", company!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/contacts/5/companies", request.OriginalString);
        Assert.Equal("""{"id":21}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-095")]
    [Trait("Operation", "contacts.add_company")]
    public async Task ContactsAddCompanyPostsExternalIdAttribute()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"company":{"id":21,"external_id":"ext-1"}}""");

        JsonElement? company = await client.Contacts.AddCompanyAsync(
            5,
            new Dictionary<string, object?> { ["external_id"] = "ext-1" });

        Assert.Equal("""{"id":21,"external_id":"ext-1"}""", company!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("""{"external_id":"ext-1"}""", request.BodyText);
    }

    [Fact]
    [Trait("Case", "RES-096")]
    [Trait("Operation", "contacts.add_company")]
    public async Task ContactsAddCompanyRejectsInvalidContactId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        var attributes = new Dictionary<string, object?> { ["id"] = 21 };

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.AddCompanyAsync(null!, attributes));
        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.AddCompanyAsync("", attributes));
        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.AddCompanyAsync(".", attributes));

        Assert.Equal("contact_id is required", nullError.Message);
        Assert.Equal("contact_id is required", blankError.Message);
        Assert.Equal("contact_id is invalid", dotError.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-097")]
    [Trait("Operation", "contacts.add_company")]
    public async Task ContactsAddCompanyRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Contacts.AddCompanyAsync(5, new Dictionary<string, object?> { ["id"] = 21 }));

        Assert.Equal("x", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "RES-098")]
    [Trait("Operation", "contacts.remove_company")]
    public async Task ContactsRemoveCompanyDeletesLinkAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"company":{"id":21,"deleted":true}}""");

        JsonElement? company = await client.Contacts.RemoveCompanyAsync(5, 21);

        Assert.Equal("""{"id":21,"deleted":true}""", company!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/contacts/5/companies/21", request.OriginalString);
    }

    [Fact]
    [Trait("Case", "RES-099")]
    [Trait("Operation", "contacts.remove_company")]
    public async Task ContactsRemoveCompanyRejectsInvalidContactId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.RemoveCompanyAsync(null!, 21));
        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.RemoveCompanyAsync("", 21));
        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.RemoveCompanyAsync(".", 21));

        Assert.Equal("contact_id is required", nullError.Message);
        Assert.Equal("contact_id is required", blankError.Message);
        Assert.Equal("contact_id is invalid", dotError.Message);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-100")]
    [Trait("Operation", "contacts.remove_company")]
    public async Task ContactsRemoveCompanyRejectsInvalidCompanyId()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.RemoveCompanyAsync(5, null!));
        ArgumentException blankError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.RemoveCompanyAsync(5, ""));
        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => client.Contacts.RemoveCompanyAsync(5, "."));

        Assert.Equal("company_id is required", nullError.Message);
        Assert.Equal("company_id is required", blankError.Message);
        Assert.Equal("company_id is invalid", dotError.Message);
        Assert.Equal(0, handler.RequestCount);
    }
}
