namespace Gist.Api;

public sealed partial class GistClient
{
    private ConversationsResource? _conversations;
    private TeamsResource? _teams;
    private TeammatesResource? _teammates;

    public ConversationsResource Conversations
        => LazyInitializer.EnsureInitialized(ref _conversations, () => new ConversationsResource(this));

    public TeamsResource Teams
        => LazyInitializer.EnsureInitialized(ref _teams, () => new TeamsResource(this));

    public TeammatesResource Teammates
        => LazyInitializer.EnsureInitialized(ref _teammates, () => new TeammatesResource(this));
}
