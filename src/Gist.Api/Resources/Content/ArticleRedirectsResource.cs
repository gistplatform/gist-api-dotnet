using System.Text.Json;

namespace Gist.Api;

/// <summary>Knowledge base article redirect operations.</summary>
public sealed class ArticleRedirectsResource
{
    private readonly GistClient _client;

    internal ArticleRedirectsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists article redirects.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/article_redirects", query, "redirects", cancellationToken);

    /// <summary>Finds an article redirect by id.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("article_redirects", GistClient.RequireId(id));
        return _client.GetAsync(path, envelope: "redirect", cancellationToken: cancellationToken);
    }

    /// <summary>Creates an article redirect.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/article_redirects",
            GistClient.CopyAttributes(attributes),
            envelope: "redirect",
            cancellationToken: cancellationToken);

    /// <summary>Updates an article redirect destination.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("article_redirects", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "redirect",
            cancellationToken: cancellationToken);
    }

    /// <summary>Deletes an article redirect.</summary>
    public Task<JsonElement?> DeleteAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("article_redirects", GistClient.RequireId(id));
        return _client.DeleteAsync(path, expect: "deleted", cancellationToken: cancellationToken);
    }
}
