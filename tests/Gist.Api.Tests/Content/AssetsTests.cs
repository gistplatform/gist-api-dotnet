using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Content;

public sealed class AssetsTests
{
    private const string AssetJson = """{"url":"https://cdn.getgist.com/a.png","content_type":"image/png","size":3}""";

    private static TestClientScope Scope(MockHttpHandler handler)
        => new(handler, new GistClientOptions(), new TestHooks().Build());

    private static async Task<string> CreateTempFileAsync(string prefix, string extension, string contents)
    {
        string path = Path.Combine(Path.GetTempPath(), $"{prefix}{Guid.NewGuid():N}{extension}");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(contents));
        return path;
    }

    [Fact]
    public async Task ReaderReturnsSameResourceInstance()
    {
        using var client = new GistClient("tok");
        AssetsResource resource = client.Assets;
        Assert.IsType<AssetsResource>(resource);
        Assert.Same(resource, client.Assets);
        AssetsResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => client.Assets)));
        Assert.All(threads, item => Assert.Same(resource, item));
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-015")]
    public async Task UploadPathUsesBasenameAsFilename()
    {
        string tempPath = await CreateTempFileAsync("avatar", ".png", "abc");
        try
        {
            var handler = new MockHttpHandler().EnqueueResponse(
                HttpStatusCode.Created,
                "{\"asset\":" + AssetJson + "}");
            using var scope = Scope(handler);

            JsonElement? result = await scope.Client.Assets.UploadAsync(tempPath);

            Assert.Equal(AssetJson, result!.Value.GetRawText());
            RecordedRequest request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.getgist.com/assets", request.Url);
            Assert.Contains($"filename=\"{Path.GetFileName(tempPath)}\"", request.BodyText);
            Assert.Contains("\r\n\r\nabc\r\n", request.BodyText);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-016")]
    public async Task UploadAcceptsPathAndUsesBasenameAsFilename()
    {
        string tempPath = await CreateTempFileAsync("avatar", ".png", "abc");
        try
        {
            var handler = new MockHttpHandler().EnqueueResponse(
                HttpStatusCode.Created,
                "{\"asset\":" + AssetJson + "}");
            using var scope = Scope(handler);

            JsonElement? result = await scope.Client.Assets.UploadAsync(tempPath);

            Assert.Equal(AssetJson, result!.Value.GetRawText());
            RecordedRequest request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.getgist.com/assets", request.Url);
            Assert.Contains($"filename=\"{Path.GetFileName(tempPath)}\"", request.BodyText);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-017")]
    public async Task UploadStreamUsesDefaultFilenameAndLeavesStreamOpenAtEnd()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"asset\":" + AssetJson + "}");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("hello"));

        JsonElement? result = await scope.Client.Assets.UploadAsync(stream);

        Assert.Equal(AssetJson, result!.Value.GetRawText());
        Assert.True(stream.CanRead);
        Assert.Equal(5, stream.Position);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
        Assert.Contains("Content-Disposition: form-data; name=\"file\"; filename=\"upload\"\r\n", request.BodyText);
        Assert.Contains("Content-Type: application/octet-stream\r\n\r\nhello\r\n", request.BodyText);
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-018")]
    public async Task UploadOpenFileLeavesFileOpenAndAtEnd()
    {
        string tempPath = await CreateTempFileAsync("report", ".txt", "abc");
        try
        {
            var handler = new MockHttpHandler().EnqueueResponse(
                HttpStatusCode.Created,
                "{\"asset\":" + AssetJson + "}");
            using var scope = Scope(handler);

            using (var stream = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                JsonElement? result = await scope.Client.Assets.UploadAsync(stream);

                Assert.Equal(AssetJson, result!.Value.GetRawText());
                Assert.True(stream.CanRead);
                Assert.Equal(3, stream.Position);
            }

            RecordedRequest request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.getgist.com/assets", request.Url);
            Assert.Contains($"filename=\"{Path.GetFileName(tempPath)}\"", request.BodyText);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-019")]
    public async Task UploadUsesExplicitFilenameAndContentType()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"asset\":" + AssetJson + "}");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("pdf-bytes"));

        JsonElement? result = await scope.Client.Assets.UploadAsync(
            stream,
            filename: "report.pdf",
            contentType: "application/pdf");

        Assert.Equal(AssetJson, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
        Assert.Contains(
            "Content-Disposition: form-data; name=\"file\"; filename=\"report.pdf\"\r\n" +
            "Content-Type: application/pdf\r\n\r\npdf-bytes\r\n",
            request.BodyText);
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-020")]
    public async Task UploadRemovesLineBreaksFromContentType()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"asset\":" + AssetJson + "}");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("x"));

        await scope.Client.Assets.UploadAsync(
            stream,
            filename: "a.png",
            contentType: "image/png\r\nX-Injected: 1");

        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
        Assert.Contains("Content-Type: image/pngX-Injected: 1\r\n\r\nx\r\n", request.BodyText);
        Assert.DoesNotContain("\r\nX-Injected", request.BodyText);
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-021")]
    public async Task UploadSendsExactBinaryMultipartBodyWithContentTypeAndLength()
    {
        byte[] data = [0xFF, 0x00, 0x01];
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"asset\":" + AssetJson + "}");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(data);

        JsonElement? result = await scope.Client.Assets.UploadAsync(stream, filename: "bin.dat");

        Assert.Equal(AssetJson, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
        const string contentTypePrefix = "multipart/form-data; boundary=";
        string contentType = request.ContentHeader("Content-Type")!;
        Assert.StartsWith(contentTypePrefix, contentType);
        string boundary = contentType[contentTypePrefix.Length..];
        Assert.Matches("^GistAPI-[0-9a-f]{32}$", boundary);
        byte[] expected = [.. Encoding.UTF8.GetBytes(
            $"--{boundary}\r\n" +
            "Content-Disposition: form-data; name=\"file\"; filename=\"bin.dat\"\r\n" +
            "Content-Type: application/octet-stream\r\n\r\n"),
            .. data,
            .. Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n")];
        Assert.Equal(expected, request.Body);
        Assert.Equal(
            expected.Length.ToString(CultureInfo.InvariantCulture),
            request.ContentHeader("Content-Length"));
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-022")]
    public async Task UploadSanitisesQuotesNewlinesAndBackslashesInFilename()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"asset\":" + AssetJson + "}");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        await scope.Client.Assets.UploadAsync(stream, filename: "a\"b\nc\\d\r");

        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
        Assert.Contains("filename=\"a%22bc%5Cd\"\r\n", request.BodyText);
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-023")]
    public async Task UploadRejectsNonStreamNonPathBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);

        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.Assets.UploadAsync(42));

        Assert.Equal("file must be an IO or a path", error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-024")]
    public async Task UploadDoesNotRetry503()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"status":"error","errors":"Unavailable"}""");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        ServerException error = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.Assets.UploadAsync(stream));

        Assert.Equal(503, error.Status);
        Assert.Equal("Unavailable", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-025")]
    public async Task UploadRaisesOnHttp200ErrorsBody()
    {
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.Assets.UploadAsync(stream));

        Assert.Equal("x", error.Message);
        Assert.Equal(200, error.Status);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
    }

    [Fact]
    [Trait("Operation", "assets.upload")]
    [Trait("Case", "RES-026")]
    public async Task UploadReturnsUnwrappedAssetObject()
    {
        var handler = new MockHttpHandler().EnqueueResponse(
            HttpStatusCode.Created,
            "{\"asset\":" + AssetJson + ",\"extra\":\"ignored\"}");
        using var scope = Scope(handler);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("abc"));

        JsonElement? result = await scope.Client.Assets.UploadAsync(stream);

        Assert.Equal(AssetJson, result!.Value.GetRawText());
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/assets", request.Url);
    }
}
