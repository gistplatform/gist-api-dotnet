using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;

namespace Gist.Api;

/// <summary>Base exception for SDK and API failures.</summary>
public class GistException : Exception
{
    /// <summary>Creates an exception with a message.</summary>
    public GistException(string? message = null)
        : base(message ?? string.Empty)
    {
    }

    /// <summary>Creates an exception with a message and inner exception.</summary>
    public GistException(string? message, Exception? innerException)
        : base(message ?? string.Empty, innerException)
    {
    }
}

/// <summary>Wraps a network or transport failure.</summary>
public class ConnectionException : GistException
{
    /// <summary>Creates a connection exception with an explicit message and originating cause.</summary>
    public ConnectionException(string message, Exception cause)
        : base(message, cause)
    {
    }

    /// <summary>Creates a connection exception whose message includes the cause class and message.</summary>
    public ConnectionException(Exception cause)
        : base(FormatCause(cause), cause)
    {
    }

    internal static string FormatCause(Exception cause)
        => $"{cause.GetType().FullName}: {cause.Message}";
}

/// <summary>Represents a non-success HTTP response, invalid success JSON, or a 2xx errors body.</summary>
public class ApiException : GistException
{
    /// <summary>Creates an API exception directly, normalizing headers and filtering errors to object entries.</summary>
    public ApiException(
        string? message = null,
        int status = 0,
        IReadOnlyDictionary<string, string>? headers = null,
        string? body = null,
        IEnumerable<JsonElement>? errors = null,
        string? code = null)
        : base(message ?? string.Empty)
    {
        Status = status;
        Headers = NormalizeHeaders(headers);
        Body = body;
        Errors = FilterObjectErrors(errors);
        Code = code;
    }

    /// <summary>Gets the HTTP status code, including the real 2xx status for 2xx errors bodies.</summary>
    public int Status { get; }

    /// <summary>Gets response headers with lowercase keys.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; }

    /// <summary>Gets the raw response body.</summary>
    public string? Body { get; }

    /// <summary>Gets the object entries from the response errors array.</summary>
    public IReadOnlyList<JsonElement> Errors { get; }

    /// <summary>Gets the first structured error code, if present.</summary>
    public string? Code { get; }

    internal static ApiException FromResponse(int status, IReadOnlyDictionary<string, string> headers, string rawBody)
    {
        ErrorDetails details = ErrorDetails.Extract(rawBody);
        string message = details.Message ?? $"HTTP {status}";
        return CreateForStatus(status, message, status, headers, rawBody, details);
    }

    internal static UnprocessableEntityException FromErrorBody(int status, IReadOnlyDictionary<string, string> headers, string rawBody)
    {
        ErrorDetails details = ErrorDetails.Extract(rawBody);
        string message = details.Message ?? $"The API returned errors with HTTP {status}";
        return new UnprocessableEntityException(message, status, headers, rawBody, details.Errors, details.Code);
    }

    internal static ReadOnlyDictionary<string, string> NormalizeHeaders(IReadOnlyDictionary<string, string>? headers)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (headers is not null)
        {
            foreach (KeyValuePair<string, string> header in headers)
            {
                result[header.Key.ToLowerInvariant()] = header.Value;
            }
        }

        return new ReadOnlyDictionary<string, string>(result);
    }

    private static IReadOnlyList<JsonElement> FilterObjectErrors(IEnumerable<JsonElement>? errors)
    {
        var result = new List<JsonElement>();
        if (errors is not null)
        {
            foreach (JsonElement error in errors)
            {
                if (error.ValueKind == JsonValueKind.Object)
                {
                    result.Add(error.Clone());
                }
            }
        }

        return result.AsReadOnly();
    }

    private static ApiException CreateForStatus(
        int status,
        string message,
        int actualStatus,
        IReadOnlyDictionary<string, string> headers,
        string rawBody,
        ErrorDetails details)
    {
        return status switch
        {
            400 => new BadRequestException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
            401 => new AuthenticationException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
            403 => new PermissionException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
            404 => new NotFoundException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
            422 => new UnprocessableEntityException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
            429 => new RateLimitException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
            >= 500 and <= 599 => new ServerException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
            _ => new ApiException(message, actualStatus, headers, rawBody, details.Errors, details.Code),
        };
    }
}

/// <summary>Represents an HTTP 400 response.</summary>
public class BadRequestException : ApiException
{
    /// <summary>Creates a bad request exception.</summary>
    public BadRequestException(string? message = null, int status = 400, IReadOnlyDictionary<string, string>? headers = null, string? body = null, IEnumerable<JsonElement>? errors = null, string? code = null)
        : base(message, status, headers, body, errors, code)
    {
    }
}

/// <summary>Represents an HTTP 401 response.</summary>
public class AuthenticationException : ApiException
{
    /// <summary>Creates an authentication exception.</summary>
    public AuthenticationException(string? message = null, int status = 401, IReadOnlyDictionary<string, string>? headers = null, string? body = null, IEnumerable<JsonElement>? errors = null, string? code = null)
        : base(message, status, headers, body, errors, code)
    {
    }
}

/// <summary>Represents an HTTP 403 response.</summary>
public class PermissionException : ApiException
{
    /// <summary>Creates a permission exception.</summary>
    public PermissionException(string? message = null, int status = 403, IReadOnlyDictionary<string, string>? headers = null, string? body = null, IEnumerable<JsonElement>? errors = null, string? code = null)
        : base(message, status, headers, body, errors, code)
    {
    }
}

