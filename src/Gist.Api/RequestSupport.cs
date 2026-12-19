using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gist.Api;

internal static class RequestSupport
{
    private const string FormUnreserved = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789*_.-";

    private static readonly JsonSerializerOptions JsonOptions = new();

    internal static string RequireId(object? value, string name = "id")
    {
        if (value is null)
        {
            throw new ArgumentException($"{name} is required");
        }

        string text = value switch
        {
            string stringValue => stringValue,
            sbyte or byte or short or ushort or int or uint or long or ulong
                => Convert.ToString(value, CultureInfo.InvariantCulture)!,
            _ => throw new ArgumentException($"{name} is invalid"),
        };

        if (text.Trim().Length == 0)
        {
            throw new ArgumentException($"{name} is required");
        }

        if (text is "." or "..")
        {
            throw new ArgumentException($"{name} is invalid");
        }

        return text;
    }

    internal static string EncodePathSegment(string value)
    {
        string encoded = FormEncode(value);
        return encoded.Replace("+", "%20", StringComparison.Ordinal)
            .Replace(".", "%2E", StringComparison.Ordinal);
    }

    internal static string BuildPath(params string[] segments)
        => "/" + string.Join("/", segments.Select(EncodePathSegment));

    internal static string AppendQuery(string path, IReadOnlyDictionary<string, object?>? query)
    {
        if (query is null || query.Count == 0)
        {
            return path;
        }

        var pairs = new List<string>();
        foreach (KeyValuePair<string, object?> entry in query)
        {
            if (entry.Value is null)
            {
                continue;
            }

            string encodedKey = FormEncode(entry.Key);
            if (entry.Value is IEnumerable enumerable and not string)
            {
                foreach (object? item in enumerable)
                {
                    pairs.Add($"{encodedKey}={FormEncode(FormatQueryValue(item))}");
                }
            }
            else
            {
                pairs.Add($"{encodedKey}={FormEncode(FormatQueryValue(entry.Value))}");
            }
        }

        if (pairs.Count == 0)
        {
            return path;
        }

        string separator = path.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return path + separator + string.Join("&", pairs);
    }

    internal static Dictionary<string, object?> CopyAttributes(IReadOnlyDictionary<string, object?>? attributes)
        => attributes is null
            ? new Dictionary<string, object?>(StringComparer.Ordinal)
            : new Dictionary<string, object?>(attributes, StringComparer.Ordinal);

    internal static Dictionary<string, object?> WithForcedFields(
        IReadOnlyDictionary<string, object?>? attributes,
        params (string Key, object? Value)[] forced)
    {
        Dictionary<string, object?> result = CopyAttributes(attributes);
        foreach ((string key, object? value) in forced)
        {
            result[key] = value;
        }

        return result;
    }

    internal static void RejectLookupParams(
        IReadOnlyDictionary<string, object?>? attributes,
        string[] names,
        string instead)
    {
        if (attributes is null)
        {
            return;
        }

        var given = new List<string>();
        foreach (string key in attributes.Keys)
        {
            if (names.Contains(key, StringComparer.Ordinal))
            {
                given.Add(key);
            }
        }

        if (given.Count > 0)
        {
            throw new ArgumentException($"{string.Join(" and ", given)} looks up one record; use {instead}");
        }
    }

    internal static object RequirePresent(string name, object? value)
    {
        if (value is null || (value is string text && string.IsNullOrWhiteSpace(text)))
        {
            throw new ArgumentException($"{name} must not be blank");
        }

        return value;
    }

    internal static string ReadResponseString(JsonElement value)
    {
        try
        {
            return value.GetString()!;
        }
        catch (InvalidOperationException) when (value.ValueKind == JsonValueKind.String)
        {
            // Keep escaped backslashes and valid pairs intact. Only repair lone surrogates.
            const string escapes = @"\\\\|\\u[dD][89aAbB][0-9a-fA-F]{2}\\u[dD][c-fC-F][0-9a-fA-F]{2}|\\u[dD][89a-fA-F][0-9a-fA-F]{2}";
            string repaired = Regex.Replace(value.GetRawText(), escapes,
                match => match.Length == 6 ? "\uFFFD" : match.Value);
            return JsonSerializer.Deserialize<string>(repaired)!;
        }
    }

