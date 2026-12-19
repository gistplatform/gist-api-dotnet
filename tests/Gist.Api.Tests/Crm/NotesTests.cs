using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

public sealed class NotesTests
{
    [Fact]
    [Trait("Case", "RES-233")]
    [Trait("Operation", "contact_notes.list")]
    public async Task ContactNotesListRequestsNotesWithQueryParamsAsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"notes":[{"id":1,"body":"Called"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.ContactNotes.ListAsync(
            5,
            CrmTestSupport.Query(("page", 2), ("per_page", 10)));

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":1,"body":"Called"}""",
            handler,
            "https://api.getgist.com/contacts/5/notes?page=2&per_page=10");
        Assert.Empty(page.Pages);
    }

    [Fact]
    [Trait("Case", "RES-234")]
    [Trait("Operation", "contact_notes.list")]
    public async Task ContactNotesListRejectsNullAndDotContactId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.ListAsync(null));
        Assert.Equal("contact_id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.ListAsync("."));
        Assert.Equal("contact_id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-235")]
    [Trait("Operation", "contact_notes.find")]
    public async Task ContactNotesFindFetchesNoteAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"note":{"id":9,"body":"Called"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.ContactNotes.FindAsync(5, 9);

        Assert.Equal("""{"id":9,"body":"Called"}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/contacts/5/notes/9");
    }

    [Fact]
    [Trait("Case", "RES-236")]
    [Trait("Operation", "contact_notes.find")]
    public async Task ContactNotesFindRejectsInvalidContactIdOrId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullContact = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.FindAsync(null, 9));
        Assert.Equal("contact_id is required", nullContact.Message);

        ArgumentException dotContact = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.FindAsync(".", 9));
        Assert.Equal("contact_id is invalid", dotContact.Message);

        ArgumentException nullId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.FindAsync(5, null));
        Assert.Equal("id is required", nullId.Message);

        ArgumentException dotId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.FindAsync(5, "."));
        Assert.Equal("id is invalid", dotId.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-237")]
    [Trait("Operation", "contact_notes.create")]
    public async Task ContactNotesCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"note":{"id":9,"body":"Called"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.ContactNotes.CreateAsync(
            5,
            CrmTestSupport.Query(("body", "Called")));

        Assert.Equal("""{"id":9,"body":"Called"}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/contacts/5/notes",
            """{"body":"Called"}""");
    }

    [Fact]
    [Trait("Case", "RES-238")]
    [Trait("Operation", "contact_notes.create")]
    public async Task ContactNotesCreateRejectsNullAndDotContactId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);
        Dictionary<string, object?> attributes = CrmTestSupport.Query(("body", "Called"));

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.CreateAsync(null, attributes));
        Assert.Equal("contact_id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.CreateAsync(".", attributes));
        Assert.Equal("contact_id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-239")]
    [Trait("Operation", "contact_notes.update")]
    public async Task ContactNotesUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"note":{"id":9,"body":"Updated"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.ContactNotes.UpdateAsync(
            5,
            9,
            CrmTestSupport.Query(("body", "Updated")));

        Assert.Equal("""{"id":9,"body":"Updated"}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/contacts/5/notes/9",
            """{"body":"Updated"}""");
    }

    [Fact]
    [Trait("Case", "RES-240")]
    [Trait("Operation", "contact_notes.update")]
    public async Task ContactNotesUpdateRejectsInvalidContactIdOrId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);
        Dictionary<string, object?> attributes = CrmTestSupport.Query(("body", "Updated"));

        ArgumentException nullContact = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.UpdateAsync(null, 9, attributes));
        Assert.Equal("contact_id is required", nullContact.Message);

        ArgumentException dotContact = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.UpdateAsync(".", 9, attributes));
        Assert.Equal("contact_id is invalid", dotContact.Message);

        ArgumentException nullId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.UpdateAsync(5, null, attributes));
        Assert.Equal("id is required", nullId.Message);

        ArgumentException dotId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.UpdateAsync(5, ".", attributes));
        Assert.Equal("id is invalid", dotId.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-241")]
    [Trait("Operation", "contact_notes.delete")]
    public async Task ContactNotesDeleteDeletesNoteAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"note":{"id":9,"deleted":true}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.ContactNotes.DeleteAsync(5, 9);

        Assert.Equal("""{"id":9,"deleted":true}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/contacts/5/notes/9");
    }

    [Fact]
    [Trait("Case", "RES-242")]
    [Trait("Operation", "contact_notes.delete")]
    public async Task ContactNotesDeleteRejectsInvalidContactIdOrId()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullContact = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.DeleteAsync(null, 9));
        Assert.Equal("contact_id is required", nullContact.Message);

        ArgumentException dotContact = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.DeleteAsync(".", 9));
        Assert.Equal("contact_id is invalid", dotContact.Message);

        ArgumentException nullId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.DeleteAsync(5, null));
        Assert.Equal("id is required", nullId.Message);

        ArgumentException dotId = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.ContactNotes.DeleteAsync(5, "."));
        Assert.Equal("id is invalid", dotId.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-243")]
    [Trait("Operation", "company_notes.list")]
    public async Task CompanyNotesListRequestsNotesUnderCompanyPathAsPage()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"notes":[{"id":2,"body":"Renewal"}],"pages":{}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        Page page = await scope.Client.CompanyNotes.ListAsync(7, CrmTestSupport.Query(("page", 2)));

        CrmTestSupport.AssertSingleRecordPage(
            page,
            """{"id":2,"body":"Renewal"}""",
            handler,
            "https://api.getgist.com/companies/7/notes?page=2");
        Assert.Empty(page.Pages);
    }

    [Fact]
    [Trait("Case", "RES-244")]
    [Trait("Operation", "company_notes.create")]
    public async Task CompanyNotesCreateCreatesNoteAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            """{"note":{"id":2,"body":"Renewal"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.CompanyNotes.CreateAsync(
            7,
            CrmTestSupport.Query(("body", "Renewal")));

        Assert.Equal("""{"id":2,"body":"Renewal"}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/companies/7/notes",
            """{"body":"Renewal"}""");
    }

    [Fact]
    [Trait("Case", "RES-245")]
    [Trait("Operation", "company_notes.list")]
    public async Task CompanyNotesListNamesParentArgumentCompanyIdInValidationErrors()
    {
        var handler = new MockHttpHandler();
        using var scope = CrmTestSupport.CreateScope(handler);

        ArgumentException nullError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.CompanyNotes.ListAsync(null));
        Assert.Equal("company_id is required", nullError.Message);

        ArgumentException dotError = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.CompanyNotes.ListAsync("."));
        Assert.Equal("company_id is invalid", dotError.Message);

        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    [Trait("Case", "RES-246")]
    [Trait("Operation", "contact_notes.create")]
    public async Task ContactNotesCreateRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.ContactNotes.CreateAsync(5, CrmTestSupport.Query(("body", "Called"))));

        Assert.Equal("x", error.Message);
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            "https://api.getgist.com/contacts/5/notes",
            """{"body":"Called"}""");
    }

    [Fact]
    [Trait("Operation", "company_notes.find")]
    public async Task CompanyNotesFindFetchesNoteAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"note":{"id":9,"body":"Renewal"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.CompanyNotes.FindAsync(7, 9);

        Assert.Equal("""{"id":9,"body":"Renewal"}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Get,
            "https://api.getgist.com/companies/7/notes/9");
    }

    [Fact]
    [Trait("Operation", "company_notes.update")]
    public async Task CompanyNotesUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"note":{"id":9,"body":"Updated"}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.CompanyNotes.UpdateAsync(
            7,
            9,
            CrmTestSupport.Query(("body", "Updated")));

        Assert.Equal("""{"id":9,"body":"Updated"}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            "https://api.getgist.com/companies/7/notes/9",
            """{"body":"Updated"}""");
    }

    [Fact]
    [Trait("Operation", "company_notes.delete")]
    public async Task CompanyNotesDeleteDeletesNoteAndUnwrapsEnvelope()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"note":{"id":9,"deleted":true}}""");
        using var scope = CrmTestSupport.CreateScope(handler);

        JsonElement? note = await scope.Client.CompanyNotes.DeleteAsync(7, 9);

        Assert.Equal("""{"id":9,"deleted":true}""", note!.Value.GetRawText());
        CrmTestSupport.AssertRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Delete,
            "https://api.getgist.com/companies/7/notes/9");
    }
}
