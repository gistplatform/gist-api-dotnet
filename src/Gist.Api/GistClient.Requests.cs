using System.Text.Json;

namespace Gist.Api;

public sealed partial class GistClient
{
    internal static string RequireId(object? value, string name = "id")
        => RequestSupport.RequireId(value, name);

    internal static string EncodePathSegment(string value)
        => RequestSupport.EncodePathSegment(value);

    internal static string BuildPath(params string[] segments)
        => RequestSupport.BuildPath(segments);

    internal static Dictionary<string, object?> CopyAttributes(IReadOnlyDictionary<string, object?>? attributes)
        => RequestSupport.CopyAttributes(attributes);

    internal static Dictionary<string, object?> WithForcedFields(
        IReadOnlyDictionary<string, object?>? attributes,
        params (string Key, object? Value)[] forced)
        => RequestSupport.WithForcedFields(attributes, forced);

    internal static void RejectLookupParams(
        IReadOnlyDictionary<string, object?>? attributes,
        string[] names,
        string instead)
        => RequestSupport.RejectLookupParams(attributes, names, instead);

    internal static object RequirePresent(string name, object? value)
        => RequestSupport.RequirePresent(name, value);

    internal static Task<MultipartPayload> CreateUploadPayloadAsync(
        object? file,
        string? filename = null,
        string? contentType = null,
        CancellationToken cancellationToken = default)
        => RequestSupport.CreateUploadPayloadAsync(file, filename, contentType, cancellationToken);

    internal async Task<JsonElement?> GetAsync(
        string path,
        IReadOnlyDictionary<string, object?>? query = null,
        string? envelope = null,
        string? expect = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        JsonElement? body = await _transport.RequestAsync(
            HttpMethod.Get,
            path,
            query,
            jsonBody: null,
            multipart: null,
            expect ?? envelope,
            cancellationToken).ConfigureAwait(false);
        return Unwrap(body, envelope);
    }

    internal async Task<JsonElement?> PostAsync(
        string path,
        object? body,
        string? envelope = null,
        string? expect = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        byte[]? jsonBody = body is null ? null : RequestSupport.SerializeJsonBody(body);
        JsonElement? response = await _transport.RequestAsync(
            HttpMethod.Post,
            path,
            query: null,
            jsonBody,
            multipart: null,
            expect ?? envelope,
            cancellationToken).ConfigureAwait(false);
        return Unwrap(response, envelope);
    }

    internal async Task<JsonElement?> PatchAsync(
        string path,
        object? body,
        string? envelope = null,
        string? expect = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        byte[]? jsonBody = body is null ? null : RequestSupport.SerializeJsonBody(body);
        JsonElement? response = await _transport.RequestAsync(
            HttpMethod.Patch,
            path,
            query: null,
            jsonBody,
            multipart: null,
            expect ?? envelope,
            cancellationToken).ConfigureAwait(false);
        return Unwrap(response, envelope);
    }

    internal async Task<JsonElement?> DeleteAsync(
        string path,
        IReadOnlyDictionary<string, object?>? query = null,
        object? body = null,
        string? envelope = null,
        string? expect = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        byte[]? jsonBody = body is null ? null : RequestSupport.SerializeJsonBody(body);
        JsonElement? response = await _transport.RequestAsync(
            HttpMethod.Delete,
            path,
            query,
            jsonBody,
            multipart: null,
            expect ?? envelope,
            cancellationToken).ConfigureAwait(false);
        return Unwrap(response, envelope);
    }

    internal async Task<JsonElement?> PostMultipartAsync(
        string path,
        MultipartPayload payload,
        string? envelope = null,
        string? expect = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        JsonElement? response = await _transport.RequestAsync(
            HttpMethod.Post,
            path,
            query: null,
            jsonBody: null,
            multipart: payload,
            expect ?? envelope,
            cancellationToken).ConfigureAwait(false);
        return Unwrap(response, envelope);
    }

    internal async Task<JsonElement?> GetLinkAsync(
        string link,
        string? expect = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return await _transport.FollowLinkAsync(
            link,
            HttpMethod.Get,
            jsonBody: null,
            expect,
            cancellationToken).ConfigureAwait(false);
    }

    internal async Task<JsonElement?> FollowLinkAsync(
        string link,
        HttpMethod method,
        object? body,
        string? expect,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        byte[]? jsonBody = body is null ? null : RequestSupport.SerializeJsonBody(body);
        return await _transport.FollowLinkAsync(
            link,
            method,
            jsonBody,
            expect,
            cancellationToken).ConfigureAwait(false);
    }

    internal async Task<Page> GetPageAsync(
        string path,
        IReadOnlyDictionary<string, object?>? query,
        string recordsKey,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        JsonElement? body = await _transport.RequestAsync(
            HttpMethod.Get,
            path,
            query,
            jsonBody: null,
            multipart: null,
            expect: recordsKey,
            cancellationToken).ConfigureAwait(false);
        return new Page(_transport, body, recordsKey, HttpMethod.Get, requestBody: null);
    }

    internal async Task<Page> PostPageAsync(
        string path,
        IReadOnlyDictionary<string, object?>? query,
        object? body,
        string recordsKey,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        byte[]? jsonBody = body is null ? null : RequestSupport.SerializeJsonBody(body);
        JsonElement? response = await _transport.RequestAsync(
            HttpMethod.Post,
            path,
            query,
            jsonBody,
            multipart: null,
            expect: recordsKey,
            cancellationToken).ConfigureAwait(false);
        return new Page(_transport, response, recordsKey, HttpMethod.Post, jsonBody);
    }

    private static JsonElement? Unwrap(JsonElement? body, string? envelope)
    {
        if (body is null || envelope is null || body.Value.ValueKind != JsonValueKind.Object)
        {
            return body;
        }

        return body.Value.TryGetProperty(envelope, out JsonElement value) ? value.Clone() : body;
    }
}
