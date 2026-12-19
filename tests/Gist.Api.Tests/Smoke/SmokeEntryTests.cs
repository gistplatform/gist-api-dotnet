using System.Net;
using System.Text.Json;
using Gist.Api.Smoke;

namespace Gist.Api.Tests.Smoke;

public sealed class SmokeEntryTests
{
    private const string FakeToken = "fake-smoke-token-SECRET-123";
    private const string RawMarker = "RAW-SECRET-RESPONSE-MARKER";
    private const string CollectionsUpdateSkip =
        "the API returns 500 until convertfox-external-api#97 is fixed";

    private static readonly string[] ExpectedPassSteps =
    [
        "teammates.list",
        "teams.list",
        "teammates.find",
        "teams.find",
        "segments.list",
        "segments.find",
        "forms.list",
        "forms.find",
        "campaigns.list",
        "campaigns.find",
        "subscription_types.list",
        "subscription_types.find",
        "events.list",
        "contacts.create",
        "contacts.find",
        "contacts.find_by",
        "contacts.create upsert",
        "contacts.list",
        "contacts.list next_page",
        "events.track",
        "conversations.create",
        "conversations.reply",
        "conversations.note",
        "conversations.assign",
        "conversations.unassign",
        "conversations.update close",
        "conversations.messages",
        "conversations.tag",
        "conversations.untag",
        "token_info",
        "company_properties.list",
        "companies.create",
        "companies.find",
        "companies.find_by",
        "companies.update",
        "companies.list",
        "contacts.add_company",
        "contacts.companies",
        "companies.contacts",
        "contacts.remove_company",
        "contact_notes.create",
        "contact_notes.find",
        "contact_notes.update",
        "contact_notes.list",
        "contact_notes.delete",
        "company_notes.create",
        "company_notes.find",
        "company_notes.update",
        "company_notes.list",
        "company_notes.delete",
        "pipelines.create",
        "pipelines.find",
        "pipelines.update",
        "pipelines.list",
        "stages.create",
        "stages.find",
        "stages.update",
        "stages.list",
        "deals.create",
        "deals.find_by",
        "deals.find",
        "deals.update",
        "deals.list",
        "deals.delete",
        "stages.delete",
        "pipelines.delete",
        "assets.upload",
        "collections.create",
        "collections.find",
        "collections.list",
        "articles.create",
        "articles.find",
        "articles.update",
        "articles.list",
        "articles.search",
        "articles.settings",
        "articles.delete",
        "collections.delete",
        "news_centers.list",
        "news_centers.find",
        "news_items.create",
        "news_items.find",
        "news_items.update",
        "news_items.list",
        "news_items.delete",
        "ecommerce.stores.list",
        "ecommerce.stores.create",
        "ecommerce.stores.find",
        "ecommerce.stores.update",
        "ecommerce.customers.create",
        "ecommerce.customers.find",
        "ecommerce.customers.update",
        "ecommerce.categories.create",
        "ecommerce.categories.find",
        "ecommerce.categories.update",
        "ecommerce.products.create",
        "ecommerce.products.find",
        "ecommerce.products.update",
        "ecommerce.variants.create",
        "ecommerce.variants.find",
        "ecommerce.variants.update",
        "ecommerce.carts.create",
        "ecommerce.carts.delete",
        "ecommerce.orders.create",
        "ecommerce.orders.update",
        "conversations.search",
        "conversations.search next_page",
        "teammates.find_by",
        "campaigns.list for unsubscribe",
        "campaigns.subscribe",
        "campaigns.unsubscribe",
        "tags.create",
        "tags.tag_contacts",
        "tags.untag_contacts",
        "tags.delete",
        "contacts.delete",
        "contacts.find after delete",
        "bad access token",
        "unreachable base_url",
    ];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n ")]
    public async Task MissingOrBlankApiKeyFailsClosedWithoutRequests(string? apiKey)
    {
        var handler = new RecordingHandler((_, _) => SmokeTestResponses.Json(HttpStatusCode.OK, "{}"));
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await SmokeEntry.RunAsync(CreateOptions(
            Environment(("GIST_API_KEY", apiKey), ("GIST_API_BASE_URL", "https://evil.example")),
            handler,
            output,
            error));

        Assert.NotEqual(0, code);
        Assert.Empty(handler.Requests);
        Assert.Equal(string.Empty, output.ToString());
        Assert.Contains("FAIL guard: GIST_API_KEY is required", error.ToString());
        Assert.DoesNotContain("evil.example", error.ToString());
    }

