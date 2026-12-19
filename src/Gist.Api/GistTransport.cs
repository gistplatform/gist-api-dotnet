using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Gist.Api;

internal sealed class TransportHooks
{
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    internal Func<TimeSpan, CancellationToken, ValueTask> DelayAsync { get; init; } = static (delay, cancellationToken) =>
        new ValueTask(Task.Delay(delay, cancellationToken));

    internal Func<double> NextJitter { get; init; } = static () => Random.Shared.NextDouble() * 0.25;
}

internal sealed class GistTransport
{
    private static readonly string SdkVersion = ResolveSdkVersion();

    private readonly string _accessToken;
    private readonly HttpClient _httpClient;
    private readonly TransportHooks _hooks;
    private readonly string _basePath;

    internal GistClientOptions Options { get; }

    internal string AuthorizationHeader => $"Bearer {_accessToken}";

    internal GistTransport(string accessToken, GistClientOptions options, HttpClient httpClient, TransportHooks? hooks)
    {
        _accessToken = accessToken;
        Options = options;
        _httpClient = httpClient;
        _hooks = hooks ?? new TransportHooks();
        int schemeSeparator = options.BaseUrl.IndexOf("://", StringComparison.Ordinal);
        int pathStart = schemeSeparator < 0 ? -1 : options.BaseUrl.IndexOf('/', schemeSeparator + 3);
        _basePath = pathStart < 0 ? string.Empty : options.BaseUrl[pathStart..];
    }

    internal Task<JsonElement?> FollowLinkAsync(
        string link,
        HttpMethod method,
        byte[]? jsonBody,
        string? expect,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = RequestSupport.ResolvePaginationLink(link, _basePath);
        return RequestAsync(method, path, query: null, jsonBody, multipart: null, expect, cancellationToken);
    }

    internal async Task<JsonElement?> RequestAsync(
        HttpMethod method,
        string path,
        IReadOnlyDictionary<string, object?>? query,
        byte[]? jsonBody,
        MultipartPayload? multipart,
        string? expect,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string fullPath = RequestSupport.AppendQuery(path, query);
        string requestUrl = Options.BaseUrl + fullPath;
        Uri requestUri = new(
            requestUrl,
            new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });

