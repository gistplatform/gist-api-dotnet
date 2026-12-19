using System.Text.Json;

namespace Gist.Api;

public sealed class SegmentsResource
{
    private readonly GistClient _client;

    internal SegmentsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/segments", query, "segments", cancellationToken);

    public async Task<JsonElement?> FindAsync(
        object id,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("segments", validatedId),
            query,
            envelope: "segment",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
