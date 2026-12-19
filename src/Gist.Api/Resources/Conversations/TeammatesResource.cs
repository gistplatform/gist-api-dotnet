using System.Text.Json;

namespace Gist.Api;

public sealed class TeammatesResource
{
    private readonly GistClient _client;

    internal TeammatesResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/teammates", null, "teammates", cancellationToken);

    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("teammates", GistClient.RequireId(id)),
            envelope: "teammate",
            cancellationToken: cancellationToken);

    public Task<JsonElement?> FindByAsync(string? email, CancellationToken cancellationToken = default)
    {
        GistClient.RequirePresent("email", email);
        var query = new Dictionary<string, object?> { ["email"] = email };
        return _client.GetAsync(
            "/teammates",
            query: query,
            envelope: "teammate",
            cancellationToken: cancellationToken);
    }
}
