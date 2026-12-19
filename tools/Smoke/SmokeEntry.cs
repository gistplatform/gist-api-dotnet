using System.Text.Json;

namespace Gist.Api.Smoke;

public sealed class SmokeEntryOptions
{
    public Func<string, string?> GetEnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;

    public Func<HttpMessageHandler>? CreatePrimaryHandler { get; init; }

    public Func<GistClient>? BadTokenClientFactory { get; init; }

    public Func<GistClient>? UnreachableClientFactory { get; init; }

    public TextWriter Output { get; init; } = Console.Out;

    public TextWriter Error { get; init; } = Console.Error;

    public string? RunId { get; init; }

    public Func<TimeSpan, CancellationToken, Task>? Sleep { get; init; }

    public CancellationToken CancellationToken { get; init; }
}

public static class SmokeEntry
{
    public const string RequiredWorkspaceId = "4uowcpnl";
    public const string ApiKeyEnvironmentVariable = "GIST_API_KEY";

    private static readonly string[] CiVariables =
    [
        "CI",
        "GITHUB_ACTIONS",
        "GITLAB_CI",
        "JENKINS_URL",
        "BUILDKITE",
        "TF_BUILD",
        "CIRCLECI",
        "TRAVIS",
        "TEAMCITY_VERSION",
        "BITBUCKET_BUILD_NUMBER",
        "CODEBUILD_BUILD_ID",
        "DRONE",
        "APPVEYOR",
    ];

    public static async Task<int> RunAsync(SmokeEntryOptions? options = null)
    {
        options ??= new SmokeEntryOptions();
        TextWriter output = options.Output ?? Console.Out;
        TextWriter error = options.Error ?? Console.Error;
        Func<string, string?> getEnvironment = options.GetEnvironmentVariable ?? Environment.GetEnvironmentVariable;

        if (IsCiEnvironment(getEnvironment))
        {
            await error.WriteLineAsync("FAIL guard: refusing live smoke in CI").ConfigureAwait(false);
            return 1;
        }

        string? apiKey = getEnvironment(ApiKeyEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            await error.WriteLineAsync("FAIL guard: GIST_API_KEY is required").ConfigureAwait(false);
            return 1;
        }

        GistClient? client = null;
        HttpClient? injectedHttpClient = null;
        try
        {
            try
            {
                HttpMessageHandler? handler = options.CreatePrimaryHandler?.Invoke();
                if (handler is not null)
                {
                    injectedHttpClient = new HttpClient(handler)
                    {
                        Timeout = Timeout.InfiniteTimeSpan,
                    };
                    client = new GistClient(apiKey, injectedHttpClient);
                }
                else
                {
                    client = new GistClient(apiKey);
                }
            }
            catch (Exception ex)
            {
                injectedHttpClient?.Dispose();
                await error.WriteLineAsync(
                    $"FAIL guard: client initialization failed ({SmokeText.ExceptionLabel(ex)})").ConfigureAwait(false);
                return 1;
            }

            JsonElement? tokenInfo;
            try
            {
                tokenInfo = await client.TokenInfoAsync(options.CancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await error.WriteLineAsync(
                    $"FAIL guard: token_info failed ({SmokeText.ExceptionLabel(ex)})").ConfigureAwait(false);
                return 1;
            }

            if (!HasExactWorkspace(tokenInfo))
            {
                await error.WriteLineAsync("FAIL guard: workspace identity mismatch").ConfigureAwait(false);
                return 1;
            }

            var smoke = new Smoke(
                client,
                options.RunId,
                output,
                options.Sleep,
                options.BadTokenClientFactory,
                options.UnreachableClientFactory,
                options.CancellationToken);
            await smoke.RunAsync().ConfigureAwait(false);
            await output.WriteLineAsync(smoke.FormatSummary()).ConfigureAwait(false);
            return smoke.FailureCount == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            await error.WriteLineAsync(
                $"FAIL guard: smoke aborted ({SmokeText.ExceptionLabel(ex)})").ConfigureAwait(false);
            return 1;
        }
        finally
        {
            client?.Dispose();
            injectedHttpClient?.Dispose();
        }
    }

    public static bool IsCiEnvironment(Func<string, string?> getEnvironment)
    {
        foreach (string name in CiVariables)
        {
            if (!string.IsNullOrWhiteSpace(getEnvironment(name)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasExactWorkspace(JsonElement? info)
    {
        if (info is not JsonElement body || body.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!body.TryGetProperty("workspace_id", out JsonElement workspace)
            || workspace.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return string.Equals(workspace.GetString(), RequiredWorkspaceId, StringComparison.Ordinal);
    }
}
