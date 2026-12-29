using System.Text.Json;

namespace Gist.Api;

public sealed class ConversationsResource
{
    private readonly GistClient _client;

    internal ConversationsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/conversations", query, "conversations", cancellationToken);

    public Task<Page> SearchAsync(
        object? filterQuery = null,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["filter_query"] = filterQuery ?? Array.Empty<object?>(),
        };
        return _client.PostPageAsync("/conversations/search", query, body, "conversations", cancellationToken);
    }

    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("conversations", GistClient.RequireId(id)),
            envelope: "conversation",
            cancellationToken: cancellationToken);

    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/conversations",
            GistClient.CopyAttributes(attributes),
            envelope: "conversation",
            cancellationToken: cancellationToken);

    public Task<JsonElement?> ConvertToTicketAsync(
        object? conversationId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath(
            "conversations",
            GistClient.RequireId(conversationId, "conversation_id"),
            "convert");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "ticket",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("conversations", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "conversation",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> DeleteAsync(object? id, CancellationToken cancellationToken = default)
        => _client.DeleteAsync(
            GistClient.BuildPath("conversations", GistClient.RequireId(id)),
            envelope: "conversation",
            cancellationToken: cancellationToken);

    public Task<Page> MessagesAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync(
            GistClient.BuildPath("conversations", GistClient.RequireId(id), "messages"),
            query,
            "messages",
            cancellationToken);

    public Task<JsonElement?> ReplyAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("conversations", GistClient.RequireId(id), "messages");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "message",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> AssignAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("conversations", GistClient.RequireId(id), "assign");
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "conversation",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UnassignAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("conversations", GistClient.RequireId(id), "assign");
        Dictionary<string, object?> body = GistClient.WithForcedFields(attributes, ("assignee_id", null));
        return _client.PatchAsync(path, body, envelope: "conversation", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> PrioritizeAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("conversations", GistClient.RequireId(id), "priority");
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "conversation",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> CountsAsync(CancellationToken cancellationToken = default)
        => _client.GetAsync(
            "/conversations/count",
            envelope: "conversation_count",
            cancellationToken: cancellationToken);

    public Task<JsonElement?> TeamCountsAsync(CancellationToken cancellationToken = default)
        => _client.GetAsync(
            "/conversations/count/teams",
            envelope: "conversation_count",
            cancellationToken: cancellationToken);

    public Task<JsonElement?> TeammateCountsAsync(CancellationToken cancellationToken = default)
        => _client.GetAsync(
            "/conversations/count/teammates",
            envelope: "conversation_count",
            cancellationToken: cancellationToken);

    public Task<JsonElement?> TagAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("conversations", GistClient.RequireId(id), "tags");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "conversation",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UntagAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("conversations", GistClient.RequireId(id), "tags");
        return _client.DeleteAsync(
            path,
            body: GistClient.CopyAttributes(attributes),
            envelope: "conversation",
            cancellationToken: cancellationToken);
    }
}
