using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests;

public sealed class RequestHelperTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) CreateClient(
        string token = "tok",
        GistClientOptions? options = null,
        MockHttpHandler? handler = null)
    {
        return TestClientFactory.Create(token, options, handler);
    }

    [Fact]
    [Trait("Case", "CORE-092")]
    public void TransportRepresentationHidesAccessToken()
    {
        var handler = new MockHttpHandler();
        using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var transport = new GistTransport(
            "tok",
            new GistClientOptions { BaseUrl = "https://api.getgist.com" },
            httpClient,
            hooks: null);

        string text = transport.ToString();

        Assert.Contains("https://api.getgist.com", text);
        Assert.DoesNotContain("tok", text);
    }

    [Fact]
    [Trait("Case", "CORE-093")]
    public async Task TransportRequestSendsStandardHeadersAndNoContentTypeOnGet()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[]}""");

        JsonElement? result = await client.GetAsync("/teams");

        Assert.Equal("""{"teams":[]}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/teams", request.Url);
        Assert.Equal("Bearer tok", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Equal($"gist-api-dotnet/1.0.0 dotnet/{Environment.Version}", request.Header("User-Agent"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "CORE-094")]
    public async Task TransportRequestDropsNullQueryValues()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");

        JsonElement? result = await client.GetAsync(
            "/contacts",
            new Dictionary<string, object?> { ["page"] = 2, ["per_page"] = 10, ["skip"] = null });

        Assert.Equal("{}", result!.Value.GetRawText());
        Assert.Equal("https://api.getgist.com/contacts?page=2&per_page=10", Assert.Single(handler.Requests).Url);
    }

    [Fact]
    [Trait("Case", "CORE-095")]
    public async Task TransportRequestFormEncodesSpecialQueryCharacters()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");

        JsonElement? result = await client.GetAsync(
            "/contacts",
            new Dictionary<string, object?> { ["email"] = "a+b@example.com" });

        Assert.Equal("{}", result!.Value.GetRawText());
        Assert.Equal("https://api.getgist.com/contacts?email=a%2Bb%40example.com", Assert.Single(handler.Requests).Url);
    }

    [Fact]
    [Trait("Case", "CORE-096")]
    public async Task TransportRequestMergesNewQueryParametersWithQueryInPath()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");

        JsonElement? result = await client.GetAsync(
            "/contacts?status=active",
            new Dictionary<string, object?> { ["page"] = 2, ["q"] = null });

        Assert.Equal("{}", result!.Value.GetRawText());
        Assert.Equal("https://api.getgist.com/contacts?status=active&page=2", Assert.Single(handler.Requests).Url);
    }

    [Fact]
    public async Task JsonBodyPreservesExplicitNullsUnknownKeysAndCallerInput()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");
        var nested = new Dictionary<string, object?> { ["x"] = 1 };
        var body = new Dictionary<string, object?>
        {
            ["email"] = "a@example.com",
            ["company_external_id"] = null,
            ["unknown_field"] = nested,
            ["tags"] = new[] { "a" },
        };

        await client.PostAsync("/contacts", body);

        Assert.Equal(
            """{"email":"a@example.com","company_external_id":null,"unknown_field":{"x":1},"tags":["a"]}""",
            Assert.Single(handler.Requests).BodyText);
        Assert.True(body.ContainsKey("company_external_id"));
        Assert.Null(body["company_external_id"]);
        Assert.Equal(1, nested["x"]);
    }

    [Fact]
    [Trait("Case", "CORE-097")]
    public async Task TransportRequestSendsJsonBodyWithContentTypeOnPostAndParsesResponse()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"contact":{"id":7}}""");

        JsonElement? result = await client.PostAsync(
            "/contacts",
            new Dictionary<string, object?> { ["email"] = "a@example.com" });

        Assert.Equal("""{"contact":{"id":7}}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("""{"email":"a@example.com"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "CORE-098")]
    public async Task TransportRequestSendsJsonBodyOnPatch()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"contact":{"id":7}}""");

        JsonElement? result = await client.PatchAsync(
            "/contacts/7",
            new Dictionary<string, object?> { ["name"] = "Ada" });

        Assert.Equal("""{"contact":{"id":7}}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("""{"name":"Ada"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "CORE-099")]
    public async Task TransportRequestSendsJsonBodyOnDeleteAndReturnsNullForEmptyResponse()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, string.Empty);

        JsonElement? result = await client.DeleteAsync(
            "/contacts",
            body: new Dictionary<string, object?> { ["ids"] = new[] { 1, 2 } });

        Assert.Null(result);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("""{"ids":[1,2]}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Case", "CORE-100")]
    public async Task TransportRequestReturnsNullForEmptyOrWhitespaceOnlySuccessBodies()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, string.Empty);
        handler.EnqueueResponse(HttpStatusCode.NoContent, " \n ");

        Assert.Null(await client.GetAsync("/empty"));
        Assert.Null(await client.GetAsync("/blank"));
    }

    [Fact]
    [Trait("Case", "CORE-101")]
    public async Task TransportRequestRaisesApiExceptionForInvalidJsonInSuccessResponse()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            "<html>",
            response => response.Headers.TryAddWithoutValidation("X-Trace", "abc"));

        ApiException error = await Assert.ThrowsAnyAsync<ApiException>(() => client.GetAsync("/html"));

        Assert.IsType<ApiException>(error);
        Assert.Equal("Invalid JSON in response (HTTP 200)", error.Message);
        Assert.Equal(200, error.Status);
        Assert.Equal("abc", error.Headers["x-trace"]);
        Assert.Equal("<html>", error.Body);
        Assert.Empty(error.Errors);
        Assert.Null(error.Code);
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-102")]
    public async Task TransportRequestRaisesMappedErrorForNonSuccessResponse()
    {
        const string body = """{"errors":[{"code":"not_found","message":"Team not found","field":null,"value":null}]}""";
        var (client, handler, httpClient) = CreateClient(options: new GistClientOptions { MaxRetries = 0 });
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.NotFound, body);

        ApiException error = await Assert.ThrowsAnyAsync<ApiException>(() => client.GetAsync("/teams/9"));

        Assert.IsType<NotFoundException>(error);
        Assert.Equal(404, error.Status);
        Assert.Equal("not_found", error.Code);
        Assert.Equal("Team not found", error.Message);
        Assert.Equal("""{"code":"not_found","message":"Team not found","field":null,"value":null}""", Assert.Single(error.Errors).GetRawText());
        Assert.Single(handler.Requests);
    }

    [Fact]
    [Trait("Case", "CORE-103")]
    public async Task GetLinkRequestsForeignHostLinkAgainstBaseUrlOnly()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}]}""");

        JsonElement? result = await client.GetLinkAsync("https://evil.example/teams?page=2");

        Assert.Equal("""{"teams":[{"id":2}]}""", result!.Value.GetRawText());
        Assert.Equal("https://api.getgist.com/teams?page=2", Assert.Single(handler.Requests).Url);
    }

    [Fact]
    [Trait("Case", "CORE-104")]
    public async Task GetLinkStripsBaseUrlPathPrefixFromLinkPath()
    {
        var (client, handler, httpClient) = CreateClient(
            options: new GistClientOptions { BaseUrl = "https://x.test/api" });
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"teams":[{"id":2}]}""");

        JsonElement? result = await client.GetLinkAsync("https://x.test/api/teams?page=2");

        Assert.Equal("""{"teams":[{"id":2}]}""", result!.Value.GetRawText());
        Assert.Equal("https://x.test/api/teams?page=2", Assert.Single(handler.Requests).Url);
    }

    [Fact]
    [Trait("Case", "CORE-105")]
    public async Task PageRequestSendsJsonBodyWithPost()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"conversations":[]}""");

        JsonElement? result = await client.FollowLinkAsync(
            "https://api.getgist.com/conversations/search?page=2",
            HttpMethod.Post,
            new Dictionary<string, object?> { ["filter_query"] = Array.Empty<object?>() },
            expect: "conversations");

        Assert.Equal("""{"conversations":[]}""", result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("https://api.getgist.com/conversations/search?page=2", request.Url);
        Assert.Equal("""{"filter_query":[]}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    public async Task EncodedPathSegmentsPreserveEscapesThroughRequestUri()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");

        const string rawSegment = "a.b/c d+e@f~g*h\"é";
        string segment = GistClient.EncodePathSegment(rawSegment);
        string path = GistClient.BuildPath("contacts", rawSegment);
        await client.GetAsync(path);

        Assert.Equal("a%2Eb%2Fc%20d%2Be%40f%7Eg*h%22%C3%A9", segment);
        Assert.Equal("/contacts/a%2Eb%2Fc%20d%2Be%40f%7Eg*h%22%C3%A9", path);
        Assert.Equal(
            "https://api.getgist.com/contacts/a%2Eb%2Fc%20d%2Be%40f%7Eg*h%22%C3%A9",
            Assert.Single(handler.Requests).OriginalString);
    }

    [Theory]
    [InlineData(null, "id is required")]
    [InlineData("", "id is required")]
    [InlineData("   ", "id is required")]
    [InlineData(".", "id is invalid")]
    [InlineData("..", "id is invalid")]
    public void RequireIdRejectsMissingBlankAndDotSegments(object? value, string expectedMessage)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => GistClient.RequireId(value));

        Assert.Equal(expectedMessage, error.Message);
    }

    [Fact]
    public void RequireIdAcceptsStringsIntegersAndNamedParents()
    {
        Assert.Equal("123", GistClient.RequireId(123));
        Assert.Equal("abc", GistClient.RequireId("abc", "contact_id"));
        ArgumentException error = Assert.Throws<ArgumentException>(() => GistClient.RequireId(null, "contact_id"));
        Assert.Equal("contact_id is required", error.Message);
        Assert.Throws<ArgumentException>(() => GistClient.RequireId(true));
    }

    [Fact]
    public async Task QueryEncodingHandlesArraysBooleansNumbersSpacesAndEmptyQuery()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");

        await client.GetAsync(
            "/contacts",
            new Dictionary<string, object?>
            {
                ["text"] = "a b",
                ["active"] = false,
                ["count"] = 0,
                ["ids"] = new[] { 1, 2 },
                ["skip"] = null,
            });
        await client.GetAsync(
            "/contacts",
            new Dictionary<string, object?> { ["skip"] = null });

        Assert.Equal(
            "https://api.getgist.com/contacts?text=a+b&active=false&count=0&ids=1&ids=2",
            handler.Requests[0].Url);
        Assert.Equal("https://api.getgist.com/contacts", handler.Requests[1].Url);
    }

    [Fact]
    public void AttributeCopiesAndForcedFieldsNeverMutateCallerInput()
    {
        var nested = new Dictionary<string, object?> { ["nested"] = true };
        var original = new Dictionary<string, object?>
        {
            ["id"] = 1,
            ["name"] = "Old",
            ["custom"] = nested,
        };

        Dictionary<string, object?> merged = GistClient.WithForcedFields(
            original,
            ("name", "New"),
            ("id", 2));

        Assert.Equal("New", merged["name"]);
        Assert.Equal(2, merged["id"]);
        Assert.Same(nested, merged["custom"]);
        Assert.Equal("Old", original["name"]);
        Assert.Equal(1, original["id"]);
        Assert.Equal(true, nested["nested"]);
    }

    [Fact]
    public void LookupParameterRejectionNamesKeysAndReplacement()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => GistClient.RejectLookupParams(
            new Dictionary<string, object?> { ["external_id"] = "x", ["domain"] = "d" },
            ["external_id", "domain"],
            "companies.find_by"));

        Assert.Contains("external_id", error.Message);
        Assert.Contains("domain", error.Message);
        Assert.Contains("companies.find_by", error.Message);
        Assert.Equal("x", GistClient.RequirePresent("external_id", "x"));
        Assert.Throws<ArgumentException>(() => GistClient.RequirePresent("external_id", " "));
    }

    [Fact]
    public async Task MultipartUploadPayloadHasExactFormatHeadersAndSanitisedFilename()
    {
        var (client, handler, httpClient) = CreateClient();
        using var _ = client;
        using var __ = httpClient;
        byte[] data = [0x89, 0x50, 0x4E, 0x47];
        var payload = await GistClient.CreateUploadPayloadAsync(
            new MemoryStream(data, writable: false),
            filename: "evil\"\r\n\\name.png",
            contentType: "image/png\r\nX-Bad: 1",
            cancellationToken: CancellationToken.None);
        handler.EnqueueResponse(HttpStatusCode.OK, """{"asset":{"url":"https://cdn.test/a.png"}}""");

        JsonElement? result = await client.PostMultipartAsync("/assets", payload, envelope: "asset", expect: "asset");

        Assert.Equal("""{"url":"https://cdn.test/a.png"}""", result!.Value.GetRawText());
        Assert.Matches(new Regex("^GistAPI-[0-9a-f]{32}$"), payload.Boundary);
        string expectedPrefix =
            $"--{payload.Boundary}\r\n" +
            "Content-Disposition: form-data; name=\"file\"; filename=\"evil%22%5Cname.png\"\r\n" +
            "Content-Type: image/pngX-Bad: 1\r\n\r\n";
        byte[] expectedBody = [.. Encoding.UTF8.GetBytes(expectedPrefix), .. data, .. Encoding.UTF8.GetBytes($"\r\n--{payload.Boundary}--\r\n")];
        Assert.Equal(expectedBody, payload.Body);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(expectedBody, request.Body);
        Assert.Equal($"multipart/form-data; boundary={payload.Boundary}", request.ContentHeader("Content-Type"));
        Assert.Equal(expectedBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), request.ContentHeader("Content-Length"));
        Assert.DoesNotContain("application/json", request.ContentHeader("Content-Type") ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadPathAndStreamOwnershipBehavePerContract()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"gist-upload-{Guid.NewGuid():N}.bin");
        byte[] data = [1, 2, 3, 4, 5];
        await File.WriteAllBytesAsync(tempPath, data);
        try
        {
            MultipartPayload fromPath = await GistClient.CreateUploadPayloadAsync(tempPath, null, null, CancellationToken.None);
            Assert.Contains($"filename=\"{Path.GetFileName(tempPath)}\"", Encoding.UTF8.GetString(fromPath.Body));
            Assert.Contains("Content-Type: application/octet-stream\r\n\r\n", Encoding.UTF8.GetString(fromPath.Body));
        }
        finally
        {
            File.Delete(tempPath);
        }

        var stream = new MemoryStream(data, writable: false);
        await stream.ReadAsync(data.AsMemory(0, 2));
        long positionBefore = stream.Position;
        MultipartPayload fromStream = await GistClient.CreateUploadPayloadAsync(stream, null, null, CancellationToken.None);

        Assert.True(stream.CanRead);
        Assert.Equal(stream.Length, stream.Position);
        Assert.Equal(2, positionBefore);
        Assert.Contains("filename=\"upload\"", Encoding.UTF8.GetString(fromStream.Body));
        Assert.Throws<ArgumentException>(() => GistClient.CreateUploadPayloadAsync(null, null, null, CancellationToken.None).GetAwaiter().GetResult());
        Assert.Throws<ArgumentException>(() => GistClient.CreateUploadPayloadAsync(123, null, null, CancellationToken.None).GetAwaiter().GetResult());
    }
}
