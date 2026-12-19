using System.Text.Json;

namespace Gist.Api;

public sealed class CampaignsResource
{
    private readonly GistClient _client;

    internal CampaignsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/campaigns", query, "campaigns", cancellationToken);

    public async Task<JsonElement?> FindAsync(object id, CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("campaigns", validatedId),
            envelope: "campaign",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> SubscribeAsync(
        object id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        _ = GistClient.RequireId(id);
        Dictionary<string, object?> body = GistClient.WithForcedFields(attributes, ("id", id));
        return await _client.PostAsync(
            "/campaigns",
            body,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> UnsubscribeAsync(
        object id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        _ = GistClient.RequireId(id);
        Dictionary<string, object?> body = GistClient.WithForcedFields(
            attributes,
            ("id", id),
            ("unsubscribed", true));
        return await _client.PostAsync(
            "/campaigns",
            body,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
