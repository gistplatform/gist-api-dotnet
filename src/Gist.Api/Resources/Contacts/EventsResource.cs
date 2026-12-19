using System.Text.Json;

namespace Gist.Api;

public sealed class EventsResource
{
    private readonly GistClient _client;

    internal EventsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/events", query, "events", cancellationToken);

    public async Task<JsonElement?> TrackAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        return await _client.PostAsync(
            "/events",
            GistClient.CopyAttributes(attributes),
            envelope: "event",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
