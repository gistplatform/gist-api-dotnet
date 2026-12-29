using System.Text.Json;

namespace Gist.Api;

/// <summary>Private feedback post operations.</summary>
public sealed class PostsResource
{
    private readonly GistClient _client;

    internal PostsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists private posts with optional state, idea and paging filters.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/posts", query, "posts", cancellationToken);

    /// <summary>Finds a private post by id and unwraps the post envelope.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("posts", GistClient.RequireId(id)),
            envelope: "post",
            cancellationToken: cancellationToken);

    /// <summary>Creates a draft post from flat attributes and unwraps the post envelope.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/posts",
            GistClient.CopyAttributes(attributes),
            envelope: "post",
            cancellationToken: cancellationToken);

    /// <summary>Updates a draft post from flat attributes and unwraps the post envelope.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("posts", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "post",
            cancellationToken: cancellationToken);
    }
}
