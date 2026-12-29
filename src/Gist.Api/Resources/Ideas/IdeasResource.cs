using System.Text.Json;

namespace Gist.Api;

/// <summary>Idea operations.</summary>
public sealed class IdeasResource
{
    private readonly GistClient _client;

    internal IdeasResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists ideas with optional q, status and paging filters.</summary>
    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/ideas", query, "ideas", cancellationToken);

    /// <summary>Finds an idea by id and unwraps the idea envelope.</summary>
    public Task<JsonElement?> FindAsync(object? id, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            GistClient.BuildPath("ideas", GistClient.RequireId(id)),
            envelope: "idea",
            cancellationToken: cancellationToken);

    /// <summary>Creates an idea from flat title and optional description attributes.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            "/ideas",
            GistClient.CopyAttributes(attributes),
            envelope: "idea",
            cancellationToken: cancellationToken);

    /// <summary>Updates an idea's flat title or description attributes.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("ideas", GistClient.RequireId(id));
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "idea",
            cancellationToken: cancellationToken);
    }

    /// <summary>Previews an idea status change and returns the review without writing.</summary>
    public Task<JsonElement?> StatusPreviewAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("ideas", GistClient.RequireId(id), "status_preview");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "preview",
            cancellationToken: cancellationToken);
    }

    /// <summary>Applies a caller-approved idea status change using an explicit review.</summary>
    public Task<JsonElement?> ChangeStatusAsync(
        object? id,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
    {
        string path = GistClient.BuildPath("ideas", GistClient.RequireId(id), "change_status");
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "idea",
            cancellationToken: cancellationToken);
    }
}
