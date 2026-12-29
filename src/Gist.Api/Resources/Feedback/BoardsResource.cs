using System.Text.Json;

namespace Gist.Api;

/// <summary>Public feedback board operations.</summary>
public sealed class BoardsResource
{
    private readonly GistClient _client;

    internal BoardsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists public boards with optional paging parameters.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/boards", query, "boards", cancellationToken);

    /// <summary>Finds a public board by id and unwraps the board envelope.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("boards", GistClient.RequireId(id)),
            envelope: "board",
            cancellationToken: cancellationToken);
}
