namespace Gist.Api;

/// <summary>Configuration for a <see cref="GistClient"/>.</summary>
public sealed class GistClientOptions
{
    /// <summary>Gets or sets the absolute http or https API base URL. Defaults to <see cref="GistClient.DefaultBaseUrl"/>.</summary>
    public string BaseUrl { get; set; } = GistClient.DefaultBaseUrl;

    /// <summary>Gets or sets the connection/open timeout. Defaults to five seconds.</summary>
    public TimeSpan OpenTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets the response read timeout. Defaults to thirty seconds.</summary>
    public TimeSpan ReadTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets the number of extra attempts after the first. Defaults to two.</summary>
    public int MaxRetries { get; set; } = 2;
}
