namespace Gist.Api.Tests.Conversations;

public sealed class ResourceReaderTests
{
    [Fact]
    public void ResourceReadersReturnStableInstances()
    {
        using var client = new GistClient("tok");

        Assert.IsType<ConversationsResource>(client.Conversations);
        Assert.IsType<TeamsResource>(client.Teams);
        Assert.IsType<TeammatesResource>(client.Teammates);
        Assert.Same(client.Conversations, client.Conversations);
        Assert.Same(client.Teams, client.Teams);
        Assert.Same(client.Teammates, client.Teammates);

        var conversations = new ConversationsResource?[16];
        var teams = new TeamsResource?[16];
        var teammates = new TeammatesResource?[16];
        Parallel.For(0, 16, index =>
        {
            conversations[index] = client.Conversations;
            teams[index] = client.Teams;
            teammates[index] = client.Teammates;
        });

        Assert.All(conversations, reader => Assert.Same(client.Conversations, reader));
        Assert.All(teams, reader => Assert.Same(client.Teams, reader));
        Assert.All(teammates, reader => Assert.Same(client.Teammates, reader));
    }
}
