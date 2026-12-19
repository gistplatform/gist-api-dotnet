using System.Threading;

namespace Gist.Api;

public sealed partial class GistClient
{
    private ContactsResource? _contacts;
    private EventsResource? _events;
    private TagsResource? _tags;
    private SegmentsResource? _segments;
    private SubscriptionTypesResource? _subscriptionTypes;
    private FormsResource? _forms;
    private CampaignsResource? _campaigns;

    /// <summary>Gets the contacts resource for this client.</summary>
    public ContactsResource Contacts => LazyInitializer.EnsureInitialized(ref _contacts, () => new ContactsResource(this));

    /// <summary>Gets the events resource for this client.</summary>
    public EventsResource Events => LazyInitializer.EnsureInitialized(ref _events, () => new EventsResource(this));

    /// <summary>Gets the tags resource for this client.</summary>
    public TagsResource Tags => LazyInitializer.EnsureInitialized(ref _tags, () => new TagsResource(this));

    /// <summary>Gets the segments resource for this client.</summary>
    public SegmentsResource Segments => LazyInitializer.EnsureInitialized(ref _segments, () => new SegmentsResource(this));

    /// <summary>Gets the subscription types resource for this client.</summary>
    public SubscriptionTypesResource SubscriptionTypes => LazyInitializer.EnsureInitialized(ref _subscriptionTypes, () => new SubscriptionTypesResource(this));

    /// <summary>Gets the forms resource for this client.</summary>
    public FormsResource Forms => LazyInitializer.EnsureInitialized(ref _forms, () => new FormsResource(this));

    /// <summary>Gets the campaigns resource for this client.</summary>
    public CampaignsResource Campaigns => LazyInitializer.EnsureInitialized(ref _campaigns, () => new CampaignsResource(this));
}
