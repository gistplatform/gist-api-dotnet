using System.Text.Json;

namespace Gist.Api;

public sealed class SubscriptionTypesResource
{
    private readonly GistClient _client;

    internal SubscriptionTypesResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/subscription_types", null, "subscription_types", cancellationToken);

    public async Task<JsonElement?> FindAsync(object id, CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("subscription_types", validatedId),
            envelope: "subscription_type",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> SubscribeAsync(
        object id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        Dictionary<string, object?> body = GistClient.WithForcedFields(
            attributes,
            ("subscribed_status", true));
        return await _client.PostAsync(
            GistClient.BuildPath("subscription_types", validatedId),
            body,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> UnsubscribeAsync(
        object id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        Dictionary<string, object?> body = GistClient.WithForcedFields(
            attributes,
            ("subscribed_status", false));
        return await _client.PostAsync(
            GistClient.BuildPath("subscription_types", validatedId),
            body,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
