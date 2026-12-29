namespace Gist.Api;

public sealed partial class GistClient
{
    private PostsResource? _posts;

    /// <summary>Gets the private posts resource.</summary>
    public PostsResource Posts
        => LazyInitializer.EnsureInitialized(ref _posts, () => new PostsResource(this));
}
