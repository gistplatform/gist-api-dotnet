using System.Text.Json;

namespace Gist.Api;

public sealed class NotesResource
{
    private readonly GistClient _client;
    private readonly string _parent;
    private readonly string _parentName;

    internal NotesResource(GistClient client, string parent)
    {
        _client = client;
        _parent = parent;
        _parentName = parent == "contacts" ? "contact_id" : "company_id";
    }

    public Task<Page> ListAsync(
        object? parentId,
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
    {
        string path = ParentPath(parentId);
        return _client.GetPageAsync(path, query, "notes", cancellationToken);
    }

    public Task<JsonElement?> FindAsync(
        object? parentId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string path = NotePath(parentId, id);
        return _client.GetAsync(path, envelope: "note", cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> CreateAsync(
        object? parentId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = ParentPath(parentId);
        return _client.PostAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "note",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> UpdateAsync(
        object? parentId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string path = NotePath(parentId, id);
        return _client.PatchAsync(
            path,
            GistClient.CopyAttributes(attributes),
            envelope: "note",
            cancellationToken: cancellationToken);
    }

    public Task<JsonElement?> DeleteAsync(
        object? parentId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string path = NotePath(parentId, id);
        return _client.DeleteAsync(path, envelope: "note", cancellationToken: cancellationToken);
    }

    private string ParentPath(object? parentId)
        => GistClient.BuildPath(_parent, GistClient.RequireId(parentId, _parentName), "notes");

    private string NotePath(object? parentId, object? id)
        => GistClient.BuildPath(
            _parent,
            GistClient.RequireId(parentId, _parentName),
            "notes",
            GistClient.RequireId(id));
}
