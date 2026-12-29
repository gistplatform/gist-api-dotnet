namespace Gist.Api;

public sealed partial class GistClient
{
    private IdeasResource? _ideas;

    /// <summary>Gets the ideas resource.</summary>
    public IdeasResource Ideas
        => LazyInitializer.EnsureInitialized(ref _ideas, () => new IdeasResource(this));
}
