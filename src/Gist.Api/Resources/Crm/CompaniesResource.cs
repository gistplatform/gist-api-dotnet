using System.Text.Json;

namespace Gist.Api;

public sealed class CompaniesResource
{
    private readonly GistClient _client;

    internal CompaniesResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        GistClient.RejectLookupParams(query, ["external_id", "domain"], "companies.find_by");
        return _client.GetPageAsync("/companies", query, "companies", cancellationToken);
    }

    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("companies", GistClient.RequireId(id));
        return _client.GetAsync(path, envelope: "company", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> FindByAsync(
        string? externalId = null,
        string? domain = null,
        CancellationToken cancellationToken = default)
    {
        RequireOptionalIdentifier("external_id", externalId);
        RequireOptionalIdentifier("domain", domain);
        if ((externalId is null) == (domain is null))
        {
            throw new ArgumentException("pass exactly one of external_id or domain");
        }

        Dictionary<string, object?> query = externalId is not null
            ? new Dictionary<string, object?>(StringComparer.Ordinal) { ["external_id"] = externalId }
            : new Dictionary<string, object?>(StringComparer.Ordinal) { ["domain"] = domain };
        return _client.GetAsync("/companies", query, envelope: "company", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        return _client.PostAsync(
            "/companies",
            GistClient.CopyAttributes(attributes),
            envelope: "company",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("companies", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "company",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> DeleteAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("companies", GistClient.RequireId(id));
        return _client.DeleteAsync(path, envelope: "company", cancellationToken: cancellationToken);
    }

    public Task<Page> ContactsAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("companies", GistClient.RequireId(id), "contacts");
        return _client.GetPageAsync(path, query, "contacts", cancellationToken);
    }

    private static void RequireOptionalIdentifier(string name, string? value)
    {
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{name} must not be blank");
        }
    }
}
