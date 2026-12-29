namespace Gist.Api.Tests;

public sealed class ResourceReadersTests
{
    [Fact]
    [Trait("Case", "CORE-020")]
    public void ClientCachesEachReaderIndependently()
    {
        using var first = new GistClient("tok");
        using var second = new GistClient("other");
        Func<GistClient, object>[] readers =
        [
            c => c.Contacts, c => c.Conversations, c => c.Events, c => c.Tags,
            c => c.SubscriptionTypes, c => c.Segments, c => c.Forms, c => c.Campaigns,
            c => c.Teams, c => c.Teammates
        ];

        foreach (var reader in readers)
        {
            Assert.Same(reader(first), reader(first));
            Assert.NotSame(reader(first), reader(second));
        }
    }

    [Fact]
    [Trait("Case", "CORE-021")]
    public void ClientExposesTypedResourcesWithSeparateNoteParents()
    {
        using var client = new GistClient("tok");

        Assert.IsType<CompaniesResource>(client.Companies);
        Assert.IsType<CompanyPropertiesResource>(client.CompanyProperties);
        Assert.IsType<NotesResource>(client.ContactNotes);
        Assert.IsType<NotesResource>(client.CompanyNotes);
        Assert.NotSame(client.ContactNotes, client.CompanyNotes);
        Assert.IsType<PipelinesResource>(client.Pipelines);
        Assert.IsType<StagesResource>(client.Stages);
        Assert.IsType<DealsResource>(client.Deals);
        Assert.IsType<ArticlesResource>(client.Articles);
        Assert.IsType<CollectionsResource>(client.Collections);
        Assert.IsType<HelpCenterResource>(client.HelpCenter);
        Assert.Same(client.HelpCenter, client.HelpCenter);
        Assert.IsType<ArticleRedirectsResource>(client.ArticleRedirects);
        Assert.Same(client.ArticleRedirects, client.ArticleRedirects);
        Assert.IsType<TicketTypesResource>(client.TicketTypes);
        Assert.Same(client.TicketTypes, client.TicketTypes);
        Assert.IsType<TicketStatesResource>(client.TicketStates);
        Assert.Same(client.TicketStates, client.TicketStates);
        Assert.IsType<TicketsResource>(client.Tickets);
        Assert.Same(client.Tickets, client.Tickets);
        Assert.IsType<IdeasResource>(client.Ideas);
        Assert.Same(client.Ideas, client.Ideas);
        Assert.IsType<IdeaIssuesResource>(client.IdeaIssues);
        Assert.Same(client.IdeaIssues, client.IdeaIssues);
        Assert.IsType<InsightsResource>(client.Insights);
        Assert.Same(client.Insights, client.Insights);
        Assert.IsType<BoardsResource>(client.Boards);
        Assert.Same(client.Boards, client.Boards);
        Assert.IsType<RoadmapResource>(client.Roadmap);
        Assert.Same(client.Roadmap, client.Roadmap);
        Assert.IsType<PostsResource>(client.Posts);
        Assert.Same(client.Posts, client.Posts);
        Assert.IsType<AssetsResource>(client.Assets);
        Assert.IsType<NewsCentersResource>(client.NewsCenters);
        Assert.IsType<NewsItemsResource>(client.NewsItems);
        Assert.IsType<EcommerceResource>(client.Ecommerce);
    }
}
