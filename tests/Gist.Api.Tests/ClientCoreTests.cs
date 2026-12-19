using System.Reflection;

namespace Gist.Api.Tests;

public sealed class ClientCoreTests
{
    [Fact]
    [Trait("Case", "CORE-001")]
    public void DefaultsToPublicApiBaseUrl()
    {
        using var client = new GistClient("tok");

        Assert.Equal("https://api.getgist.com", GistClient.DefaultBaseUrl);
        Assert.Equal("https://api.getgist.com", client.BaseUrl);
    }

    [Fact]
    [Trait("Case", "CORE-002")]
    public void RejectsNullToken()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => new GistClient(null!));

        Assert.Equal("access_token is required", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [Trait("Case", "CORE-003")]
    public void RejectsBlankToken(string token)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => new GistClient(token));

        Assert.Equal("access_token is required", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-005")]
    public void RejectsControlCharactersInTokenWithoutEchoingIt()
    {
        const string token = "secret-value\r\nX-Injected: evil";

        ArgumentException error = Assert.Throws<ArgumentException>(() => new GistClient(token));

        Assert.Equal("access_token contains invalid characters", error.Message);
        Assert.DoesNotContain("secret-value", error.Message);
        Assert.DoesNotContain("Injected", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-006")]
    public void StripsTrailingSlashFromBaseUrl()
    {
        using var client = new GistClient("tok", new GistClientOptions { BaseUrl = "https://example.test/" });

        Assert.Equal("https://example.test", client.BaseUrl);
    }

    [Theory]
    [InlineData("ftp://x")]
    [InlineData("nope")]
    [Trait("Case", "CORE-008")]
    public void RejectsInvalidBaseUrlValues(string baseUrl)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(
            () => new GistClient("tok", new GistClientOptions { BaseUrl = baseUrl }));

        Assert.Equal("base_url must be an http(s) URL", error.Message);
    }

    [Theory]
    [InlineData("https://u:p@x.test")]
    [InlineData("https://x.test?a=1")]
    [InlineData("https://x.test#f")]
    [Trait("Case", "CORE-009")]
    public void RejectsBaseUrlWithCredentialsQueryOrFragment(string baseUrl)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(
            () => new GistClient("tok", new GistClientOptions { BaseUrl = baseUrl }));

        Assert.Equal("base_url must be an http(s) URL without credentials, query or fragment", error.Message);
    }

    [Fact]
    [Trait("Case", "CORE-010")]
    public void RejectsNegativeMaxRetries()
    {
        Assert.Throws<ArgumentException>(
            () => new GistClient("tok", new GistClientOptions { MaxRetries = -1 }));
    }

    [Fact]
    [Trait("Case", "CORE-011")]
    public void RejectsNonIntegerMaxRetriesViaStaticType()
    {
        Assert.Equal(typeof(int), typeof(GistClientOptions).GetProperty(nameof(GistClientOptions.MaxRetries))!.PropertyType);
    }

    [Fact]
    [Trait("Case", "CORE-012")]
    public void AcceptsZeroMaxRetries()
    {
        using var client = new GistClient("tok", new GistClientOptions { MaxRetries = 0 });

        Assert.Equal("https://api.getgist.com", client.BaseUrl);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("read")]
    [Trait("Case", "CORE-013")]
    public void RejectsNonPositiveTimeouts(string option)
    {
        Assert.Equal(typeof(TimeSpan), typeof(GistClientOptions).GetProperty(nameof(GistClientOptions.OpenTimeout))!.PropertyType);
        Assert.Equal(typeof(TimeSpan), typeof(GistClientOptions).GetProperty(nameof(GistClientOptions.ReadTimeout))!.PropertyType);

        foreach (TimeSpan value in new[] { TimeSpan.Zero, TimeSpan.FromSeconds(-1) })
        {
            var options = new GistClientOptions();
            if (option == "open")
            {
                options.OpenTimeout = value;
            }
            else
            {
                options.ReadTimeout = value;
            }

            Assert.Throws<ArgumentException>(() => new GistClient("tok", options));
        }
    }

    [Fact]
    [Trait("Case", "CORE-014")]
    public void RepresentationHidesAccessToken()
    {
        using var client = new GistClient("tok");

        string text = client.ToString();

        Assert.Contains("https://api.getgist.com", text);
        Assert.DoesNotContain("tok", text);
    }

    [Fact]
    [Trait("Case", "CORE-015")]
    public void RepresentationShowsCustomBaseUrlWithoutCredentials()
    {
        using var client = new GistClient("tok", new GistClientOptions { BaseUrl = "https://example.test" });

        string text = client.ToString();

        Assert.Contains("https://example.test", text);
        Assert.DoesNotContain("tok", text);
    }

    [Fact]
    [Trait("Case", "CORE-016")]
    public void ExposesNoTokenReader()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        string[] names = ["AccessToken", "Token", "access_token", "token"];

        foreach (string name in names)
        {
            Assert.Null(typeof(GistClient).GetProperty(name, flags));
            Assert.Null(typeof(GistClient).GetField(name, flags));
            Assert.Null(typeof(GistClient).GetMethod(name, flags));
        }
    }
}
