namespace Gist.Api.Tests.TestSupport;

internal sealed class TestClientScope : IDisposable
{
    private readonly HttpClient _httpClient;

    internal TestClientScope(
        MockHttpHandler handler,
        GistClientOptions options,
        TransportHooks hooks,
        string token = "tok")
    {
        Handler = handler;
        _httpClient = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        Client = new GistClient(token, _httpClient, options, hooks, ownsHttpClient: false);
    }

    internal MockHttpHandler Handler { get; }

    internal GistClient Client { get; }

    public void Dispose()
    {
        Client.Dispose();
        _httpClient.Dispose();
    }
}
