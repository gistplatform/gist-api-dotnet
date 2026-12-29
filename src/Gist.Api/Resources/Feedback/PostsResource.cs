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

    /// <summary>Previews publication of a versioned status and unwraps the preview envelope.</summary>
    public Task<JsonElement?> PreviewAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("posts", GistClient.RequireId(id), "preview");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "preview",
            cancellationToken: cancellationToken);
    }

    /// <summary>Publishes the caller-reviewed version and unwraps the post envelope.</summary>
    public Task<JsonElement?> PublishAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("posts", GistClient.RequireId(id), "publish");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "post",
            cancellationToken: cancellationToken);
    }

    /// <summary>Unpublishes an explicitly versioned post and unwraps the post envelope.</summary>
    public Task<JsonElement?> UnpublishAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("posts", GistClient.RequireId(id), "unpublish");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "post",
            cancellationToken: cancellationToken);
    }

    /// <summary>Previews a versioned status change and unwraps the preview envelope.</summary>
    public Task<JsonElement?> StatusPreviewAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("posts", GistClient.RequireId(id), "status_preview");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "preview",
            cancellationToken: cancellationToken);
    }

    /// <summary>Applies the caller-reviewed status change and unwraps the post envelope.</summary>
    public Task<JsonElement?> ChangeStatusAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("posts", GistClient.RequireId(id), "change_status");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "post",
            cancellationToken: cancellationToken);
    }
}
