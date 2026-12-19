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
    public Task<JsonElement?> UploadAsync(
        object? file,
        string? filename = null,
        string? contentType = null,
        CancellationToken cancellationToken = default)
    {
        if (file is not string && file is not Stream)
        {
            throw new ArgumentException("file must be an IO or a path");
        }

        return UploadCoreAsync(file, filename, contentType, cancellationToken);
    }

    private async Task<JsonElement?> UploadCoreAsync(
        object? file,
        string? filename,
        string? contentType,
        CancellationToken cancellationToken)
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
