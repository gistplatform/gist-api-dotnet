using System.Text.Json;

namespace Gist.Api;

public sealed class DealsResource
{
    private readonly GistClient _client;

    internal DealsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        GistClient.RejectLookupParams(query, ["external_id"], "deals.find_by");
        return _client.GetPageAsync("/deals", query, "deals", cancellationToken);
    }

    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("deals", GistClient.RequireId(id));
        return _client.GetAsync(path, envelope: "deal", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> FindByAsync(
        object? externalId = null,
        CancellationToken cancellationToken = default)
    {
        object present = GistClient.RequirePresent("external_id", externalId);
        var query = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["external_id"] = present,
        };
        return _client.GetAsync("/deals", query, envelope: "deal", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        return _client.PostAsync(
            "/deals",
            GistClient.CopyAttributes(attributes),
            envelope: "deal",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("deals", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "deal",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> DeleteAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("deals", GistClient.RequireId(id));
        return _client.DeleteAsync(path, envelope: "deal", cancellationToken: cancellationToken);
    }
}