    [Theory]
    [InlineData("CI")]
    [InlineData("GITHUB_ACTIONS")]
    [InlineData("GITLAB_CI")]
    public async Task CiRefusesLiveRunBeforeAnyRequest(string ciVariable)
    {
        var handler = new RecordingHandler((_, _) => SmokeTestResponses.Json(HttpStatusCode.OK, "{\"workspace_id\":\"4uowcpnl\"}"));
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await SmokeEntry.RunAsync(CreateOptions(
            Environment(("GIST_API_KEY", FakeToken), (ciVariable, "true")),
            handler,
            output,
            error));

        Assert.NotEqual(0, code);
        Assert.Empty(handler.Requests);
        Assert.Equal(string.Empty, output.ToString());
        Assert.Contains("FAIL guard: refusing live smoke in CI", error.ToString());
        Assert.DoesNotContain(FakeToken, error.ToString());
    }

    [Fact]
    public async Task InvalidCredentialFailsClosedWithoutRequests()
    {
        const string invalidToken = "invalid token\r\nX-Injected: marker";
        var handler = new RecordingHandler((_, _) => SmokeTestResponses.Json(HttpStatusCode.OK, "{}"));
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await SmokeEntry.RunAsync(CreateOptions(
            Environment(("GIST_API_KEY", invalidToken)),
            handler,
            output,
            error));

        Assert.NotEqual(0, code);
        Assert.Empty(handler.Requests);
        Assert.Equal(string.Empty, output.ToString());
        Assert.Contains("FAIL guard: client initialization failed", error.ToString());
        Assert.DoesNotContain(invalidToken, error.ToString());
        Assert.DoesNotContain("X-Injected", error.ToString());
    }

    public static TheoryData<string, string> MismatchedWorkspaceBodies => new()
    {
        { "absent", "{}" },
        { "wrong", "{\"workspace_id\":\"other-secret-workspace\",\"extra\":\"" + RawMarker + "\"}" },
        { "empty", "{\"workspace_id\":\"\"}" },
        { "null", "{\"workspace_id\":null}" },
        { "number", "{\"workspace_id\":4}" },
        { "long-number", "{\"workspace_id\":123}" },
        { "trailing-space", "{\"workspace_id\":\"4uowcpnl \"}" },
        { "leading-space", "{\"workspace_id\":\" 4uowcpnl\"}" },
        { "uppercase", "{\"workspace_id\":\"4UOWCPNL\"}" },
        { "array", "{\"workspace_id\":[\"4uowcpnl\"]}" },
        { "object", "{\"workspace_id\":{\"value\":\"4uowcpnl\"}}" },
        { "scalar-string", "\"4uowcpnl\"" },
        { "scalar-number", "4" },
        { "array-body", "[\"4uowcpnl\"]" },
        { "null-body", "null" },
    };

    [Theory]
    [MemberData(nameof(MismatchedWorkspaceBodies))]
    public async Task WorkspaceMismatchOrMalformedIdentityAbortsBeforeAnyOtherCall(string label, string tokenInfoBody)
    {
        var handler = new RecordingHandler((_, _) => SmokeTestResponses.Json(HttpStatusCode.OK, tokenInfoBody));
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await SmokeEntry.RunAsync(CreateOptions(
            Environment(("GIST_API_KEY", FakeToken), ("GIST_API_BASE_URL", "https://evil.example")),
            handler,
            output,
            error));

        Assert.True(code != 0, label);
        RecordedSmokeRequest request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("https://api.getgist.com/token/info", request.Uri.ToString());
        Assert.Equal("Bearer " + FakeToken, request.Header("Authorization"));
        Assert.Equal(string.Empty, output.ToString());
        Assert.Contains("FAIL guard: workspace identity mismatch", error.ToString());
        string combined = output + error.ToString();
        Assert.DoesNotContain(FakeToken, combined);
        Assert.DoesNotContain(RawMarker, combined);
        Assert.DoesNotContain("other-secret-workspace", combined);
    }

