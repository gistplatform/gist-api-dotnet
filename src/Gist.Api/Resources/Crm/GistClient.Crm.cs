namespace Gist.Api;

public sealed partial class GistClient
{
    private CompaniesResource? _companies;
    private CompanyPropertiesResource? _companyProperties;
    private NotesResource? _contactNotes;
    private NotesResource? _companyNotes;
    private PipelinesResource? _pipelines;
    private StagesResource? _stages;
    private DealsResource? _deals;

    public CompaniesResource Companies
        => LazyInitializer.EnsureInitialized(ref _companies, () => new CompaniesResource(this));

    public CompanyPropertiesResource CompanyProperties
        => LazyInitializer.EnsureInitialized(ref _companyProperties, () => new CompanyPropertiesResource(this));

    public NotesResource ContactNotes
        => LazyInitializer.EnsureInitialized(ref _contactNotes, () => new NotesResource(this, "contacts"));

    public NotesResource CompanyNotes
        => LazyInitializer.EnsureInitialized(ref _companyNotes, () => new NotesResource(this, "companies"));

    public PipelinesResource Pipelines
        => LazyInitializer.EnsureInitialized(ref _pipelines, () => new PipelinesResource(this));

    public StagesResource Stages
        => LazyInitializer.EnsureInitialized(ref _stages, () => new StagesResource(this));

    public DealsResource Deals
        => LazyInitializer.EnsureInitialized(ref _deals, () => new DealsResource(this));
}
