using System.Text.Json;

namespace Gist.Api;

/// <summary>News center operations.</summary>
public sealed class NewsCentersResource
{
    private readonly GistClient _client;

    internal NewsCentersResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists news centers.</summary>
    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/news_centers", null, "news_centers", cancellationToken);

    /// <summary>Finds a news center by ID.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("news_centers", GistClient.RequireId(id));
        return _client.GetAsync(path, envelope: "news_center", cancellationToken: cancellationToken);
    }
}