    [Theory]
    [InlineData("unauthorized", HttpStatusCode.Unauthorized, "{\"message\":\"" + RawMarker + " " + FakeToken + "\",\"errors\":[{\"message\":\"" + RawMarker + "\"}]}")]
    [InlineData("invalid-json", HttpStatusCode.OK, "not-json " + RawMarker + " " + FakeToken)]
    [InlineData("success-errors", HttpStatusCode.OK, "{\"errors\":[\"" + RawMarker + " " + FakeToken + "\"]}")]
    public async Task TokenInfoErrorAbortsBeforeAnyOtherCallAndSanitizesOutput(
        string label,
        HttpStatusCode status,
        string responseBody)
    {
        var handler = new RecordingHandler((_, _) => SmokeTestResponses.Json(status, responseBody));
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await SmokeEntry.RunAsync(CreateOptions(
            Environment(("GIST_API_KEY", FakeToken)),
            handler,
            output,
            error));

        Assert.True(code != 0, label);
        RecordedSmokeRequest request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("https://api.getgist.com/token/info", request.Uri.ToString());
        Assert.Equal(string.Empty, output.ToString());
        string errorText = error.ToString();
        Assert.Contains("FAIL guard: token_info failed (", errorText);
        Assert.DoesNotContain(FakeToken, errorText);
        Assert.DoesNotContain(RawMarker, errorText);
    }

