using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

public sealed class ResourceIdentityTests
{
    [Fact]
    public void ResourceReadersAreStablePerClientInstances()
    {
        using var first = CrmTestSupport.CreateScope(new MockHttpHandler());
        using var second = CrmTestSupport.CreateScope(new MockHttpHandler());
        GistClient client = first.Client;

        Assert.IsType<CompaniesResource>(client.Companies);
        Assert.IsType<CompanyPropertiesResource>(client.CompanyProperties);
        Assert.IsType<NotesResource>(client.ContactNotes);
        Assert.IsType<NotesResource>(client.CompanyNotes);
        Assert.IsType<PipelinesResource>(client.Pipelines);
        Assert.IsType<StagesResource>(client.Stages);
        Assert.IsType<DealsResource>(client.Deals);

        Assert.Same(client.Companies, client.Companies);
        Assert.Same(client.CompanyProperties, client.CompanyProperties);
        Assert.Same(client.ContactNotes, client.ContactNotes);
        Assert.Same(client.CompanyNotes, client.CompanyNotes);
        Assert.Same(client.Pipelines, client.Pipelines);
        Assert.Same(client.Stages, client.Stages);
        Assert.Same(client.Deals, client.Deals);

        Assert.NotSame(client.ContactNotes, client.CompanyNotes);
        Assert.NotSame(client.Companies, second.Client.Companies);
        Assert.NotSame(client.ContactNotes, second.Client.ContactNotes);
        Assert.NotSame(client.CompanyNotes, second.Client.CompanyNotes);
    }
}
