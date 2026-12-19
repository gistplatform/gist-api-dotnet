using System.Text.Json;

namespace Gist.Api;

public sealed class PipelinesResource
{
    private readonly GistClient _client;

    internal PipelinesResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/pipelines", null, "pipelines", cancellationToken);

    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("pipelines", GistClient.RequireId(id));
        return _client.GetAsync(path, envelope: "pipeline", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        return _client.PostAsync(
            "/pipelines",
            GistClient.CopyAttributes(attributes),
            envelope: "pipeline",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("pipelines", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "pipeline",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> DeleteAsync(object? id, CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("pipelines", GistClient.RequireId(id));
        return _client.DeleteAsync(path, envelope: "pipeline", cancellationToken: cancellationToken);
    }
}