        int attempt = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await SendAttemptAsync(
                    requestUri,
                    method,
                    jsonBody,
                    multipart,
                    expect,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (ApiException exception)
            {
                if (!IsRetryableApiError(method, exception) || attempt >= Options.MaxRetries)
                {
                    throw;
                }

                double delay = exception is RateLimitException rateLimit && exception.Status == 429
                    ? RateLimitDelay(rateLimit, attempt)
                    : ConnectionRetryDelay(attempt);
                await _hooks.DelayAsync(TimeSpan.FromSeconds(delay), cancellationToken).ConfigureAwait(false);
                attempt++;
            }
            catch (TransportFailureException failure)
            {
                bool retryable = failure.Kind switch
                {
                    TransportFailureKind.PreConnect => true,
                    TransportFailureKind.PostConnect => IsGet(method),
                    _ => false,
                };
                if (!retryable || attempt >= Options.MaxRetries)
                {
                    throw new ConnectionException(failure.Cause);
                }

                double delay = ConnectionRetryDelay(attempt);
                await _hooks.DelayAsync(TimeSpan.FromSeconds(delay), cancellationToken).ConfigureAwait(false);
                attempt++;
            }
        }
    }

    internal static bool IsGet(HttpMethod method)
        => string.Equals(method.Method, "GET", StringComparison.OrdinalIgnoreCase);

    private async Task<JsonElement?> SendAttemptAsync(
        Uri requestUri,
        HttpMethod method,
        byte[]? jsonBody,
        MultipartPayload? multipart,
        string? expect,
        CancellationToken cancellationToken)
    {
        HttpRequestMessage? request = null;
        HttpResponseMessage? response = null;
        bool headersReceived = false;
        int readTimerStarted = 0;
        int status;
        Dictionary<string, string> headers;
        string rawBody;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        // Read timeout starts when request content is sent (after connect for
        // SocketsHttpHandler) or when response headers arrive. An opaque custom handler that
        // neither serializes content nor returns headers gets no SDK read timeout.
        void StartReadTimeout()
        {
            if (Interlocked.Exchange(ref readTimerStarted, 1) != 0)
            {
                return;
            }

            try
            {
                timeoutCts.CancelAfter(Options.ReadTimeout);
            }
            catch (ObjectDisposedException)
            {
            }
        }

        try
        {
            request = BuildRequest(method, requestUri, jsonBody, multipart, StartReadTimeout);
            response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            headersReceived = true;
            StartReadTimeout();
            status = (int)response.StatusCode;
            headers = CaptureHeaders(response);
            byte[] bytes = response.Content is null
                ? []
                : await response.Content.ReadAsByteArrayAsync(timeoutCts.Token).ConfigureAwait(false);
            rawBody = Encoding.UTF8.GetString(bytes);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            if (timeoutCts.IsCancellationRequested)
            {
                throw new TransportFailureException(
                    new TimeoutException("The request timed out."),
                    TransportFailureKind.PostConnect);
            }

            TimeoutException? timeoutCause = FindTimeoutException(exception);
            TransportFailureKind kind = headersReceived || Volatile.Read(ref readTimerStarted) != 0
                ? TransportFailureKind.PostConnect
                : timeoutCause is not null
                    ? TransportFailureKind.PreConnect
                    : TransportFailureKind.PostConnect;
            Exception cause = timeoutCause is not null ? timeoutCause : exception;
            throw new TransportFailureException(cause, kind);
        }
        catch (HttpRequestException exception)
        {
            TransportFailureKind kind = headersReceived || Volatile.Read(ref readTimerStarted) != 0
                ? TransportFailureKind.PostConnect
                : ClassifyHttpRequestException(exception);
            throw new TransportFailureException(exception, kind);
        }
        catch (System.Security.Authentication.AuthenticationException exception)
        {
            TransportFailureKind kind = headersReceived || Volatile.Read(ref readTimerStarted) != 0
                ? TransportFailureKind.PostConnect
                : TransportFailureKind.TlsConnect;
            throw new TransportFailureException(exception, kind);
        }
        catch (TimeoutException exception)
        {
            throw new TransportFailureException(exception, TransportFailureKind.PostConnect);
        }
        catch (SocketException exception)
        {
            throw new TransportFailureException(exception, TransportFailureKind.PostConnect);
        }
        catch (IOException exception)
        {
            throw new TransportFailureException(exception, TransportFailureKind.PostConnect);
        }
        finally
        {
            DisposeQuietly(response);
            DisposeQuietly(request);
        }

        return HandleResponse(status, headers, rawBody, expect);
    }

    private HttpRequestMessage BuildRequest(
        HttpMethod method,
        Uri requestUri,
        byte[]? jsonBody,
        MultipartPayload? multipart,
        Action onSending)
    {
        var request = new HttpRequestMessage(method, requestUri);
        AddBaseHeaders(request);
        if (multipart is not null)
        {
            request.Content = new RequestBodyContent(
                multipart.Body,
                MediaTypeHeaderValue.Parse(multipart.ContentType),
                onSending);
        }
        else if (jsonBody is not null)
        {
            request.Content = new RequestBodyContent(
                jsonBody,
                new MediaTypeHeaderValue("application/json"),
                onSending);
        }
        else
        {
            // SocketsHttpHandler automatically retries contentless requests when a connection
            // closes before a response. A present empty content avoids that hidden replay.
            request.Content = new RequestBodyContent([], contentType: null, onSending);
        }

        return request;
    }

    private void AddBaseHeaders(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation("Authorization", AuthorizationHeader);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        request.Headers.TryAddWithoutValidation(
            "User-Agent",
            $"gist-api-dotnet/{SdkVersion} dotnet/{Environment.Version}");
    }

    private static void DisposeQuietly(IDisposable? disposable)
    {
        if (disposable is null)
        {
            return;
        }

        try
        {
            disposable.Dispose();
        }
        catch (Exception)
        {
            // Closing a connection or disposing a completed response must not hide its result.
        }
    }

    private static TransportFailureKind ClassifyHttpRequestException(HttpRequestException exception)
    {
        return exception.HttpRequestError switch
        {
            HttpRequestError.NameResolutionError => TransportFailureKind.PreConnect,
            HttpRequestError.SecureConnectionError => TransportFailureKind.TlsConnect,
            HttpRequestError.ConnectionError when HasProvenPreSendSocketFailure(exception) => TransportFailureKind.PreConnect,
            _ => TransportFailureKind.PostConnect,
        };
    }

    private static bool HasProvenPreSendSocketFailure(Exception exception)
    {
        for (Exception? current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is SocketException socketException)
            {
                return socketException.SocketErrorCode is
                    SocketError.ConnectionRefused
                    or SocketError.HostUnreachable
                    or SocketError.NetworkUnreachable
                    or SocketError.HostDown
                    or SocketError.NetworkDown
                    or SocketError.TimedOut;
            }
        }

        return false;
    }

    private static TimeoutException? FindTimeoutException(Exception exception)
    {
        for (Exception? current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is TimeoutException timeout)
            {
                return timeout;
            }
        }

        return null;
    }

    private static bool IsRetryableApiError(HttpMethod method, ApiException exception)
    {
        if (exception.Status == 429)
        {
            return true;
        }

        return IsGet(method) && exception.Status is 502 or 503 or 504;
    }

    private double RateLimitDelay(RateLimitException exception, int attempt)
    {
        double fallback = Math.Min(Math.Pow(2, attempt), 10.0);
        if (exception.ResetAt is null)
        {
            return fallback;
        }

        double delay = (exception.ResetAt.Value - _hooks.Clock.GetUtcNow()).TotalSeconds;
        return delay <= 0 ? fallback : Math.Min(delay, 10.0);
    }

    private double ConnectionRetryDelay(int attempt)
    {
        double baseSeconds = Math.Min(0.5 * Math.Pow(2, attempt), 10.0);
        double jitter = _hooks.NextJitter();
        return Math.Min(baseSeconds * (1.0 + jitter), 10.0);
    }

    private static Dictionary<string, string> CaptureHeaders(HttpResponseMessage response)
    {
        var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        Capture(response.Headers, values);
        if (response.Content is not null)
        {
            Capture(response.Content.Headers, values);
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, List<string>> header in values)
        {
            result[header.Key] = string.Join(", ", header.Value);
        }

        return result;
    }

    private static void Capture(
        HttpHeaders headers,
        Dictionary<string, List<string>> target)
    {
        foreach (KeyValuePair<string, IEnumerable<string>> header in headers)
        {
            string key = header.Key.ToLowerInvariant();
            if (!target.TryGetValue(key, out List<string>? list))
            {
                list = [];
                target[key] = list;
            }

            list.AddRange(header.Value);
        }
    }

    private static JsonElement? HandleResponse(
        int status,
        IReadOnlyDictionary<string, string> headers,
        string rawBody,
        string? expect)
    {
        if (status is < 200 or > 299)
        {
            throw ApiException.FromResponse(status, headers, rawBody);
        }

        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return null;
        }

        JsonElement root;
        try
        {
            using JsonDocument document = JsonDocument.Parse(rawBody);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new ApiException(
                $"Invalid JSON in response (HTTP {status})",
                status,
                headers,
                rawBody);
        }

        if (expect is not null && ShouldRaiseSuccessErrors(root, expect))
        {
            throw ApiException.FromErrorBody(status, headers, rawBody);
        }

        return root;
    }

    private static bool ShouldRaiseSuccessErrors(JsonElement root, string expect)
    {
        if (root.ValueKind != JsonValueKind.Object
            || root.TryGetProperty(expect, out _)
            || !root.TryGetProperty("errors", out JsonElement errors))
        {
            return false;
        }

        return errors.ValueKind switch
        {
            JsonValueKind.String => !string.IsNullOrWhiteSpace(RequestSupport.ReadResponseString(errors) ?? "\uFFFD"),
            JsonValueKind.Array => errors.GetArrayLength() > 0,
            JsonValueKind.Object => errors.EnumerateObject().Any(),
            _ => false,
        };
    }

    public override string ToString() => $"GistTransport(base_url=\"{Options.BaseUrl}\")";

    private static string ResolveSdkVersion()
    {
        Assembly assembly = typeof(GistTransport).Assembly;
        string? informationalVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            int buildSuffix = informationalVersion.IndexOf('+', StringComparison.Ordinal);
            string version = (buildSuffix >= 0
                ? informationalVersion[..buildSuffix]
                : informationalVersion).Trim();
            if (!string.IsNullOrWhiteSpace(version))
            {
                return version;
            }
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }

    private sealed class RequestBodyContent : HttpContent
    {
        private readonly byte[] _body;
        private readonly Action _onSending;

        internal RequestBodyContent(byte[] body, MediaTypeHeaderValue? contentType, Action onSending)
        {
            _body = body;
            _onSending = onSending;
            Headers.ContentLength = body.Length;
            if (contentType is not null)
            {
                Headers.ContentType = contentType;
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken)
        {
            _onSending();
            await stream.WriteAsync(_body, cancellationToken).ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _body.Length;
            return true;
        }
    }

    private enum TransportFailureKind
    {
        PreConnect,
        TlsConnect,
        PostConnect,
    }

    private sealed class TransportFailureException : Exception
    {
        internal TransportFailureException(Exception cause, TransportFailureKind kind)
            : base(cause.Message, cause)
        {
            Cause = cause;
            Kind = kind;
        }

        internal Exception Cause { get; }

        internal TransportFailureKind Kind { get; }
    }
}
