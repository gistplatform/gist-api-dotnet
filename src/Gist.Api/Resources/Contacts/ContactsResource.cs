using System.Collections;
using System.Text.Json;

namespace Gist.Api;

public sealed class ContactsResource
{
    private readonly GistClient _client;

    internal ContactsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/contacts", query, "contacts", cancellationToken);

    public async Task<JsonElement?> FindAsync(object id, CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("contacts", validatedId),
            envelope: "contact",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> FindByAsync(
        string? email = null,
        object? userId = null,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, object?> query = IdentifierQuery(email, userId);
        return await _client.GetAsync(
            "/contacts",
            query,
            envelope: "contact",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        return await _client.PostAsync(
            "/contacts",
            GistClient.CopyAttributes(attributes),
            envelope: "contact",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> DeleteAsync(object id, CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return await _client.DeleteAsync(
            GistClient.BuildPath("contacts", validatedId),
            envelope: "contact",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> DeleteByAsync(
        string? email = null,
        object? userId = null,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, object?> query = IdentifierQuery(email, userId);
        return await _client.DeleteAsync(
            "/contacts",
            query,
            envelope: "contact",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> BatchCreateAsync(object? contacts, CancellationToken cancellationToken = default)
    {
        bool isArray = contacts is JsonElement element
            ? element.ValueKind == JsonValueKind.Array
            : contacts is IEnumerable and not string and not IDictionary;
        if (!isArray)
        {
            throw new ArgumentException("contacts must be an array");
        }

        var body = new Dictionary<string, object?> { ["contacts"] = contacts };
        return await _client.PostAsync(
            "/contacts/batch",
            body,
            expect: "batch_id",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> BatchStatusAsync(object batchId, CancellationToken cancellationToken = default)
    {
        string validatedBatchId = GistClient.RequireId(batchId, "batch_id");
        return await _client.GetAsync(
            GistClient.BuildPath("contacts", "batch", validatedBatchId),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public Task<Page> CompaniesAsync(object contactId, CancellationToken cancellationToken = default)
    {
        string validatedContactId = GistClient.RequireId(contactId, "contact_id");
        return _client.GetPageAsync(
            GistClient.BuildPath("contacts", validatedContactId, "companies"),
            null,
            "companies",
            cancellationToken);
    }

    public async Task<JsonElement?> AddCompanyAsync(
        object contactId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string validatedContactId = GistClient.RequireId(contactId, "contact_id");
        return await _client.PostAsync(
            GistClient.BuildPath("contacts", validatedContactId, "companies"),
            GistClient.CopyAttributes(attributes),
            envelope: "company",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> RemoveCompanyAsync(
        object contactId,
        object companyId,
        CancellationToken cancellationToken = default)
    {
        string validatedContactId = GistClient.RequireId(contactId, "contact_id");
        string validatedCompanyId = GistClient.RequireId(companyId, "company_id");
        return await _client.DeleteAsync(
            GistClient.BuildPath("contacts", validatedContactId, "companies", validatedCompanyId),
            envelope: "company",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static Dictionary<string, object?> IdentifierQuery(string? email, object? userId)
    {
        RequireIdentifier("email", email);
        RequireIdentifier("user_id", userId);
        bool hasEmail = email is not null;
        bool hasUserId = userId is not null;
        if (hasEmail == hasUserId)
        {
            throw new ArgumentException("pass exactly one of email or user_id");
        }

        return hasEmail
            ? new Dictionary<string, object?> { ["email"] = email }
            : new Dictionary<string, object?> { ["user_id"] = userId };
    }

    private static void RequireIdentifier(string name, object? value)
    {
        if (value is string text && string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException($"{name} must not be blank");
        }
    }
}
