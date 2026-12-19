using System.Net;
using System.Text;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class ErrorsTests
{
    private const string SharedErrorsFixture = """{"errors":["Something went wrong. Please try again later."]}""";

    private static async Task<ApiException> GetErrorAsync(
        HttpStatusCode status,
        byte[] body,
        Action<HttpResponseMessage>? configure = null,
        int maxRetries = 0)
    {
        var handler = new MockHttpHandler().EnqueueResponseBytes(status, body, configure);
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var client = new GistClient("tok", httpClient, new GistClientOptions { MaxRetries = maxRetries });
        return await Assert.ThrowsAnyAsync<ApiException>(() => client.TokenInfoAsync());
    }

    private static Task<ApiException> GetErrorAsync(HttpStatusCode status, string body, Action<HttpResponseMessage>? configure = null)
        => GetErrorAsync(status, Encoding.UTF8.GetBytes(body), configure);

    [Fact]
    [Trait("Case", "CORE-041")]
    public void ErrorClassesFormExpectedHierarchy()
    {
        Assert.True(typeof(Exception).IsAssignableFrom(typeof(GistException)));
        Assert.True(typeof(GistException).IsAssignableFrom(typeof(ConnectionException)));
        Assert.True(typeof(GistException).IsAssignableFrom(typeof(ApiException)));
        Assert.True(typeof(ApiException).IsAssignableFrom(typeof(RateLimitException)));
    }

    [Theory]
    [InlineData(400, typeof(BadRequestException))]
    [InlineData(401, typeof(AuthenticationException))]
    [InlineData(403, typeof(PermissionException))]
    [InlineData(404, typeof(NotFoundException))]
    [InlineData(422, typeof(UnprocessableEntityException))]
    [InlineData(429, typeof(RateLimitException))]
    [InlineData(500, typeof(ServerException))]
    [InlineData(502, typeof(ServerException))]
    [InlineData(503, typeof(ServerException))]
    [Trait("Case", "CORE-042")]
    public async Task StatusMappingSelectsDocumentedErrorSubclasses(int status, Type expectedType)
    {
        ApiException error = await GetErrorAsync((HttpStatusCode)status, []);

        Assert.IsType(expectedType, error);
        Assert.Equal(status, error.Status);
    }

    [Fact]
    [Trait("Case", "CORE-043")]
    public async Task OtherNonSuccessStatusReturnsPlainApiException()
    {
        ApiException error = await GetErrorAsync(HttpStatusCode.Conflict, []);

        Assert.IsType<ApiException>(error);
        Assert.Equal(409, error.Status);
    }

    [Fact]
    [Trait("Case", "CORE-044")]
    public async Task ErrorParserExtractsErrorsCodeMessageAndLowercaseHeaders()
    {
        const string body = """{"errors":[{"code":"validation_error","message":"Email is invalid","field":"email","value":"bad"}]}""";
        ApiException error = await GetErrorAsync(
            HttpStatusCode.BadRequest,
            body,
            response => response.Headers.TryAddWithoutValidation("X-Request-Id", "req-123"));

        Assert.IsType<BadRequestException>(error);
        Assert.Equal(400, error.Status);
        Assert.Equal("req-123", error.Headers["x-request-id"]);
        Assert.Equal(body, error.Body);
        Assert.Equal("validation_error", error.Code);
        Assert.Equal("Email is invalid", error.Message);
        JsonElement entry = Assert.Single(error.Errors);
        Assert.Equal("email", entry.GetProperty("field").GetString());
        Assert.Equal("bad", entry.GetProperty("value").GetString());
    }

    [Fact]
    [Trait("Case", "CORE-045")]
    public async Task RateLimitMessageBodyUsesMessageField()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.TooManyRequests,
            """{"message":"Too many requests. Retry later."}""");

        Assert.IsType<RateLimitException>(error);
        Assert.Equal("Too many requests. Retry later.", error.Message);
        Assert.Empty(error.Errors);
        Assert.Null(error.Code);
    }

    [Fact]
    [Trait("Case", "CORE-046")]
    public async Task ServerErrorBodyUsesErrorField()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.InternalServerError,
            """{"error":"Something went wrong"}""");

        Assert.IsType<ServerException>(error);
        Assert.Equal("Something went wrong", error.Message);
        Assert.Empty(error.Errors);
    }

    [Fact]
    [Trait("Case", "CORE-047")]
    public async Task ServiceUnavailableStringErrorsBecomeMessage()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.ServiceUnavailable,
            """{"status":"error","errors":"Service temporarily unavailable"}""");

        Assert.IsType<ServerException>(error);
        Assert.Equal("Service temporarily unavailable", error.Message);
        Assert.Empty(error.Errors);
    }

    [Fact]
    [Trait("Case", "CORE-048")]
    public async Task EmptyErrorBodyFallsBackToStatusAndKeepsRawBody()
    {
        ApiException error = await GetErrorAsync(HttpStatusCode.Unauthorized, string.Empty);

        Assert.IsType<AuthenticationException>(error);
        Assert.Equal("HTTP 401", error.Message);
        Assert.Empty(error.Errors);
        Assert.Null(error.Code);
        Assert.Equal(string.Empty, error.Body);
    }

    [Fact]
    [Trait("Case", "CORE-049")]
    public async Task NonJsonErrorBodyFallsBackToStatusAndKeepsRawBody()
    {
        const string html = "<html><body>Bad gateway</body></html>";
        ApiException error = await GetErrorAsync(HttpStatusCode.BadGateway, html);

        Assert.IsType<ServerException>(error);
        Assert.Equal("HTTP 502", error.Message);
        Assert.Empty(error.Errors);
        Assert.Equal(html, error.Body);
    }

    [Fact]
    [Trait("Case", "CORE-050")]
    public async Task ParsedJsonWithoutUsableMessageFallsBackToStatus()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.UnprocessableEntity,
            """{"errors":[{"code":"bad","message":""}]}""");

        Assert.Equal("HTTP 422", error.Message);
        Assert.Equal("bad", error.Code);
        Assert.Equal("""{"code":"bad","message":""}""", Assert.Single(error.Errors).GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-051")]
    public async Task InvalidUtf8InErrorMessageBodyIsScrubbed()
    {
        byte[] body = [.. Encoding.UTF8.GetBytes("{\"message\":\"bad "), 0xFF, .. Encoding.UTF8.GetBytes("\"}")];
        ApiException error = await GetErrorAsync(HttpStatusCode.BadRequest, body);

        Assert.IsType<BadRequestException>(error);
        Assert.Equal("bad \uFFFD", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-052")]
    public async Task InvalidUtf8InBinaryErrorBodyIsScrubbed()
    {
        byte[] body = [.. Encoding.UTF8.GetBytes("{\"errors\":[{\"code\":\"x\",\"message\":\"bad "), 0xFF, .. Encoding.UTF8.GetBytes("\"}]}")];
        ApiException error = await GetErrorAsync(HttpStatusCode.UnprocessableEntity, body);

        Assert.Equal("bad \uFFFD", error.Message);
        Assert.Equal("x", error.Code);
        Assert.Equal("bad \uFFFD", Assert.Single(error.Errors).GetProperty("message").GetString());
    }

    [Fact]
    [Trait("Case", "CORE-053")]
    public async Task InvalidUtf8InStringErrorsFieldIsScrubbed()
    {
        byte[] body = [.. Encoding.UTF8.GetBytes("{\"errors\":\""), 0xFF, .. Encoding.UTF8.GetBytes(" \"}")];
        ApiException error = await GetErrorAsync(HttpStatusCode.ServiceUnavailable, body);

        Assert.IsType<ServerException>(error);
        Assert.Equal("\uFFFD ", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-054")]
    public async Task ErrorsKeepsOnlyObjectEntriesAndReadsFirstObject()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.BadRequest,
            """{"errors":[null,5,{"code":"x","message":"Bad input"}]}""");

        JsonElement entry = Assert.Single(error.Errors);
        Assert.Equal("""{"code":"x","message":"Bad input"}""", entry.GetRawText());
        Assert.Equal("x", error.Code);
        Assert.Equal("Bad input", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-055")]
    public void DirectApiErrorConstructionStoresOnlyObjectErrorsEntries()
    {
        using JsonDocument document = JsonDocument.Parse("""[null,5,{"code":"x"}]""");
        JsonElement[] entries = document.RootElement.EnumerateArray().ToArray();

        var error = new ApiException("failed", status: 400, errors: entries);

        Assert.Equal("failed", error.Message);
        Assert.Equal("""{"code":"x"}""", Assert.Single(error.Errors).GetRawText());
    }

    [Fact]
    [Trait("Case", "CORE-056")]
    public async Task Http200ErrorBodyBuilderKeepsRealStatusAndHeaders()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.OK,
            """{"errors":["Failed to create article for en locale."]}""",
            response => response.Headers.TryAddWithoutValidation("X-Id", "1"));

        Assert.IsType<UnprocessableEntityException>(error);
        Assert.Equal(200, error.Status);
        Assert.Equal("Failed to create article for en locale.", error.Message);
        Assert.Equal("1", error.Headers["x-id"]);
    }

    [Fact]
    [Trait("Case", "CORE-057")]
    public async Task Http200ErrorBodyBuilderFallsBackToGenericMessage()
    {
        ApiException error = await GetErrorAsync(HttpStatusCode.OK, """{"errors":[422,""]}""");

        Assert.IsType<UnprocessableEntityException>(error);
        Assert.Equal("The API returned errors with HTTP 200", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-058")]
    public async Task FirstNonEmptyStringErrorIsMessageWhenNoObjectEntriesExist()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.UnprocessableEntity,
            """{"errors":["","Invalid email"]}""");

        Assert.Equal("Invalid email", error.Message);
        Assert.Empty(error.Errors);
    }

    [Fact]
    [Trait("Case", "CORE-059")]
    public async Task RateLimitErrorParsesLimitAndResetAtFromHeaders()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.TooManyRequests,
            string.Empty,
            response =>
            {
                response.Headers.TryAddWithoutValidation("x-ratelimit-limit", "100");
                response.Headers.TryAddWithoutValidation("x-ratelimit-reset", "1800000000");
            });

        var rateLimit = Assert.IsType<RateLimitException>(error);
        Assert.Equal(100L, rateLimit.Limit);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1800000000), rateLimit.ResetAt);
    }

    [Fact]
    [Trait("Case", "CORE-060")]
    public async Task RateLimitErrorLeavesLimitAndResetAtNullForUnparseableHeaders()
    {
        ApiException error = await GetErrorAsync(
            HttpStatusCode.TooManyRequests,
            string.Empty,
            response =>
            {
                response.Headers.TryAddWithoutValidation("x-ratelimit-limit", "nope");
                response.Headers.TryAddWithoutValidation("x-ratelimit-reset", "soon");
            });

        var rateLimit = Assert.IsType<RateLimitException>(error);
        Assert.Null(rateLimit.Limit);
        Assert.Null(rateLimit.ResetAt);
    }

    [Fact]
    public async Task NonObject400ErrorBodiesUseFallbackMessage()
    {
        ApiException error = await GetErrorAsync(HttpStatusCode.BadRequest, "[1,2,3]");

        Assert.IsType<BadRequestException>(error);
        Assert.Equal("HTTP 400", error.Message);
        Assert.Equal("[1,2,3]", error.Body);
    }

    [Fact]
    public async Task UnsupportedErrorBodiesWithSharedFixtureUseFirstStringMessage()
    {
        ApiException error = await GetErrorAsync(HttpStatusCode.NotFound, SharedErrorsFixture);

        Assert.Equal("Something went wrong. Please try again later.", error.Message);
        Assert.Empty(error.Errors);
    }
}
