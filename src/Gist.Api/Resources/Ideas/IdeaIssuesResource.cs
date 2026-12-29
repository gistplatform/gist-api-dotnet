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

    /// <summary>Toggles link synchronization with caller-owned sync and confirmation attributes and returns the whole updated issues body.</summary>
    public Task<JsonElement?> UpdateAsync(
        object? ideaId,
        object? issueId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PatchAsync(
            IssuePath(ideaId, issueId),
            GistClient.CopyAttributes(attributes),
            expect: "issues",
            cancellationToken: cancellationToken);

    /// <summary>Refreshes a link from its provider with a bodyless POST and returns the whole updated issues body.</summary>
    public Task<JsonElement?> RefreshAsync(
        object? ideaId,
        object? issueId,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            IssuePath(ideaId, issueId) + "/refresh",
            body: null,
            expect: "issues",
            cancellationToken: cancellationToken);

    /// <summary>Submits a caller-owned status event and returns the whole accepted body.</summary>
    public Task<JsonElement?> StatusEventAsync(
        object? ideaId,
        object? issueId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            IssuePath(ideaId, issueId) + "/status",
            GistClient.CopyAttributes(attributes),
            expect: "accepted",
            cancellationToken: cancellationToken);

    /// <summary>Unlinks a link using a JSON DELETE body with caller-owned confirmation and returns the whole updated issues body.</summary>
    public Task<JsonElement?> UnlinkAsync(
        object? ideaId,
        object? issueId,
        IReadOnlyDictionary<string, object?>? attributes = null,
        CancellationToken cancellationToken = default)
        => _client.DeleteAsync(
            IssuePath(ideaId, issueId),
            body: GistClient.CopyAttributes(attributes),
            expect: "issues",
            cancellationToken: cancellationToken);

    private static string IdeasPath(object? ideaId)
        => GistClient.BuildPath("ideas", GistClient.RequireId(ideaId, "idea_id"), "issues");

    private static string IssuePath(object? ideaId, object? issueId)
    {
        string idea = GistClient.RequireId(ideaId, "idea_id");
        string issue = GistClient.RequireId(issueId, "issue_id");
        return GistClient.BuildPath("ideas", idea, "issues", issue);
    }
}
