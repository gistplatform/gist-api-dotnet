using System.Text.Json;

namespace Gist.Api;

/// <summary>Public roadmap operations.</summary>
public sealed class RoadmapResource
{
    private readonly GistClient _client;

    internal RoadmapResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists live roadmap posts with optional board, status and paging filters.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/roadmap", query, "roadmap", cancellationToken);

    /// <summary>Finds a live roadmap post by public post id and unwraps the post envelope.</summary>
    public Task<JsonElement?> FindAsync(object? postId, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("roadmap", GistClient.RequireId(postId, "post_id")),
            envelope: "post",
            cancellationToken: cancellationToken);
}
