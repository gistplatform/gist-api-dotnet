using System.Text.Json;

namespace Gist.Api;

/// <summary>Insight operations.</summary>
public sealed class InsightsResource
{
    private readonly GistClient _client;

    internal InsightsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists insights with optional filters and paging.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/insights", query, "insights", cancellationToken);

    /// <summary>Finds an insight by id and unwraps the insight envelope.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("insights", GistClient.RequireId(id)),
            envelope: "insight",
            cancellationToken: cancellationToken);

    /// <summary>Captures an insight from flat attributes and unwraps the insight envelope.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/insights",
            GistClient.CopyAttributes(attributes),
            envelope: "insight",
            cancellationToken: cancellationToken);

    /// <summary>Updates an insight from flat attributes and unwraps the insight envelope.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("insights", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "insight",
            cancellationToken: cancellationToken);
    }

    /// <summary>Submits a confirmed transcript extraction and unwraps the extraction envelope.</summary>
    public Task<JsonElement?> ExtractAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/insights/extractions",
            GistClient.CopyAttributes(attributes),
            envelope: "extraction",
            cancellationToken: cancellationToken);

    /// <summary>Fetches an extraction by opaque request id and unwraps the extraction envelope.</summary>
    public Task<JsonElement?> ExtractionAsync(
        object? requestId,
        CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("insights", "extractions", GistClient.RequireId(requestId, "request_id")),
            envelope: "extraction",
            cancellationToken: cancellationToken);
}
