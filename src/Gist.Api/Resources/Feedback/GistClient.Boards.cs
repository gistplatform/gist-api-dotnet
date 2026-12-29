namespace Gist.Api;

public sealed partial class GistClient
{
    private BoardsResource? _boards;

    /// <summary>Gets the public boards resource.</summary>
    public BoardsResource Boards
        => LazyInitializer.EnsureInitialized(ref _boards, () => new BoardsResource(this));
}
