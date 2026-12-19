using System.Text.Json;

namespace Gist.Api;

/// <summary>Knowledge base article operations.</summary>
public sealed class ArticlesResource
{
    private readonly GistClient _client;

    internal ArticlesResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists articles.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/articles", query, "articles", cancellationToken);

    /// <summary>Finds an article by slug ID.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("articles", GistClient.RequireId(id));
        return _client.GetAsync(path, envelope: "article", cancellationToken: cancellationToken);
    }

    /// <summary>Creates an article.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/articles",
            GistClient.CopyAttributes(attributes),
            envelope: "article",
            cancellationToken: cancellationToken);

    /// <summary>Updates an article.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("articles", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "article",
            cancellationToken: cancellationToken);
    }

    /// <summary>Deletes an article.</summary>
    public Task<JsonElement?> DeleteAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("articles", GistClient.RequireId(id));
        return _client.DeleteAsync(path, expect: "message", cancellationToken: cancellationToken);
    }

    /// <summary>Searches published articles.</summary>
    public Task<Page> SearchAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/articles/search", query, "articles", cancellationToken);

    /// <summary>Fetches knowledge base settings.</summary>
    public Task<JsonElement?> SettingsAsync(CancellationToken cancellationToken = default)
        => _client.GetAsync("/articles/settings", envelope: "knowledgebase_setting", cancellationToken: cancellationToken);
}