    internal static byte[] SerializeJsonBody(object body)
        => JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), JsonOptions);

    internal static async Task<MultipartPayload> CreateUploadPayloadAsync(
        object? file,
        string? filename,
        string? contentType,
        CancellationToken cancellationToken)
    {
        byte[] data;
        string? inferredFilename = null;

        if (file is string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("file must be a non-blank path or readable stream");
            }

            data = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            inferredFilename = Path.GetFileName(path);
        }
        else if (file is Stream stream)
        {
            if (!stream.CanRead)
            {
                throw new ArgumentException("file stream must be readable");
            }

            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            data = buffer.ToArray();
            if (stream is FileStream fileStream && !string.IsNullOrEmpty(fileStream.Name))
            {
                inferredFilename = Path.GetFileName(fileStream.Name);
            }
        }
        else
        {
            throw new ArgumentException("file must be an IO or a path");
        }

        string defaultFilename = string.IsNullOrEmpty(inferredFilename) ? "upload" : inferredFilename;
        return CreateMultipartFilePayload(
            data,
            filename ?? defaultFilename,
            contentType ?? "application/octet-stream");
    }

    internal static MultipartPayload CreateMultipartFilePayload(
        byte[] data,
        string filename,
        string contentType,
        string fieldName = "file",
        string? boundary = null)
    {
        boundary ??= "GistAPI-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        string sanitizedFilename = SanitizeFilename(filename);
        string sanitizedContentType = contentType.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal);
        byte[] prefix = Encoding.UTF8.GetBytes(
            $"--{boundary}\r\n" +
            $"Content-Disposition: form-data; name=\"{fieldName}\"; filename=\"{sanitizedFilename}\"\r\n" +
            $"Content-Type: {sanitizedContentType}\r\n\r\n");
        byte[] suffix = Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n");
        byte[] body = new byte[prefix.Length + data.Length + suffix.Length];
        Buffer.BlockCopy(prefix, 0, body, 0, prefix.Length);
        Buffer.BlockCopy(data, 0, body, prefix.Length, data.Length);
        Buffer.BlockCopy(suffix, 0, body, prefix.Length + data.Length, suffix.Length);
        return new MultipartPayload(boundary, $"multipart/form-data; boundary={boundary}", body);
    }

    internal static string ResolvePaginationLink(string link, string basePath)
    {
        if (link is null)
        {
            throw new GistException("Invalid pagination link");
        }

        foreach (char character in link)
        {
            if (character <= ' ' || character == '\u007F')
            {
                throw new GistException("Invalid pagination link");
            }
        }

        string withoutFragment = link;
        int fragmentIndex = withoutFragment.IndexOf('#', StringComparison.Ordinal);
        if (fragmentIndex >= 0)
        {
            withoutFragment = withoutFragment[..fragmentIndex];
        }

        string rawPathQuery;
        if (withoutFragment.StartsWith("//", StringComparison.Ordinal))
        {
            int authorityEnd = FindFirstOf(withoutFragment, 2, '/', '?');
            rawPathQuery = authorityEnd < 0 ? string.Empty : withoutFragment[authorityEnd..];
        }
        else
        {
            int colonIndex = FindSchemeColon(withoutFragment);
            if (colonIndex >= 0)
            {
                string scheme = withoutFragment[..colonIndex];
                if (!scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                    && !scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
                {
                    throw new GistException("Invalid pagination link");
                }

                string afterScheme = withoutFragment[(colonIndex + 1)..];
                if (!afterScheme.StartsWith("//", StringComparison.Ordinal))
                {
                    throw new GistException("Invalid pagination link");
                }

                if (!Uri.TryCreate(withoutFragment, UriKind.Absolute, out Uri? absolute)
                    || string.IsNullOrEmpty(absolute.Host))
                {
                    throw new GistException("Invalid pagination link");
                }

                int authorityStart = colonIndex + 3;
                int pathStart = FindFirstOf(withoutFragment, authorityStart, '/', '?');
                rawPathQuery = pathStart < 0 ? string.Empty : withoutFragment[pathStart..];
            }
            else
            {
                rawPathQuery = withoutFragment;
                if (rawPathQuery.Length > 0 && !Uri.TryCreate(rawPathQuery, UriKind.Relative, out _))
                {
                    throw new GistException("Invalid pagination link");
                }
            }
        }

        int queryIndex = rawPathQuery.IndexOf('?', StringComparison.Ordinal);
        string linkPath = queryIndex >= 0 ? rawPathQuery[..queryIndex] : rawPathQuery;
        string rawQuery = queryIndex >= 0 ? rawPathQuery[(queryIndex + 1)..] : string.Empty;

        if (basePath.Length > 0)
        {
            if (linkPath.StartsWith(basePath + "/", StringComparison.Ordinal))
            {
                linkPath = linkPath[basePath.Length..];
            }
            else if (linkPath.Equals(basePath, StringComparison.Ordinal))
            {
                linkPath = "/";
            }
        }

        if (linkPath.Length == 0)
        {
            linkPath = "/";
        }
        else if (!linkPath.StartsWith('/'))
        {
            linkPath = "/" + linkPath;
        }

        return rawQuery.Length > 0 ? $"{linkPath}?{rawQuery}" : linkPath;
    }

    private static string SanitizeFilename(string filename)
        => filename.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Replace("\n", string.Empty, StringComparison.Ordinal)
            .Replace("\"", "%22", StringComparison.Ordinal)
            .Replace("\\", "%5C", StringComparison.Ordinal);

    private static string FormEncode(string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        var builder = new StringBuilder(bytes.Length + 8);
        foreach (byte current in bytes)
        {
            char character = (char)current;
            if (current == (byte)' ')
            {
                builder.Append('+');
            }
            else if (current < 128 && FormUnreserved.Contains(character, StringComparison.Ordinal))
            {
                builder.Append(character);
            }
            else
            {
                builder.Append('%');
                builder.Append(current.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private static string FormatQueryValue(object? value)
    {
        return value switch
        {
            null => string.Empty,
            string text => text,
            bool flag => flag ? "true" : "false",
            JsonElement element => element.ValueKind switch
            {
                JsonValueKind.String => element.GetString() ?? string.Empty,
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null => string.Empty,
                _ => element.GetRawText(),
            },
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }

    private static int FindFirstOf(string value, int start, char first, char second)
    {
        for (int i = start; i < value.Length; i++)
        {
            if (value[i] == first || value[i] == second)
            {
                return i;
            }
        }

        return -1;
    }

    private static int FindSchemeColon(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (character == ':')
            {
                return i;
            }

            if (character is '/' or '?' or '#')
            {
                return -1;
            }

            bool valid = i == 0
                ? char.IsAsciiLetter(character)
                : char.IsAsciiLetterOrDigit(character) || character is '+' or '-' or '.';
            if (!valid)
            {
                return -1;
            }
        }

        return -1;
    }
}
