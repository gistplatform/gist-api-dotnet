using System.Text.Json;

namespace Gist.Api;

public sealed class StagesResource
{
    private readonly GistClient _client;

    internal StagesResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(object? pipelineId, CancellationToken cancellationToken = default)
    {
        string path = PipelinePath(pipelineId);
        return _client.GetPageAsync(path, null, "stages", cancellationToken);
    }

    public Task<JsonElement?> FindAsync(
        object? pipelineId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string path = StagePath(pipelineId, id);
        return _client.GetAsync(path, envelope: "stage", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> CreateAsync(
        object? pipelineId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = PipelinePath(pipelineId);
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "stage",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UpdateAsync(
        object? pipelineId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = StagePath(pipelineId, id);
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "stage",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> DeleteAsync(
        object? pipelineId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string path = StagePath(pipelineId, id);
        return _client.DeleteAsync(path, envelope: "stage", cancellationToken: cancellationToken);
    }

    private static string PipelinePath(object? pipelineId)
        => GistClient.BuildPath("pipelines", GistClient.RequireId(pipelineId, "pipeline_id"), "stages");

    private static string StagePath(object? pipelineId, object? id)
        => GistClient.BuildPath(
            "pipelines",
            GistClient.RequireId(pipelineId, "pipeline_id"),
            "stages",
            GistClient.RequireId(id));
}
