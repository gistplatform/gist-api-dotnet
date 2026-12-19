using System.Text.Json;

namespace Gist.Api;

public sealed class TeamsResource
{
    private readonly GistClient _client;

    internal TeamsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/teams", null, "teams", cancellationToken);

    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("teams", GistClient.RequireId(id)),
            envelope: "team",
            cancellationToken: cancellationToken);
}
