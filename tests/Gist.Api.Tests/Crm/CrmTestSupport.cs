using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Crm;

internal static class CrmTestSupport
{
    internal static TestClientScope CreateScope(MockHttpHandler handler)
        => new(handler, new GistClientOptions { MaxRetries = 0 }, new TestHooks().Build());

    internal static Dictionary<string, object?> Query(params (string Key, object? Value)[] entries)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach ((string key, object? value) in entries)
        {
            result[key] = value;
        }

        return result;
    }

    internal static void AssertRequest(RecordedRequest request, HttpMethod method, string url, string? body = null)
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        if (body is null)
        {
            Assert.Empty(request.Body);
        }
        else
        {
            Assert.Equal(body, request.BodyText);
        }
    }

    internal static void AssertSingleRecordPage(
        Page page,
        string expectedRecordJson,
        MockHttpHandler handler,
        string expectedUrl)
    {
        JsonElement record = Assert.Single(page);
        Assert.Equal(expectedRecordJson, record.GetRawText());
        AssertRequest(Assert.Single(handler.Requests), HttpMethod.Get, expectedUrl);
    }
}
