using System.Text.Json;

namespace Gist.Api;

/// <summary>Asset upload operations.</summary>
public sealed class AssetsResource
{
    private readonly GistClient _client;

    internal AssetsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Uploads an asset from a path or readable stream.</summary>
    public async Task<JsonElement?> UploadAsync(
        object? file,
        string? filename = null,
        string? contentType = null,
        CancellationToken cancellationToken = default)
    {
        MultipartPayload payload = await GistClient.CreateUploadPayloadAsync(
            file,
            filename,
            contentType,
            cancellationToken).ConfigureAwait(false);
        return await _client.PostMultipartAsync(
            "/assets",
            payload,
            envelope: "asset",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
