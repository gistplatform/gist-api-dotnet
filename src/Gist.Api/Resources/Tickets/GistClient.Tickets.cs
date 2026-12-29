namespace Gist.Api;

public sealed partial class GistClient
{
    private TicketTypesResource? _ticketTypes;
    private TicketStatesResource? _ticketStates;
    private TicketsResource? _tickets;

    /// <summary>Gets the ticket types resource.</summary>
    public TicketTypesResource TicketTypes
        => LazyInitializer.EnsureInitialized(ref _ticketTypes, () => new TicketTypesResource(this));

    /// <summary>Gets the ticket states resource.</summary>
    public TicketStatesResource TicketStates
        => LazyInitializer.EnsureInitialized(ref _ticketStates, () => new TicketStatesResource(this));

    /// <summary>Gets the tickets resource.</summary>
    public TicketsResource Tickets
        => LazyInitializer.EnsureInitialized(ref _tickets, () => new TicketsResource(this));
}
