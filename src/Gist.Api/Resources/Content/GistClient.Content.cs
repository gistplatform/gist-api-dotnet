namespace Gist.Api;

public sealed partial class GistClient
{
    private ArticlesResource? _articles;
    private CollectionsResource? _collections;
    private HelpCenterResource? _helpCenter;
    private ArticleRedirectsResource? _articleRedirects;
    private AssetsResource? _assets;
    private NewsCentersResource? _newsCenters;
    private NewsItemsResource? _newsItems;

    /// <summary>Gets the articles resource.</summary>
    public ArticlesResource Articles
        => LazyInitializer.EnsureInitialized(ref _articles, () => new ArticlesResource(this));

    /// <summary>Gets the collections resource.</summary>
    public CollectionsResource Collections
        => LazyInitializer.EnsureInitialized(ref _collections, () => new CollectionsResource(this));

    /// <summary>Gets the help center resource.</summary>
    public HelpCenterResource HelpCenter
        => LazyInitializer.EnsureInitialized(ref _helpCenter, () => new HelpCenterResource(this));

    /// <summary>Gets the article redirects resource.</summary>
    public ArticleRedirectsResource ArticleRedirects
        => LazyInitializer.EnsureInitialized(ref _articleRedirects, () => new ArticleRedirectsResource(this));

    /// <summary>Gets the assets resource.</summary>
    public AssetsResource Assets
        => LazyInitializer.EnsureInitialized(ref _assets, () => new AssetsResource(this));

    /// <summary>Gets the news centers resource.</summary>
    public NewsCentersResource NewsCenters
        => LazyInitializer.EnsureInitialized(ref _newsCenters, () => new NewsCentersResource(this));

    /// <summary>Gets the news items resource.</summary>
    public NewsItemsResource NewsItems
        => LazyInitializer.EnsureInitialized(ref _newsItems, () => new NewsItemsResource(this));
}
