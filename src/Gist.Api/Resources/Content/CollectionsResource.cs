using System.Text.Json;

namespace Gist.Api;

/// <summary>Knowledge base collection operations.</summary>
public sealed class CollectionsResource
{
    private readonly GistClient _client;

    internal CollectionsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists root collections.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/collections", query, "collections", cancellationToken);

    /// <summary>Finds a collection by slug ID.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("collections", GistClient.RequireId(id));
        return _client.GetAsync(path, envelope: "collection", cancellationToken: cancellationToken);
    }

    /// <summary>Creates a collection.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/collections",
            GistClient.CopyAttributes(attributes),
            envelope: "collection",
            cancellationToken: cancellationToken);

    /// <summary>Updates a collection.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("collections", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "collection",
            cancellationToken: cancellationToken);
    }

    /// <summary>Deletes a collection.</summary>
    public Task<JsonElement?> DeleteAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("collections", GistClient.RequireId(id));
        return _client.DeleteAsync(path, expect: "message", cancellationToken: cancellationToken);
    }

    /// <summary>Lists items in a collection.</summary>
    public Task<Page> ContentsAsync(
        object? collectionId,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string path = ContentsPath(collectionId);
        return _client.GetPageAsync(path, query, "items", cancellationToken);
    }

    /// <summary>Reorders, moves or removes items in a collection.</summary>
    public Task<JsonElement?> UpdateContentsAsync(
        object? collectionId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = ContentsPath(collectionId);
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            expect: "success",
            cancellationToken: cancellationToken);
    }

    private static string ContentsPath(object? collectionId)
        => GistClient.BuildPath(
            "collections",
            GistClient.RequireId(collectionId, "collection_id"),
            "contents");
}
