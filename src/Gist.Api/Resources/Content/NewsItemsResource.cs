using System.Text.Json;

namespace Gist.Api;

/// <summary>News center item operations.</summary>
public sealed class NewsItemsResource
{
    private readonly GistClient _client;

    internal NewsItemsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists items for a news center.</summary>
    public Task<Page> ListAsync(
        object? newsCenterId,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string path = ItemsPath(newsCenterId);
        return _client.GetPageAsync(path, query, "news_items", cancellationToken);
    }

    /// <summary>Finds a news item.</summary>
    public Task<JsonElement?> FindAsync(
        object? newsCenterId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string path = ItemPath(newsCenterId, id);
        return _client.GetAsync(path, envelope: "news_item", cancellationToken: cancellationToken);
    }

    /// <summary>Creates a news item.</summary>
    public Task<JsonElement?> CreateAsync(
        object? newsCenterId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = ItemsPath(newsCenterId);
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "news_item",
            cancellationToken: cancellationToken);
    }

    /// <summary>Updates a news item.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? newsCenterId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = ItemPath(newsCenterId, id);
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "news_item",
            cancellationToken: cancellationToken);
    }

    /// <summary>Deletes a news item.</summary>
    public Task<JsonElement?> DeleteAsync(
        object? newsCenterId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string path = ItemPath(newsCenterId, id);
        return _client.DeleteAsync(path, expect: "message", cancellationToken: cancellationToken);
    }

    /// <summary>Previews shipping ordered ideas in a news center without publishing and unwraps the preview envelope.</summary>
    public Task<JsonElement?> ShippingPreviewAsync(
        object? newsCenterId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath(
            "news_centers",
            GistClient.RequireId(newsCenterId, "news_center_id"),
            "news_items",
            "shipping_preview");
        Dictionary<string, object?> body = GistClient.CopyAttributes(attributes);
        if (body.ContainsKey("shipping_review"))
        {
            throw new ArgumentException("shipping_review is not accepted");
        }

        return _client.PostAsync(path, body, envelope: "preview", cancellationToken: cancellationToken);
    }

    private static string ItemsPath(object? newsCenterId)
        => GistClient.BuildPath(
            "news_centers",
            GistClient.RequireId(newsCenterId, "news_center_id"),
            "news_items");

    private static string ItemPath(object? newsCenterId, object? id)
    {
        string center = GistClient.RequireId(newsCenterId, "news_center_id");
        string item = GistClient.RequireId(id);
        return GistClient.BuildPath("news_centers", center, "news_items", item);
    }
}
