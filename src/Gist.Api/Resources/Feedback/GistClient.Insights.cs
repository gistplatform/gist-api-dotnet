namespace Gist.Api;

public sealed partial class GistClient
{
    private InsightsResource? _insights;

    /// <summary>Gets the insights resource.</summary>
    public InsightsResource Insights
        => LazyInitializer.EnsureInitialized(ref _insights, () => new InsightsResource(this));
}
