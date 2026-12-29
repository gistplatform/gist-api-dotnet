using System.Text.Json;

namespace Gist.Api;

/// <summary>Ticket type read operations.</summary>
public sealed class TicketTypesResource
{
    private readonly GistClient _client;

    internal TicketTypesResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists ticket types; pass <c>archived=true</c> to select archived types only.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/ticket_types", query, "ticket_types", cancellationToken);

    /// <summary>Finds a ticket type by id.</summary>
    public Task<JsonElement?> FindAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("ticket_types", GistClient.RequireId(id));
        return _client.GetAsync(path, query: query, envelope: "ticket_type", cancellationToken: cancellationToken);
    }
}
