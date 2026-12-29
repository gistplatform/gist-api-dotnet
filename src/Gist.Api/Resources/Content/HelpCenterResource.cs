using System.Text.Json;

namespace Gist.Api;

/// <summary>Help center home page contents operations.</summary>
public sealed class HelpCenterResource
{
    private readonly GistClient _client;

    internal HelpCenterResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists collections on the help center home page.</summary>
    public Task<Page> ContentsAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/help_center/contents", query, "items", cancellationToken);

    /// <summary>Reorders, moves or removes collections on the help center home page.</summary>
    public Task<JsonElement?> UpdateContentsAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
        => _client.PatchAsync(
            "/help_center/contents",
            GistClient.CopyAttributes(attributes),
            expect: "success",
            cancellationToken: cancellationToken);
}