/// <summary>Represents an HTTP 404 response.</summary>
public class NotFoundException : ApiException
{
    /// <summary>Creates a not found exception.</summary>
    public NotFoundException(string? message = null, int status = 404, IReadOnlyDictionary<string, string>? headers = null, string? body = null, IEnumerable<JsonElement>? errors = null, string? code = null)
        : base(message, status, headers, body, errors, code)
    {
    }
}

/// <summary>Represents an HTTP 422 response or a 2xx errors body missing its expected key.</summary>
public class UnprocessableEntityException : ApiException
{
    /// <summary>Creates an unprocessable entity exception.</summary>
    public UnprocessableEntityException(string? message = null, int status = 422, IReadOnlyDictionary<string, string>? headers = null, string? body = null, IEnumerable<JsonElement>? errors = null, string? code = null)
        : base(message, status, headers, body, errors, code)
    {
    }
}

/// <summary>Represents an HTTP 429 response with parsed rate-limit metadata.</summary>
public class RateLimitException : ApiException
{
    /// <summary>Creates a rate limit exception and parses lowercase rate-limit headers.</summary>
    public RateLimitException(string? message = null, int status = 429, IReadOnlyDictionary<string, string>? headers = null, string? body = null, IEnumerable<JsonElement>? errors = null, string? code = null)
        : base(message, status, headers, body, errors, code)
    {
        Limit = ParseIntegerHeader("x-ratelimit-limit");
        ResetAt = ParseResetAtHeader();
    }

    /// <summary>Gets the limit from the x-ratelimit-limit header, if present and valid.</summary>
    public long? Limit { get; }

    /// <summary>Gets the reset time from the x-ratelimit-reset epoch-seconds header, if present and valid.</summary>
    public DateTimeOffset? ResetAt { get; }

    private long? ParseIntegerHeader(string name)
    {
        if (!Headers.TryGetValue(name, out string? raw))
        {
            return null;
        }

        return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value)
            ? value
            : null;
    }

    private DateTimeOffset? ParseResetAtHeader()
    {
        long? epoch = ParseIntegerHeader("x-ratelimit-reset");
        if (epoch is null)
        {
            return null;
        }

        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(epoch.Value);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}

/// <summary>Represents an HTTP 5xx response.</summary>
public class ServerException : ApiException
{
    /// <summary>Creates a server exception.</summary>
    public ServerException(string? message = null, int status = 500, IReadOnlyDictionary<string, string>? headers = null, string? body = null, IEnumerable<JsonElement>? errors = null, string? code = null)
        : base(message, status, headers, body, errors, code)
    {
    }
}

internal sealed class ErrorDetails
{
    private ErrorDetails(IReadOnlyList<JsonElement> errors, string? code, string? message)
    {
        Errors = errors;
        Code = code;
        Message = message;
    }

    internal IReadOnlyList<JsonElement> Errors { get; }

    internal string? Code { get; }

    internal string? Message { get; }

    internal static ErrorDetails Extract(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return Empty();
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(rawBody);
            return Extract(document.RootElement);
        }
        catch (JsonException)
        {
            return Empty();
        }
    }

    private static ErrorDetails Empty() => new([], null, null);

    private static ErrorDetails Extract(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Empty();
        }

        var errors = new List<JsonElement>();
        string? code = null;
        string? message = null;

        if (root.TryGetProperty("errors", out JsonElement rawErrors))
        {
            if (rawErrors.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement entry in rawErrors.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.Object)
                    {
                        errors.Add(entry.Clone());
                    }
                }

                if (errors.Count > 0)
                {
                    JsonElement first = errors[0];
                    if (first.TryGetProperty("code", out JsonElement codeElement) && codeElement.ValueKind == JsonValueKind.String)
                    {
                        code = Scrub(codeElement.GetString()!);
                    }

                    if (TryNonBlankString(first, "message", out string? firstMessage))
                    {
                        message = firstMessage;
                    }
                }
                else
                {
                    foreach (JsonElement entry in rawErrors.EnumerateArray())
                    {
                        if (entry.ValueKind == JsonValueKind.String)
                        {
                            string candidate = Scrub(entry.GetString()!);
                            if (IsNonBlank(candidate))
                            {
                                message = candidate;
                                break;
                            }
                        }
                    }
                }
            }
            else if (rawErrors.ValueKind == JsonValueKind.String)
            {
                string candidate = Scrub(rawErrors.GetString()!);
                if (IsNonBlank(candidate))
                {
                    message = candidate;
                }
            }
        }

        if (message is null && TryNonBlankString(root, "message", out string? topMessage))
        {
            message = topMessage;
        }

        if (message is null && TryNonBlankString(root, "error", out string? topError))
        {
            message = topError;
        }

        return new ErrorDetails(errors.AsReadOnly(), code, message);
    }

    private static bool TryNonBlankString(JsonElement element, string propertyName, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(propertyName, out JsonElement property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        string text = Scrub(property.GetString()!);
        if (!IsNonBlank(text))
        {
            return false;
        }

        value = text;
        return true;
    }

    private static bool IsNonBlank(string value) => value.Trim().Length > 0;

    private static string Scrub(string value)
    {
        if (value.Length == 0)
        {
            return value;
        }

        char[]? copy = null;
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (char.IsSurrogate(character))
            {
                bool validPair = char.IsHighSurrogate(character)
                    && i + 1 < value.Length
                    && char.IsLowSurrogate(value[i + 1]);
                if (validPair)
                {
                    i++;
                    continue;
                }

                copy ??= value.ToCharArray();
                copy[i] = '\uFFFD';
            }
        }

        return copy is null ? value : new string(copy);
    }
}
