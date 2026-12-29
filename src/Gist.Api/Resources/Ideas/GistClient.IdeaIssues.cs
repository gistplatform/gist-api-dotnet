namespace Gist.Api;

public sealed partial class GistClient
{
    private IdeaIssuesResource? _ideaIssues;

    /// <summary>Gets the idea issues resource.</summary>
    public IdeaIssuesResource IdeaIssues
        => LazyInitializer.EnsureInitialized(ref _ideaIssues, () => new IdeaIssuesResource(this));
}
