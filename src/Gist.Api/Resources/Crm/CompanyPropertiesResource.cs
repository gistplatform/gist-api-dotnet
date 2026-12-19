using System.Text.Json;

namespace Gist.Api;

public sealed class CompanyPropertiesResource
{
    private readonly GistClient _client;

    internal CompanyPropertiesResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/company_properties", null, "company_properties", cancellationToken);

    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        return _client.PostAsync(
            "/company_properties",
            GistClient.CopyAttributes(attributes),
            envelope: "company_property",
            cancellationToken: cancellationToken);
    }
}
