namespace Gist.Api.Tests.Contacts;

public sealed class ReaderIdentityTests
{
    [Fact]
    public void ExposesStableResourceReaders()
    {
        using var client = new GistClient("tok");

        Assert.IsType<ContactsResource>(client.Contacts);
        Assert.IsType<EventsResource>(client.Events);
        Assert.IsType<TagsResource>(client.Tags);
        Assert.IsType<SegmentsResource>(client.Segments);
        Assert.IsType<SubscriptionTypesResource>(client.SubscriptionTypes);
        Assert.IsType<FormsResource>(client.Forms);
        Assert.IsType<CampaignsResource>(client.Campaigns);

        Assert.Same(client.Contacts, client.Contacts);
        Assert.Same(client.Events, client.Events);
        Assert.Same(client.Tags, client.Tags);
        Assert.Same(client.Segments, client.Segments);
        Assert.Same(client.SubscriptionTypes, client.SubscriptionTypes);
        Assert.Same(client.Forms, client.Forms);
        Assert.Same(client.Campaigns, client.Campaigns);
    }
}
