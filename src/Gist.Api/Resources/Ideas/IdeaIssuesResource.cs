using System.Text.Json;

namespace Gist.Api;

/// <summary>Idea issue link operations.</summary>
public sealed class IdeaIssuesResource
{
    private readonly GistClient _client;

    internal IdeaIssuesResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists linked issues for an idea and returns the whole issues body.</summary>
    public Task<JsonElement?> ListAsync(object? ideaId, CancellationToken cancellationToken = default)
        => _client.GetAsync(
            IdeasPath(ideaId),
            expect: "issues",
            cancellationToken: cancellationToken);

    /// <summary>Searches an external provider for issues to link and returns the whole issues body.</summary>
    public Task<JsonElement?> SearchAsync(
        object? ideaId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            GistClient.BuildPath(
                "ideas",
                GistClient.RequireId(ideaId, "idea_id"),
                "issues",
                "search"),
            GistClient.CopyAttributes(attributes),
            expect: "issues",
            cancellationToken: cancellationToken);

    /// <summary>Links an existing issue or creates a new one and returns the whole updated issues body.</summary>
    public Task<JsonElement?> CreateAsync(
        object? ideaId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            IdeasPath(ideaId),
            GistClient.CopyAttributes(attributes),
            expect: "issues",
            cancellationToken: cancellationToken);

    private static string IdeasPath(object? ideaId)
        => GistClient.BuildPath("ideas", GistClient.RequireId(ideaId, "idea_id"), "issues");
}