    [Fact]
    public async Task TokenInfoTransportErrorAbortsWithoutOtherCallsOrWrites()
    {
        var handler = new RecordingHandler((_, _) => throw new HttpRequestException(RawMarker + " " + FakeToken));
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await SmokeEntry.RunAsync(CreateOptions(
            Environment(("GIST_API_KEY", FakeToken)),
            handler,
            output,
            error));

        Assert.NotEqual(0, code);
        Assert.NotEmpty(handler.Requests);
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal("GET", request.Method);
            Assert.Equal("https://api.getgist.com/token/info", request.Uri.ToString());
        });
        Assert.Equal(string.Empty, output.ToString());
        string errorText = error.ToString();
        Assert.Contains("FAIL guard: token_info failed (ConnectionException)", errorText);
        Assert.DoesNotContain(FakeToken, errorText);
        Assert.DoesNotContain(RawMarker, errorText);
    }

    [Fact]
    public async Task ValidGuardAllowsNextMockedRequestOnFixedBaseUrlAndSanitizesStepFailure()
    {
        var primary = new RecordingHandler((request, _) =>
            request.RequestUri!.AbsolutePath == "/token/info"
                ? SmokeTestResponses.Json(HttpStatusCode.OK, "{\"workspace_id\":\"4uowcpnl\"}")
                : SmokeTestResponses.Json(HttpStatusCode.InternalServerError, "{\"message\":\"" + RawMarker + " " + FakeToken + "\"}"));
        var output = new StringWriter();
        var error = new StringWriter();
        var env = Environment(
            ("GIST_API_KEY", FakeToken),
            ("GIST_API_BASE_URL", "https://evil.example"));

        int code = await SmokeEntry.RunAsync(CreateOptions(env, primary, output, error));

        Assert.NotEqual(0, code);
        Assert.True(primary.Requests.Count >= 2);
        Assert.Equal("GET", primary.Requests[0].Method);
        Assert.Equal("https://api.getgist.com/token/info", primary.Requests[0].Uri.ToString());
        Assert.Equal("Bearer " + FakeToken, primary.Requests[0].Header("Authorization"));
        Assert.Equal("GET", primary.Requests[1].Method);
        Assert.Equal("https://api.getgist.com/teammates", primary.Requests[1].Uri.ToString());
        Assert.All(primary.Requests, request =>
        {
            Assert.Equal(Uri.UriSchemeHttps, request.Uri.Scheme);
            Assert.Equal("api.getgist.com", request.Uri.Host);
        });

        string outputText = output.ToString();
        string errorText = error.ToString();
        Assert.Equal(string.Empty, errorText);
        Assert.Contains("FAIL teammates.list: ServerException (HTTP 500)", outputText);
        Assert.Contains("PASS bad access token", outputText);
        Assert.Contains("PASS unreachable base_url", outputText);
        Assert.Contains("Summary: passed=", outputText);
        string combined = outputText + errorText;
        Assert.DoesNotContain(FakeToken, combined);
        Assert.DoesNotContain(RawMarker, combined);
        Assert.DoesNotContain("evil.example", combined);
    }

    [Fact]
    public async Task FullLifecycleFakeHandlerMatchesRubyCoverageWithOnlyCollectionsUpdateSkip()
    {
        var api = new SmokeFakeApi();
        var handler = new RecordingHandler(api.Respond);
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await RunFullSmokeAsync(handler, output, error, api: api);

        Assert.True(code == 0, output + error.ToString());
        Assert.Equal(string.Empty, error.ToString());
        string outputText = output.ToString();
        string[] lines = outputText.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .ToArray();

        string[] passSteps = lines.Where(line => line.StartsWith("PASS ", StringComparison.Ordinal))
            .Select(line => line["PASS ".Length..])
            .ToArray();
        string[] skipLines = lines.Where(line => line.StartsWith("SKIP ", StringComparison.Ordinal)).ToArray();
        string[] failLines = lines.Where(line => line.StartsWith("FAIL ", StringComparison.Ordinal)).ToArray();

        Assert.Empty(failLines);
        Assert.Equal(new[] { "SKIP collections.update: " + CollectionsUpdateSkip }, skipLines);
        Assert.Equal(ExpectedPassSteps.OrderBy(name => name, StringComparer.Ordinal), passSteps.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Contains($"Summary: passed={ExpectedPassSteps.Length} failed=0 skipped=1", lines);
        Assert.DoesNotContain(FakeToken, outputText);
        Assert.DoesNotContain(RawMarker, outputText);
        Assert.DoesNotContain("teammate@example.com", outputText);
        Assert.DoesNotContain("gist-dotnet-run42", outputText);

        IReadOnlyList<RecordedSmokeRequest> requests = handler.Requests;
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("https://api.getgist.com/token/info", requests[0].Uri.ToString());
        Assert.Equal("GET", requests[1].Method);
        Assert.Equal("https://api.getgist.com/teammates", requests[1].Uri.ToString());
        Assert.All(requests, request =>
        {
            Assert.Equal(Uri.UriSchemeHttps, request.Uri.Scheme);
            Assert.Equal("api.getgist.com", request.Uri.Host);
        });
        Assert.Contains(requests, request => request.Method == "DELETE" && request.Uri.AbsolutePath == "/conversations/401/tags" && request.Body.Contains("tag_id", StringComparison.Ordinal));
        Assert.Contains(
            requests,
            request => request.Method == "POST"
                && request.Uri.AbsolutePath == "/assets"
                && request.ContentHeader("Content-Type") is { } contentType
                && contentType.StartsWith("multipart/form-data; boundary=", StringComparison.Ordinal));
        Assert.Contains(requests, request => request.Method == "POST" && request.Uri.AbsolutePath == "/conversations/search" && request.Body.Contains("filter_query", StringComparison.Ordinal));
        Assert.Contains(
            requests,
            request => request.Method == "POST"
                && request.Uri.AbsolutePath == "/events"
                && request.Body.Contains("gist-dotnet-run42-event", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FullLifecycleContactUpsertUsesReturnedIdUniqueGistDotnetNamesAndExampleComEmail()
    {
        var api = new SmokeFakeApi();
        var handler = new RecordingHandler(api.Respond);
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await RunFullSmokeAsync(handler, output, error, api: api);

        Assert.True(code == 0, output + error.ToString());
        RecordedSmokeRequest customer = Assert.Single(handler.Requests, request =>
            request.Method == "POST" && request.Uri.AbsolutePath.EndsWith("/customers", StringComparison.Ordinal));
        using var customerBody = JsonDocument.Parse(customer.Body);
        Assert.Equal("gist-dotnet-run42-customer@mailinator.com", customerBody.RootElement.GetProperty("email_address").GetString());

        string email = "gist-dotnet-run42-contact@example.com";
        List<RecordedSmokeRequest> contactCreates = handler.Requests
            .Where(request => request.Method == "POST" && request.Uri.AbsolutePath == "/contacts")
            .ToList();
        Assert.Equal(2, contactCreates.Count);

        using (JsonDocument first = JsonDocument.Parse(contactCreates[0].Body))
        {
            Assert.Equal(email, first.RootElement.GetProperty("email").GetString());
            string name = first.RootElement.GetProperty("name").GetString()!;
            Assert.Contains("Jane", name, StringComparison.Ordinal);
            Assert.Contains("gist-dotnet-run42", name, StringComparison.Ordinal);
            Assert.False(first.RootElement.TryGetProperty("id", out _));
        }

        using (JsonDocument second = JsonDocument.Parse(contactCreates[1].Body))
        {
            Assert.Equal(101, second.RootElement.GetProperty("id").GetInt64());
            Assert.Equal(email, second.RootElement.GetProperty("email").GetString());
            string name = second.RootElement.GetProperty("name").GetString()!;
            Assert.Contains("Jane Updated", name, StringComparison.Ordinal);
            Assert.Contains("gist-dotnet-run42", name, StringComparison.Ordinal);
        }

        int secondCreateIndex = handler.Requests.ToList().IndexOf(contactCreates[1]);
        Assert.Contains(
            handler.Requests.Skip(secondCreateIndex + 1),
            request => request.Method == "GET"
                && request.Uri.AbsolutePath == "/contacts"
                && request.Uri.Query.Contains("email=" + Uri.EscapeDataString(email), StringComparison.Ordinal));
        Assert.Contains(
            handler.Requests,
            request => request.Method == "POST"
                && request.Uri.AbsolutePath == "/companies"
                && request.Body.Contains("gist-dotnet-run42-company", StringComparison.Ordinal));
        Assert.Contains(
            handler.Requests,
            request => request.Method == "POST" && request.Uri.AbsolutePath == "/tags");
    }

    [Fact]
    public async Task EmptyNextPagesAndMissingNewsCentersUseOnlyRubySkips()
    {
        var api = new SmokeFakeApi
        {
            ContactsHasNext = false,
            SearchHasNext = false,
            NewsCentersEmpty = true,
        };
        var handler = new RecordingHandler(api.Respond);
        var output = new StringWriter();
        var error = new StringWriter();

        int code = await RunFullSmokeAsync(handler, output, error, api: api);

        Assert.True(code == 0, output + error.ToString());
        Assert.Equal(string.Empty, error.ToString());
        string outputText = output.ToString();
        string[] lines = outputText.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .ToArray();
        string[] skipLines = lines.Where(line => line.StartsWith("SKIP ", StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(lines, line => line.StartsWith("FAIL ", StringComparison.Ordinal));
        Assert.Equal(
            new[]
            {
                "SKIP contacts.list next_page: there is no next page",
                "SKIP collections.update: " + CollectionsUpdateSkip,
                "SKIP news_items: there is no news center",
                "SKIP conversations.search next_page: there is no next page",
            }.OrderBy(line => line, StringComparer.Ordinal),
            skipLines.OrderBy(line => line, StringComparer.Ordinal));
        Assert.Contains($"Summary: passed={ExpectedPassSteps.Length - 8} failed=0 skipped=4", lines);
    }

    [Fact]
    public void ExpectedPassStepInventoryHas119DistinctNames()
    {
        Assert.Equal(119, ExpectedPassSteps.Length);
        Assert.Equal(ExpectedPassSteps.Length, ExpectedPassSteps.Distinct(StringComparer.Ordinal).Count());
    }

    private static async Task<int> RunFullSmokeAsync(
        RecordingHandler handler,
        StringWriter output,
        StringWriter error,
        SmokeFakeApi api)
    {
        var env = Environment(("GIST_API_KEY", FakeToken), ("GIST_API_BASE_URL", "https://evil.example"));
        return await SmokeEntry.RunAsync(CreateOptions(env, handler, output, error));
    }

    private static SmokeEntryOptions CreateOptions(
        Func<string, string?> environment,
        RecordingHandler handler,
        StringWriter output,
        StringWriter error)
        => new()
        {
            GetEnvironmentVariable = environment,
            CreatePrimaryHandler = () => handler,
            BadTokenClientFactory = () => SmokeTestResponses.CreateClient(
                new RecordingHandler((_, _) => SmokeTestResponses.Json(HttpStatusCode.Unauthorized, "{\"message\":\"bad\"}")),
                "bad",
                maxRetries: 0),
            UnreachableClientFactory = () => SmokeTestResponses.CreateClient(new ThrowingHandler(), "x", maxRetries: 0),
            Output = output,
            Error = error,
            RunId = "run42",
            Sleep = (_, _) => Task.CompletedTask,
        };

    private static Func<string, string?> Environment(params (string Key, string? Value)[] entries)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach ((string key, string? value) in entries)
        {
            values[key] = value;
        }

        return name => values.TryGetValue(name, out string? value) ? value : null;
    }
}
