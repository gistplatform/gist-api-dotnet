using System.Text.Json;

namespace Gist.Api;

public sealed class FormsResource
{
    private readonly GistClient _client;

    internal FormsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/forms", query, "forms", cancellationToken);

    public async Task<JsonElement?> FindAsync(object id, CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        var query = new Dictionary<string, object?> { ["form_id"] = validatedId };
        return await _client.GetAsync(
            "/forms",
            query,
            envelope: "form",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public Task<Page> SubmissionsAsync(
        object id,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return _client.GetPageAsync(
            GistClient.BuildPath("forms", validatedId, "submissions"),
            query,
            "form_subscriptions",
            cancellationToken);
    }

    public async Task<JsonElement?> SubscribeAsync(
        object id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return await _client.PostAsync(
            GistClient.BuildPath("forms", validatedId, "subscribe"),
            GistClient.CopyAttributes(attributes),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
