using System.Net;
using System.Text.Json;

namespace Gist.Api;

/// <summary>Async client for the Gist public REST API.</summary>
public sealed partial class GistClient : IDisposable
{
    /// <summary>The default public Gist API base URL.</summary>
    public const string DefaultBaseUrl = "https://api.getgist.com";

    private readonly GistTransport _transport;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private bool _disposed;

    /// <summary>Gets the normalized base URL used for requests.</summary>
    public string BaseUrl { get; }

    /// <summary>Creates a client that owns its HTTP transport.</summary>
    /// <param name="accessToken">Gist workspace API key or OAuth bearer token.</param>
    public GistClient(string accessToken)
        : this(accessToken, httpClient: null, new GistClientOptions(), hooks: null, ownsHttpClient: true)
    {
    }

    /// <summary>
    /// Creates a client using an application-owned <see cref="HttpClient"/>.
    /// The SDK never disposes or mutates the supplied client. Configure its handler with
    /// <c>AllowAutoRedirect = false</c>, no retrying handler or policy, <c>Timeout = Timeout.InfiniteTimeSpan</c>,
    /// and a connect timeout matching <see cref="GistClientOptions.OpenTimeout"/>.
    /// </summary>
    /// <param name="accessToken">Gist workspace API key or OAuth bearer token.</param>
    /// <param name="httpClient">Application-owned HTTP client.</param>
    public GistClient(string accessToken, HttpClient httpClient)
        : this(accessToken, httpClient ?? throw new ArgumentException("http_client is required"), new GistClientOptions(), hooks: null, ownsHttpClient: false)
    {
    }

    /// <summary>Creates a client that owns its HTTP transport with custom options.</summary>
    /// <param name="accessToken">Gist workspace API key or OAuth bearer token.</param>
    /// <param name="options">Client options.</param>
    public GistClient(string accessToken, GistClientOptions options)
        : this(accessToken, httpClient: null, options ?? throw new ArgumentException("options is required"), hooks: null, ownsHttpClient: true)
    {
    }

    /// <summary>
    /// Creates a client with custom options using an application-owned <see cref="HttpClient"/>.
    /// The SDK never disposes or mutates the supplied client.
    /// </summary>
    /// <param name="accessToken">Gist workspace API key or OAuth bearer token.</param>
    /// <param name="httpClient">Application-owned HTTP client.</param>
    /// <param name="options">Client options.</param>
    public GistClient(string accessToken, HttpClient httpClient, GistClientOptions options)
        : this(accessToken, httpClient ?? throw new ArgumentException("http_client is required"), options ?? throw new ArgumentException("options is required"), hooks: null, ownsHttpClient: false)
    {
    }

    internal GistClient(string accessToken, HttpClient? httpClient, GistClientOptions options, TransportHooks? hooks, bool ownsHttpClient)
    {
        string token = NormalizeToken(accessToken);
        GistClientOptions snapshot = SnapshotOptions(options);
        BaseUrl = snapshot.BaseUrl;

        if (httpClient is null)
        {
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ConnectTimeout = snapshot.OpenTimeout,
                AutomaticDecompression = DecompressionMethods.None,
            };
            _httpClient = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
            _ownsHttpClient = true;
        }
        else
        {
            _httpClient = httpClient;
            _ownsHttpClient = ownsHttpClient;
        }

        _transport = new GistTransport(token, snapshot, _httpClient, hooks);
    }

    /// <summary>Returns the workspace identity and token metadata for the configured credential.</summary>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The complete decoded response body, or null for an empty success response.</returns>
    /// <exception cref="ApiException">The API returned an error response or invalid success body.</exception>
    /// <exception cref="ConnectionException">The request failed at the transport layer.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public Task<JsonElement?> TokenInfoAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return _transport.RequestAsync(
            HttpMethod.Get,
            "/token/info",
            query: null,
            jsonBody: null,
            multipart: null,
            expect: "workspace_id",
            cancellationToken: cancellationToken);
    }

    /// <summary>Disposes the HTTP transport only when this client owns it.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"GistClient(base_url=\"{BaseUrl}\")";

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private static string NormalizeToken(string? accessToken)
    {
        if (accessToken is null)
        {
            throw new ArgumentException("access_token is required");
        }

        string token = accessToken.Trim();
        if (token.Length > 6
            && token.StartsWith("Bearer", StringComparison.OrdinalIgnoreCase)
            && char.IsWhiteSpace(token[6]))
        {
            token = token.Substring(6).Trim();
        }

        if (token.Length == 0)
        {
            throw new ArgumentException("access_token is required");
        }

        foreach (char character in token)
        {
            if (character is < '!' or > '~')
            {
                throw new ArgumentException("access_token contains invalid characters");
            }
        }

        return token;
    }

    private static GistClientOptions SnapshotOptions(GistClientOptions options)
    {
        if (options is null)
        {
            throw new ArgumentException("options is required");
        }

        string normalizedBaseUrl = NormalizeBaseUrl(options.BaseUrl);
        ValidateTimeout("open_timeout", options.OpenTimeout, int.MaxValue);
        ValidateTimeout("read_timeout", options.ReadTimeout, uint.MaxValue - 1);
        if (options.MaxRetries < 0)
        {
            throw new ArgumentException("max_retries must be a non-negative integer");
        }

        return new GistClientOptions
        {
            BaseUrl = normalizedBaseUrl,
            OpenTimeout = options.OpenTimeout,
            ReadTimeout = options.ReadTimeout,
            MaxRetries = options.MaxRetries,
        };
    }

    private static string NormalizeBaseUrl(string? baseUrl)
    {
        if (baseUrl is null)
        {
            throw new ArgumentException("base_url must be an http(s) URL");
        }

        string normalized = baseUrl.TrimEnd('/');
        if (normalized.Length == 0
            || !Uri.TryCreate(normalized, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
        {
            throw new ArgumentException("base_url must be an http(s) URL");
        }

        bool hasUnsafeParts = normalized.Contains('?', StringComparison.Ordinal)
            || normalized.Contains('#', StringComparison.Ordinal)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || AuthorityContainsCredentials(normalized);
        if (hasUnsafeParts)
        {
            throw new ArgumentException("base_url must be an http(s) URL without credentials, query or fragment");
        }

        return normalized;
    }

    private static bool AuthorityContainsCredentials(string url)
    {
        int schemeEnd = url.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd < 0)
        {
            return false;
        }

        int authorityStart = schemeEnd + 3;
        int authorityEnd = url.IndexOf('/', authorityStart);
        string authority = authorityEnd < 0 ? url[authorityStart..] : url[authorityStart..authorityEnd];
        return authority.Contains('@', StringComparison.Ordinal);
    }

    private static void ValidateTimeout(string name, TimeSpan value, uint maxMilliseconds)
    {
        if (value <= TimeSpan.Zero || value > TimeSpan.FromMilliseconds(maxMilliseconds))
        {
            throw new ArgumentException($"{name} must be a positive duration up to {maxMilliseconds} milliseconds");
        }
    }
}
