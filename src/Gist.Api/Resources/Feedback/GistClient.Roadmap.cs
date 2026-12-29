namespace Gist.Api;

public sealed partial class GistClient
{
    private RoadmapResource? _roadmap;

    /// <summary>Gets the public roadmap resource.</summary>
    public RoadmapResource Roadmap
        => LazyInitializer.EnsureInitialized(ref _roadmap, () => new RoadmapResource(this));
}
