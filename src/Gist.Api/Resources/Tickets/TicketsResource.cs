using System.Text.Json;

namespace Gist.Api;

/// <summary>Ticket read operations.</summary>
public sealed class TicketsResource
{
    private readonly GistClient _client;

    internal TicketsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists tickets with optional kind, paging, sort and cursor filters.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/tickets", query, "tickets", cancellationToken);

    /// <summary>Searches tickets with a nested filter query and optional paging, sort and time filters.</summary>
    public Task<Page> SearchAsync(
        object? filterQuery = null,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["filter_query"] = filterQuery ?? Array.Empty<object?>(),
        };
        return _client.PostPageAsync("/tickets/search", query, body, "tickets", cancellationToken);
    }

    /// <summary>Finds a ticket by id.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("tickets", GistClient.RequireId(id)),
            envelope: "ticket",
            cancellationToken: cancellationToken);
}
