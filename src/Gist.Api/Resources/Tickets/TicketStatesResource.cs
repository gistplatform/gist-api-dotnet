namespace Gist.Api;

/// <summary>Ticket state read operations.</summary>
public sealed class TicketStatesResource
{
    private readonly GistClient _client;

    internal TicketStatesResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists ticket states, including archived states.</summary>
    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/ticket_states", null, "ticket_states", cancellationToken);
}
