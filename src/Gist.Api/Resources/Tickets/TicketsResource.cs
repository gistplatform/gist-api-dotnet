using System.Text.Json;

namespace Gist.Api;

/// <summary>Ticket operations.</summary>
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

    /// <summary>Creates a customer or internal ticket.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/tickets",
            GistClient.CopyAttributes(attributes),
            envelope: "ticket",
            cancellationToken: cancellationToken);

    /// <summary>Updates a ticket's attributes.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("tickets", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "ticket",
            cancellationToken: cancellationToken);
    }

    /// <summary>Lists private notes on an internal ticket with optional paging, sort and cursor filters.</summary>
    public Task<Page> MessagesAsync(
        object? ticketId,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath(
            "tickets",
            GistClient.RequireId(ticketId, "ticket_id"),
            "messages");
        return _client.GetPageAsync(path, query, "messages", cancellationToken);
    }

    /// <summary>Adds a private note to an internal ticket.</summary>
    public Task<JsonElement?> AddNoteAsync(
        object? ticketId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath(
            "tickets",
            GistClient.RequireId(ticketId, "ticket_id"),
            "messages");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "message",
            cancellationToken: cancellationToken);
    }

    /// <summary>Assigns an internal ticket to a teammate or team, or clears the assignment with a null assignee.</summary>
    public Task<JsonElement?> AssignAsync(
        object? ticketId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath(
            "tickets",
            GistClient.RequireId(ticketId, "ticket_id"),
            "assign");
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "ticket",
            cancellationToken: cancellationToken);
    }

    /// <summary>Changes an internal ticket's operational state.</summary>
    public Task<JsonElement?> ChangeStatusAsync(
        object? ticketId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath(
            "tickets",
            GistClient.RequireId(ticketId, "ticket_id"),
            "status");
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "ticket",
            cancellationToken: cancellationToken);
    }
}
