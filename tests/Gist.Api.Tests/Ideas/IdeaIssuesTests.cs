using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Ideas;

public sealed class IdeaIssuesTests
{
    private const string LinearIssueJson =
        """{"id":7,"provider":"linear","identifier":"ENG-7","title":"Export reports","url":"https://linear.app/acme/issue/ENG-7","state":"In Progress","state_type":"started","sync":false,"updated_at":"2026-12-01T09:00:00.000Z"}""";

    private static readonly string ExternalIssueJson = LinearIssueJson
        .Replace("\"id\":7", "\"id\":8", StringComparison.Ordinal)
        .Replace("\"provider\":\"linear\"", "\"provider\":\"app-27\",\"external_id\":\"ext-7\"", StringComparison.Ordinal)
        .Replace("https://linear.app/acme/issue/ENG-7", "https://issues.example/E-7", StringComparison.Ordinal);

    private static readonly string SecondExternalIssueJson = ExternalIssueJson
        .Replace("\"id\":8", "\"id\":12", StringComparison.Ordinal)
        .Replace("\"external_id\":\"ext-7\"", "\"external_id\":\"ext-12\"", StringComparison.Ordinal)
        .Replace("\"identifier\":\"ENG-7\"", "\"identifier\":\"ENG-12\"", StringComparison.Ordinal);

    private static readonly string GitHubIssueJson = LinearIssueJson
        .Replace("\"id\":7", "\"id\":9", StringComparison.Ordinal)
        .Replace("\"provider\":\"linear\"", "\"provider\":\"github\"", StringComparison.Ordinal)
        .Replace("\"identifier\":\"ENG-7\"", "\"identifier\":\"acme/widgets#8\"", StringComparison.Ordinal)
        .Replace("https://linear.app/acme/issue/ENG-7", "https://github.com/acme/widgets/issues/8", StringComparison.Ordinal);

    private static readonly string JiraIssueJson = LinearIssueJson
        .Replace("\"id\":7", "\"id\":10", StringComparison.Ordinal)
        .Replace("\"provider\":\"linear\"", "\"provider\":\"jira\"", StringComparison.Ordinal)
        .Replace("https://linear.app/acme/issue/ENG-7", "https://acme.atlassian.net/browse/ENG-7", StringComparison.Ordinal);

    private const string ProviderSummaryJson =
        """{"provider":"app-27","name":"Acme Issues","revision":"r1","states":["open","started"],"enabled":true,"mapping":{}}""";

    private const string GitHubDestinationJson =
        """{"repository":"acme/widgets","repository_id":"33","visibility":"private"}""";

    private const string JiraDestinationJson =
        """{"site_id":"site-1","project_id":"100","project_name":"ENG","issue_type_id":"10001","issue_type_name":"Task","create_enabled":true,"required_fields":[],"revision":"jira-r1"}""";

    private static readonly string UpdatedListJson =
        "{\"issues\":[" + LinearIssueJson + "," + ExternalIssueJson + "," + GitHubIssueJson + ","
        + JiraIssueJson + "],\"providers\":[" + ProviderSummaryJson + "],\"github_destination\":"
        + GitHubDestinationJson + ",\"jira_destination\":" + JiraDestinationJson + ",\"extra\":\"kept\"}";

    private static TestClientScope Scope(
        MockHttpHandler handler,
        GistClientOptions? options = null,
        TestHooks? hooks = null,
        string token = "tok")
        => new(handler, options ?? new GistClientOptions(), (hooks ?? new TestHooks()).Build(), token);

    private static void AssertGet(RecordedRequest request, string url, string token = "tok")
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal($"Bearer {token}", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
        Assert.Empty(request.Body);
    }

    private static void AssertJsonRequest(
        RecordedRequest request,
        HttpMethod method,
        string url,
        string body,
        string token = "tok")
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal($"Bearer {token}", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
        Assert.Equal(body, request.BodyText);
    }

    private static void AssertBodylessRequest(
        RecordedRequest request,
        HttpMethod method,
        string url,
        string token = "tok")
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(url, request.Url);
        Assert.Equal($"Bearer {token}", request.Header("Authorization"));
        Assert.Equal("application/json", request.Header("Accept"));
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
        Assert.Empty(request.Body);
    }

    private static void AssertUpdatedListResult(JsonElement? result)
    {
        Assert.Equal(UpdatedListJson, result!.Value.GetRawText());
        Assert.Equal(ProviderSummaryJson, result.Value.GetProperty("providers")[0].GetRawText());
        Assert.Equal(GitHubDestinationJson, result.Value.GetProperty("github_destination").GetRawText());
        Assert.Equal(JiraDestinationJson, result.Value.GetProperty("jira_destination").GetRawText());
        Assert.Equal("kept", result.Value.GetProperty("extra").GetString());
        Assert.False(result.Value.TryGetProperty("next_page", out _));
    }

    private const string StatusEventJson =
        """{"delivery_id":"123e4567-e89b-12d3-a456-426614174000","timestamp":1800000000,"external_id":"ext-7","state_type":"completed"}""";

    private static Dictionary<string, object?> StatusEventAttributes(string externalId = "ext-7")
        => new()
        {
            ["delivery_id"] = "123e4567-e89b-12d3-a456-426614174000",
            ["timestamp"] = 1_800_000_000,
            ["external_id"] = externalId,
            ["state_type"] = "completed",
        };

    [Fact]
    [Trait("Operation", "idea_issues.list")]
    [Trait("Case", "RES-375")]
    public async Task ListFetchesWholeIssuesBodyWithoutPagingOrUnwrapping()
    {
        const string url = "https://api.getgist.com/ideas/42/issues";
        string body = "{\"issues\":[" + LinearIssueJson + "]}";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, body);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.ListAsync(42);

        Assert.Equal(body, result!.Value.GetRawText());
        Assert.Equal(7, result.Value.GetProperty("issues")[0].GetProperty("id").GetInt32());
        Assert.False(result.Value.TryGetProperty("next_page", out _));
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "idea_issues.list")]
    [Trait("Case", "RES-376")]
    public async Task ListPreservesProvidersAndDestinationsMetadataAlongsideIssues()
    {
        const string url = "https://api.getgist.com/ideas/42/issues";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, UpdatedListJson);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.ListAsync(42);

        Assert.Equal(UpdatedListJson, result!.Value.GetRawText());
        JsonElement issues = result.Value.GetProperty("issues");
        Assert.Equal(4, issues.GetArrayLength());
        Assert.Equal("ext-7", issues[1].GetProperty("external_id").GetString());
        Assert.Equal(ProviderSummaryJson, result.Value.GetProperty("providers")[0].GetRawText());
        Assert.Equal(GitHubDestinationJson, result.Value.GetProperty("github_destination").GetRawText());
        Assert.Equal(JiraDestinationJson, result.Value.GetProperty("jira_destination").GetRawText());
        Assert.True(result.Value.GetProperty("jira_destination").GetProperty("create_enabled").GetBoolean());
        Assert.Empty(result.Value.GetProperty("jira_destination").GetProperty("required_fields").EnumerateArray());
        Assert.Equal("kept", result.Value.GetProperty("extra").GetString());
        Assert.False(result.Value.TryGetProperty("next_page", out _));
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    [Trait("Operation", "idea_issues.search")]
    [Trait("Case", "RES-377")]
    public async Task SearchPostsProviderAndQueryAndReturnsWholeIssuesBody()
    {
        const string url = "https://api.getgist.com/ideas/42/issues/search";
        const string issue =
            """{"external_id":"ext-7","identifier":"ENG-7","title":"Export report","url":"https://issues.example/E-7","state":"Open","state_type":"open"}""";
        string body = "{\"issues\":[" + issue + "]}";
        var attributes = new Dictionary<string, object?>
        {
            ["provider"] = "app-27",
            ["query"] = "Export report",
        };
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, body);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.SearchAsync(42, attributes);

        Assert.Equal(body, result!.Value.GetRawText());
        Assert.Equal("ext-7", result.Value.GetProperty("issues")[0].GetProperty("external_id").GetString());
        Assert.Equal(2, attributes.Count);
        Assert.Equal("app-27", attributes["provider"]);
        Assert.Equal("Export report", attributes["query"]);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"provider":"app-27","query":"Export report"}""");
        Assert.DoesNotContain("?", handler.Requests[0].Url, StringComparison.Ordinal);
        Assert.False(result.Value.TryGetProperty("next_page", out _));
    }

    [Fact]
    [Trait("Operation", "idea_issues.search")]
    [Trait("Case", "RES-378")]
    public async Task SearchWorksWithReadOnlyKeyAsSinglePostAndNeverPaginates()
    {
        const string url = "https://api.getgist.com/ideas/42/issues/search";
        var attributes = new Dictionary<string, object?>
        {
            ["provider"] = "app-27",
            ["query"] = "Export",
        };
        string body = "{\"issues\":[" + ExternalIssueJson + "," + SecondExternalIssueJson
            + "],\"providers\":[" + ProviderSummaryJson + "],\"extra\":\"kept\"}";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, body);
        using var scope = Scope(handler, token: "sk-gist-read-only");

        JsonElement? result = await scope.Client.IdeaIssues.SearchAsync(42, attributes);

        Assert.Equal(body, result!.Value.GetRawText());
        JsonElement issues = result.Value.GetProperty("issues");
        Assert.Equal("ext-7", issues[0].GetProperty("external_id").GetString());
        Assert.Equal("ext-12", issues[1].GetProperty("external_id").GetString());
        Assert.Equal(ProviderSummaryJson, result.Value.GetProperty("providers")[0].GetRawText());
        Assert.Equal("kept", result.Value.GetProperty("extra").GetString());
        Assert.False(result.Value.TryGetProperty("next_page", out _));
        Assert.Equal(2, attributes.Count);
        Assert.Equal("app-27", attributes["provider"]);
        Assert.Equal("Export", attributes["query"]);
        Assert.DoesNotContain("confirm", attributes.Keys);
        Assert.DoesNotContain("request_id", attributes.Keys);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"provider":"app-27","query":"Export"}""",
            "sk-gist-read-only");
        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get || request.Url != url);
    }

    [Fact]
    [Trait("Operation", "idea_issues.create")]
    [Trait("Case", "RES-379")]
    public async Task CreateLinksLinearIssueWithOnePostAndReturnsWholeUpdatedListResult()
    {
        const string url = "https://api.getgist.com/ideas/42/issues";
        string body = "{\"issues\":[" + LinearIssueJson
            + "],\"jira_destination\":{\"revision\":\"jira-r1\",\"required_fields\":[]}}";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, body);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.CreateAsync(
            42,
            new Dictionary<string, object?> { ["identifier"] = "ENG-7" });

        Assert.Equal(body, result!.Value.GetRawText());
        Assert.Equal(
            """{"revision":"jira-r1","required_fields":[]}""",
            result.Value.GetProperty("jira_destination").GetRawText());
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            """{"identifier":"ENG-7"}""");
        foreach (string key in new[] { "provider", "title", "request_id", "confirm" })
        {
            Assert.DoesNotContain($"\"{key}\"", handler.Requests[0].BodyText, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(
            handler.Requests,
            request => request.Method == HttpMethod.Get || request.Url != url);
    }

    [Fact]
    [Trait("Operation", "idea_issues.create")]
    [Trait("Case", "RES-380")]
    public async Task CreateLinksAndCreatesAcrossProvidersAndSurfacesStaleAndReusedKeyConflicts()
    {
        const string url = "https://api.getgist.com/ideas/42/issues";
        const string conflictBody =
            """{"errors":[{"code":"not_valid","field":"issue","value":null,"message":"Check the linked issues and request ID"}]}""";
        var handler = new MockHttpHandler();
        for (int index = 0; index < 7; index++)
        {
            handler.EnqueueResponse(HttpStatusCode.OK, UpdatedListJson);
        }

        handler
            .EnqueueResponse(HttpStatusCode.Conflict, conflictBody)
            .EnqueueResponse(HttpStatusCode.Conflict, conflictBody);
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        var linearAttrs = new Dictionary<string, object?>
        {
            ["title"] = "Export reports",
            ["request_id"] = "create-1",
            ["confirm"] = true,
            ["destination"] = "linear-destination-v1",
            ["projects_developer_app_id"] = 9,
        };
        JsonElement? linear = await scope.Client.IdeaIssues.CreateAsync(42, linearAttrs);
        Assert.Equal(UpdatedListJson, linear!.Value.GetRawText());
        Assert.Equal("create-1", linearAttrs["request_id"]);
        Assert.Equal(true, linearAttrs["confirm"]);
        Assert.Equal(5, linearAttrs.Count);

        JsonElement? githubLink = await scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
        {
            ["provider"] = "github",
            ["identifier"] = "#8",
            ["github_revision"] = "gh-r1",
        });
        Assert.Equal(UpdatedListJson, githubLink!.Value.GetRawText());
        JsonElement destination = githubLink.Value.GetProperty("github_destination");

        JsonElement? githubCreate = await scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
        {
            ["provider"] = "github",
            ["title"] = "Export reports",
            ["request_id"] = "gh-1",
            ["confirm"] = true,
            ["repository"] = destination.GetProperty("repository").GetString(),
            ["repository_id"] = destination.GetProperty("repository_id").GetString(),
            ["visibility"] = destination.GetProperty("visibility").GetString(),
        });
        Assert.Equal(UpdatedListJson, githubCreate!.Value.GetRawText());

        JsonElement? jiraLink = await scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
        {
            ["provider"] = "jira",
            ["identifier"] = "ENG-7",
            ["jira_revision"] = "jira-r1",
            ["confirm"] = true,
        });
        Assert.Equal(UpdatedListJson, jiraLink!.Value.GetRawText());

        var jiraFields = new Dictionary<string, object?>
        {
            ["priority"] = "3",
            ["customfield_1"] = 2.5,
        };
        JsonElement? jiraCreate = await scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
        {
            ["provider"] = "jira",
            ["title"] = "Export reports",
            ["request_id"] = "jira-1",
            ["confirm"] = true,
            ["jira_revision"] = "jira-r1",
            ["fields"] = jiraFields,
        });
        Assert.Equal(UpdatedListJson, jiraCreate!.Value.GetRawText());
        Assert.Equal(2, jiraFields.Count);
        Assert.Equal("3", jiraFields["priority"]);
        Assert.Equal(2.5, jiraFields["customfield_1"]);

        JsonElement? externalLink = await scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
        {
            ["provider"] = "app-27",
            ["provider_revision"] = "r1",
            ["identifier"] = "stable-id",
            ["confirm"] = true,
        });
        Assert.Equal(UpdatedListJson, externalLink!.Value.GetRawText());

        JsonElement? externalCreate = await scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
        {
            ["provider"] = "app-27",
            ["provider_revision"] = "r1",
            ["title"] = "Export reports",
            ["request_id"] = "app-1",
            ["confirm"] = true,
        });
        Assert.Equal(UpdatedListJson, externalCreate!.Value.GetRawText());

        ApiException stale = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
            {
                ["provider"] = "jira",
                ["title"] = "Export reports",
                ["request_id"] = "jira-2",
                ["confirm"] = true,
                ["jira_revision"] = "jira-stale",
                ["fields"] = new Dictionary<string, object?>(),
            }));
        Assert.Equal(typeof(ApiException), stale.GetType());
        Assert.Equal(409, stale.Status);
        Assert.Equal("not_valid", stale.Code);
        Assert.Equal("Check the linked issues and request ID", stale.Message);
        JsonElement structured = Assert.Single(stale.Errors);
        Assert.Equal("issue", structured.GetProperty("field").GetString());
        Assert.Equal(JsonValueKind.Null, structured.GetProperty("value").ValueKind);

        ApiException reused = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
            {
                ["provider"] = "app-27",
                ["provider_revision"] = "r1",
                ["title"] = "Different title",
                ["request_id"] = "app-1",
                ["confirm"] = true,
            }));
        Assert.Equal(typeof(ApiException), reused.GetType());
        Assert.Equal(409, reused.Status);
        Assert.Equal("not_valid", reused.Code);
        Assert.Equal("Check the linked issues and request ID", reused.Message);

        Assert.Equal(9, handler.Requests.Count);
        string[] expectedBodies =
        [
            """{"title":"Export reports","request_id":"create-1","confirm":true,"destination":"linear-destination-v1","projects_developer_app_id":9}""",
            """{"provider":"github","identifier":"#8","github_revision":"gh-r1"}""",
            """{"provider":"github","title":"Export reports","request_id":"gh-1","confirm":true,"repository":"acme/widgets","repository_id":"33","visibility":"private"}""",
            """{"provider":"jira","identifier":"ENG-7","jira_revision":"jira-r1","confirm":true}""",
            """{"provider":"jira","title":"Export reports","request_id":"jira-1","confirm":true,"jira_revision":"jira-r1","fields":{"priority":"3","customfield_1":2.5}}""",
            """{"provider":"app-27","provider_revision":"r1","identifier":"stable-id","confirm":true}""",
            """{"provider":"app-27","provider_revision":"r1","title":"Export reports","request_id":"app-1","confirm":true}""",
            """{"provider":"jira","title":"Export reports","request_id":"jira-2","confirm":true,"jira_revision":"jira-stale","fields":{}}""",
            """{"provider":"app-27","provider_revision":"r1","title":"Different title","request_id":"app-1","confirm":true}""",
        ];
        for (int index = 0; index < expectedBodies.Length; index++)
        {
            AssertJsonRequest(handler.Requests[index], HttpMethod.Post, url, expectedBodies[index]);
        }

        Assert.Empty(hooks.Pauses);
        Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "idea_issues.update")]
    [Trait("Case", "RES-381")]
    public async Task UpdatePatchesSyncFalseWithExplicitConfirmationAndReturnsWholeUpdatedListResult()
    {
        const string url = "https://api.getgist.com/ideas/42/issues/7";
        var attributes = new Dictionary<string, object?>
        {
            ["sync"] = false,
            ["confirm"] = true,
        };
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, UpdatedListJson);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.UpdateAsync(42, 7, attributes);

        AssertUpdatedListResult(result);
        Assert.Equal(2, attributes.Count);
        Assert.Equal(false, attributes["sync"]);
        Assert.Equal(true, attributes["confirm"]);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Patch,
            url,
            """{"sync":false,"confirm":true}""");
        Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "idea_issues.update")]
    [Trait("Case", "RES-382")]
    public async Task UpdateMapsMissingPermissionAndReadOnlyRefusalsWithoutRetrying()
    {
        const string readOnlyUrl = "https://api.getgist.com/ideas/42/issues/7";
        const string deniedUrl = "https://api.getgist.com/ideas/43/issues/7";
        const string body = """{"sync":true,"confirm":true}""";
        const string readOnlyBody =
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Forbidden, readOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody);
        var hooks = new TestHooks();
        var options = new GistClientOptions { MaxRetries = 2 };
        using var readOnlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var scope = Scope(handler, options, hooks);

        PermissionException readOnly = await Assert.ThrowsAsync<PermissionException>(
            () => readOnlyScope.Client.IdeaIssues.UpdateAsync(42, 7, new Dictionary<string, object?>
            {
                ["sync"] = true,
                ["confirm"] = true,
            }));
        PermissionException denied = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.IdeaIssues.UpdateAsync(43, 7, new Dictionary<string, object?>
            {
                ["sync"] = true,
                ["confirm"] = true,
            }));

        Assert.Equal(403, readOnly.Status);
        Assert.Equal("action_forbidden", readOnly.Code);
        Assert.Equal("This API key is read only", readOnly.Message);
        Assert.Equal(403, denied.Status);
        Assert.Equal("action_forbidden", denied.Code);
        Assert.Equal("Feedback access denied", denied.Message);
        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Patch, readOnlyUrl, body, "sk-gist-read-only");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Patch, deniedUrl, body);
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Operation", "idea_issues.refresh")]
    [Trait("Case", "RES-383")]
    public async Task RefreshPostsNoAttributesAndReturnsWholeUpdatedListResult()
    {
        const string url = "https://api.getgist.com/ideas/42/issues/7/refresh";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, UpdatedListJson);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.RefreshAsync(42, 7);

        AssertUpdatedListResult(result);
        RecordedRequest request = Assert.Single(handler.Requests);
        AssertBodylessRequest(request, HttpMethod.Post, url);
        Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "idea_issues.refresh")]
    [Trait("Case", "RES-384")]
    public async Task RefreshMakesOnePostAndSurfacesProvider503WithoutRetry()
    {
        const string url = "https://api.getgist.com/ideas/42/issues/8/refresh";
        const string unavailableBody =
            """{"errors":[{"code":"service_unavailable","message":"The issue provider is temporarily unavailable"}]}""";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody);
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        ServerException error = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.IdeaIssues.RefreshAsync(42, 8));

        Assert.Equal(503, error.Status);
        Assert.Equal("service_unavailable", error.Code);
        Assert.Equal("The issue provider is temporarily unavailable", error.Message);
        AssertBodylessRequest(Assert.Single(handler.Requests), HttpMethod.Post, url);
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Operation", "idea_issues.status_event")]
    [Trait("Case", "RES-385")]
    public async Task StatusEventPostsCallerEventAndReturnsWholeAcceptedBody()
    {
        const string url = "https://api.getgist.com/ideas/42/issues/7/status";
        const string body = """{"accepted":true,"detail":"kept"}""";
        var attributes = StatusEventAttributes();
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, body);
        using var scope = Scope(handler, token: "oauth-provider-27");

        JsonElement? result = await scope.Client.IdeaIssues.StatusEventAsync(42, 7, attributes);

        Assert.Equal(body, result!.Value.GetRawText());
        Assert.Equal(JsonValueKind.Object, result.Value.ValueKind);
        Assert.True(result.Value.GetProperty("accepted").GetBoolean());
        Assert.Equal("kept", result.Value.GetProperty("detail").GetString());
        Assert.False(result.Value.TryGetProperty("next_page", out _));
        Assert.Equal(4, attributes.Count);
        Assert.Equal("123e4567-e89b-12d3-a456-426614174000", attributes["delivery_id"]);
        Assert.Equal(1_800_000_000, attributes["timestamp"]);
        Assert.Equal("ext-7", attributes["external_id"]);
        Assert.Equal("completed", attributes["state_type"]);
        AssertJsonRequest(
            Assert.Single(handler.Requests),
            HttpMethod.Post,
            url,
            StatusEventJson,
            "oauth-provider-27");
        Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "idea_issues.status_event")]
    [Trait("Case", "RES-386")]
    public async Task StatusEventPreservesFixedDeliveryInputForDuplicatesAndSeparatesWorkspaceOtherOAuthAndMatchingGrants()
    {
        const string acceptedUrl = "https://api.getgist.com/ideas/42/issues/7/status";
        const string workspaceUrl = "https://api.getgist.com/ideas/43/issues/7/status";
        const string otherUrl = "https://api.getgist.com/ideas/44/issues/7/status";
        const string acceptedBody = """{"accepted":true}""";
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        var attributes = StatusEventAttributes();
        var expectedOriginal = new Dictionary<string, object?>(attributes, StringComparer.Ordinal);
        var providerHandler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, acceptedBody)
            .EnqueueResponse(HttpStatusCode.OK, acceptedBody);
        var workspaceHandler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody);
        var otherHandler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody);
        var hooks = new TestHooks();
        var options = new GistClientOptions { MaxRetries = 2 };
        using var providerScope = Scope(providerHandler, options, hooks, "oauth-provider-27");
        using var workspaceScope = Scope(workspaceHandler, options, hooks);
        using var otherScope = Scope(otherHandler, options, hooks, "oauth-other-app");

        JsonElement? first = await providerScope.Client.IdeaIssues.StatusEventAsync(42, 7, attributes);
        JsonElement? second = await providerScope.Client.IdeaIssues.StatusEventAsync(42, 7, attributes);
        PermissionException workspaceError = await Assert.ThrowsAsync<PermissionException>(
            () => workspaceScope.Client.IdeaIssues.StatusEventAsync(43, 7, attributes));
        PermissionException otherError = await Assert.ThrowsAsync<PermissionException>(
            () => otherScope.Client.IdeaIssues.StatusEventAsync(44, 7, attributes));

        Assert.Equal(acceptedBody, first!.Value.GetRawText());
        Assert.Equal(acceptedBody, second!.Value.GetRawText());
        Assert.Equal(403, workspaceError.Status);
        Assert.Equal("action_forbidden", workspaceError.Code);
        Assert.Equal("Feedback access denied", workspaceError.Message);
        Assert.Equal(403, otherError.Status);
        Assert.Equal("action_forbidden", otherError.Code);
        Assert.Equal("Feedback access denied", otherError.Message);
        Assert.Equal(expectedOriginal.Count, attributes.Count);
        foreach ((string key, object? value) in expectedOriginal)
        {
            Assert.Equal(value, attributes[key]);
        }

        Assert.Equal(2, providerHandler.Requests.Count);
        AssertJsonRequest(providerHandler.Requests[0], HttpMethod.Post, acceptedUrl, StatusEventJson, "oauth-provider-27");
        AssertJsonRequest(providerHandler.Requests[1], HttpMethod.Post, acceptedUrl, StatusEventJson, "oauth-provider-27");
        AssertJsonRequest(Assert.Single(workspaceHandler.Requests), HttpMethod.Post, workspaceUrl, StatusEventJson);
        AssertJsonRequest(
            Assert.Single(otherHandler.Requests),
            HttpMethod.Post,
            otherUrl,
            StatusEventJson,
            "oauth-other-app");
        Assert.All(
            providerHandler.Requests.Concat(workspaceHandler.Requests).Concat(otherHandler.Requests),
            request =>
            {
                Assert.NotEqual(HttpMethod.Get, request.Method);
                Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
            });
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    [Trait("Operation", "idea_issues.unlink")]
    [Trait("Case", "RES-387")]
    public async Task UnlinkSendsConfirmInDeleteJsonBodyAndReturnsWholeUpdatedListResult()
    {
        const string url = "https://api.getgist.com/ideas/42/issues/7";
        var attributes = new Dictionary<string, object?> { ["confirm"] = true };
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, UpdatedListJson);
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.UnlinkAsync(42, 7, attributes);

        AssertUpdatedListResult(result);
        Assert.Single(attributes);
        Assert.Equal(true, attributes["confirm"]);
        RecordedRequest request = Assert.Single(handler.Requests);
        AssertJsonRequest(request, HttpMethod.Delete, url, """{"confirm":true}""");
        Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
        Assert.DoesNotContain(handler.Requests, item => item.Method == HttpMethod.Get);
    }

    [Fact]
    [Trait("Operation", "idea_issues.unlink")]
    [Trait("Case", "RES-388")]
    public async Task UnlinkKeepsConfirmationInDeleteBodyAndSurfacesServerValidationWithoutLocalInference()
    {
        const string explicitUrl = "https://api.getgist.com/ideas/42/issues/8";
        const string omittedUrl = "https://api.getgist.com/ideas/42/issues/9";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        var attributes = new Dictionary<string, object?> { ["confirm"] = false };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody);
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        UnprocessableEntityException explicitError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.UnlinkAsync(42, 8, attributes));
        UnprocessableEntityException omittedError = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.UnlinkAsync(42, 9));

        Assert.Equal(422, explicitError.Status);
        Assert.Equal("invalid_record", explicitError.Code);
        Assert.Equal("Invalid Feedback parameters", explicitError.Message);
        Assert.Equal(422, omittedError.Status);
        Assert.Equal("invalid_record", omittedError.Code);
        Assert.Equal("Invalid Feedback parameters", omittedError.Message);
        Assert.Single(attributes);
        Assert.Equal(false, attributes["confirm"]);
        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Delete, explicitUrl, """{"confirm":false}""");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Delete, omittedUrl, "{}");
        Assert.All(handler.Requests, request => Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal));
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    public async Task IdeaIssueMutationPathsIndependentlyValidateAndEncodeBothSegmentsOnce()
    {
        const string idea = "proj/42 +@";
        const string issue = "7.8/x";
        const string baseUrl = "https://api.getgist.com/ideas/proj%2F42%20%2B%40/issues/7%2E8%2Fx";
        var eventAttributes = StatusEventAttributes();
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, """{"issues":[]}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"issues":[]}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"accepted":true}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"issues":[]}""");
        using var scope = Scope(handler);

        JsonElement? updated = await scope.Client.IdeaIssues.UpdateAsync(
            idea,
            issue,
            new Dictionary<string, object?> { ["sync"] = false, ["confirm"] = true });
        JsonElement? refreshed = await scope.Client.IdeaIssues.RefreshAsync(idea, issue);
        JsonElement? accepted = await scope.Client.IdeaIssues.StatusEventAsync(idea, issue, eventAttributes);
        JsonElement? unlinked = await scope.Client.IdeaIssues.UnlinkAsync(
            idea,
            issue,
            new Dictionary<string, object?> { ["confirm"] = true });

        Assert.Equal("""{"issues":[]}""", updated!.Value.GetRawText());
        Assert.Equal("""{"issues":[]}""", refreshed!.Value.GetRawText());
        Assert.Equal("""{"accepted":true}""", accepted!.Value.GetRawText());
        Assert.Equal("""{"issues":[]}""", unlinked!.Value.GetRawText());
        Assert.Equal(4, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Patch, baseUrl, """{"sync":false,"confirm":true}""");
        AssertBodylessRequest(handler.Requests[1], HttpMethod.Post, baseUrl + "/refresh");
        AssertJsonRequest(handler.Requests[2], HttpMethod.Post, baseUrl + "/status", StatusEventJson);
        AssertJsonRequest(handler.Requests[3], HttpMethod.Delete, baseUrl, """{"confirm":true}""");
        Assert.All(handler.Requests, request => Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal));
    }

    [Fact]
    public async Task IdeaIssueMutationsMapPermissionsValidationNotFoundConflictAndHttp200Errors()
    {
        const string readOnlyBody =
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        const string conflictBody =
            """{"errors":[{"code":"not_valid","field":"issue","value":null,"message":"Check the linked issues and request ID"}]}""";
        const string notFoundBody =
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Idea_issue"}]}""";
        const string sharedErrorsBody = """{"errors":["Something went wrong. Please try again later."]}""";
        var invalidUpdateAttributes = new Dictionary<string, object?>
        {
            ["sync"] = "no",
            ["confirm"] = false,
        };
        var invalidEventAttributes = new Dictionary<string, object?>
        {
            ["delivery_id"] = "not-a-uuid",
            ["timestamp"] = "now",
            ["external_id"] = "ext-7",
            ["state_type"] = "completed",
        };
        var validEventAttributes = StatusEventAttributes();
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Forbidden, readOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, readOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.Conflict, conflictBody)
            .EnqueueResponse(HttpStatusCode.NotFound, notFoundBody)
            .EnqueueResponse(HttpStatusCode.OK, sharedErrorsBody)
            .EnqueueResponse(HttpStatusCode.OK, sharedErrorsBody);
        var hooks = new TestHooks();
        var options = new GistClientOptions { MaxRetries = 2 };
        using var readOnlyScope = Scope(handler, options, hooks, "sk-gist-read-only");
        using var providerScope = Scope(handler, options, hooks, "oauth-provider-27");
        using var oauthWriteScope = Scope(handler, options, hooks, "oauth-write-ideas");
        using var scope = Scope(handler, options, hooks);

        PermissionException readOnlyRefresh = await Assert.ThrowsAsync<PermissionException>(
            () => readOnlyScope.Client.IdeaIssues.RefreshAsync(42, 7));
        PermissionException readOnlyUnlink = await Assert.ThrowsAsync<PermissionException>(
            () => readOnlyScope.Client.IdeaIssues.UnlinkAsync(
                42,
                7,
                new Dictionary<string, object?> { ["confirm"] = true }));
        PermissionException oauthRefresh = await Assert.ThrowsAsync<PermissionException>(
            () => oauthWriteScope.Client.IdeaIssues.RefreshAsync(43, 7));
        UnprocessableEntityException invalidUpdate = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.UpdateAsync(44, 7, invalidUpdateAttributes));
        UnprocessableEntityException invalidEvent = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => providerScope.Client.IdeaIssues.StatusEventAsync(45, 7, invalidEventAttributes));
        ApiException conflict = await Assert.ThrowsAsync<ApiException>(
            () => scope.Client.IdeaIssues.RefreshAsync(46, 7));
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.IdeaIssues.RefreshAsync(47, 7));
        UnprocessableEntityException update200 = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.UpdateAsync(
                48,
                7,
                new Dictionary<string, object?> { ["sync"] = false, ["confirm"] = true }));
        UnprocessableEntityException event200 = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => providerScope.Client.IdeaIssues.StatusEventAsync(49, 7, validEventAttributes));

        Assert.Equal(403, readOnlyRefresh.Status);
        Assert.Equal("action_forbidden", readOnlyRefresh.Code);
        Assert.Equal("This API key is read only", readOnlyRefresh.Message);
        Assert.Equal(403, readOnlyUnlink.Status);
        Assert.Equal("This API key is read only", readOnlyUnlink.Message);
        Assert.Equal(403, oauthRefresh.Status);
        Assert.Equal("action_forbidden", oauthRefresh.Code);
        Assert.Equal("Feedback access denied", oauthRefresh.Message);
        Assert.Equal(422, invalidUpdate.Status);
        Assert.Equal("invalid_record", invalidUpdate.Code);
        Assert.Equal("Invalid Feedback parameters", invalidUpdate.Message);
        Assert.Equal(2, invalidUpdateAttributes.Count);
        Assert.Equal("no", invalidUpdateAttributes["sync"]);
        Assert.Equal(false, invalidUpdateAttributes["confirm"]);
        Assert.Equal(422, invalidEvent.Status);
        Assert.Equal("invalid_record", invalidEvent.Code);
        Assert.Equal("Invalid Feedback parameters", invalidEvent.Message);
        Assert.Equal(4, invalidEventAttributes.Count);
        Assert.Equal("not-a-uuid", invalidEventAttributes["delivery_id"]);
        Assert.Equal("now", invalidEventAttributes["timestamp"]);
        Assert.Equal("ext-7", invalidEventAttributes["external_id"]);
        Assert.Equal("completed", invalidEventAttributes["state_type"]);
        Assert.Equal(typeof(ApiException), conflict.GetType());
        Assert.Equal(409, conflict.Status);
        Assert.Equal("not_valid", conflict.Code);
        Assert.Equal("Check the linked issues and request ID", conflict.Message);
        Assert.Equal("issue", Assert.Single(conflict.Errors).GetProperty("field").GetString());
        Assert.Equal(404, missing.Status);
        Assert.Equal("not_found", missing.Code);
        Assert.Equal("Couldn't find Idea_issue", missing.Message);
        Assert.Equal(200, update200.Status);
        Assert.Equal("Something went wrong. Please try again later.", update200.Message);
        Assert.Equal(200, event200.Status);
        Assert.Equal("Something went wrong. Please try again later.", event200.Message);
        Assert.Equal(9, handler.Requests.Count);
        AssertBodylessRequest(handler.Requests[0], HttpMethod.Post, "https://api.getgist.com/ideas/42/issues/7/refresh", "sk-gist-read-only");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Delete,
            "https://api.getgist.com/ideas/42/issues/7",
            """{"confirm":true}""",
            "sk-gist-read-only");
        AssertBodylessRequest(handler.Requests[2], HttpMethod.Post, "https://api.getgist.com/ideas/43/issues/7/refresh", "oauth-write-ideas");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Patch,
            "https://api.getgist.com/ideas/44/issues/7",
            """{"sync":"no","confirm":false}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/45/issues/7/status",
            """{"delivery_id":"not-a-uuid","timestamp":"now","external_id":"ext-7","state_type":"completed"}""",
            "oauth-provider-27");
        AssertBodylessRequest(handler.Requests[5], HttpMethod.Post, "https://api.getgist.com/ideas/46/issues/7/refresh");
        AssertBodylessRequest(handler.Requests[6], HttpMethod.Post, "https://api.getgist.com/ideas/47/issues/7/refresh");
        AssertJsonRequest(
            handler.Requests[7],
            HttpMethod.Patch,
            "https://api.getgist.com/ideas/48/issues/7",
            """{"sync":false,"confirm":true}""");
        AssertJsonRequest(
            handler.Requests[8],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/49/issues/7/status",
            StatusEventJson,
            "oauth-provider-27");
        Assert.All(handler.Requests, request => Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal));
        Assert.Empty(hooks.Pauses);
    }

    [Fact]
    public async Task IdeaIssueSyncWritesRetry429WithIdenticalBodiesAndNeverReplayUncertainWrites()
    {
        const string unavailableBody = """{"status":"error","errors":"Unavailable"}""";
        const string rateLimitBody = """{"message":"Too many requests"}""";
        string failedEventJson = StatusEventJson.Replace("\"ext-7\"", "\"ext-9\"", StringComparison.Ordinal);
        var eventAttributes = StatusEventAttributes();
        var failedEventAttributes = StatusEventAttributes("ext-9");
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, UpdatedListJson)
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, UpdatedListJson)
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, """{"accepted":true}""")
            .EnqueueResponse(HttpStatusCode.TooManyRequests, rateLimitBody)
            .EnqueueResponse(HttpStatusCode.OK, UpdatedListJson)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody)
            .EnqueueException(() => new TimeoutException("read timeout"))
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody)
            .EnqueueException(() => new TimeoutException("read timeout"));
        var hooks = new TestHooks();
        var options = new GistClientOptions { MaxRetries = 2 };
        using var scope = Scope(handler, options, hooks);
        using var providerScope = Scope(handler, options, hooks, "oauth-provider-27");

        JsonElement? updated = await scope.Client.IdeaIssues.UpdateAsync(
            42,
            7,
            new Dictionary<string, object?> { ["sync"] = false, ["confirm"] = true });
        JsonElement? refreshed = await scope.Client.IdeaIssues.RefreshAsync(42, 7);
        JsonElement? accepted = await providerScope.Client.IdeaIssues.StatusEventAsync(42, 7, eventAttributes);
        JsonElement? unlinked = await scope.Client.IdeaIssues.UnlinkAsync(
            42,
            8,
            new Dictionary<string, object?> { ["confirm"] = true });
        ServerException failedUpdate = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.IdeaIssues.UpdateAsync(
                42,
                9,
                new Dictionary<string, object?> { ["sync"] = true, ["confirm"] = true }));
        ConnectionException timedOutRefresh = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.IdeaIssues.RefreshAsync(42, 9));
        ServerException failedEvent = await Assert.ThrowsAsync<ServerException>(
            () => providerScope.Client.IdeaIssues.StatusEventAsync(42, 9, failedEventAttributes));
        ConnectionException timedOutUnlink = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.IdeaIssues.UnlinkAsync(
                42,
                10,
                new Dictionary<string, object?> { ["confirm"] = true }));

        AssertUpdatedListResult(updated);
        AssertUpdatedListResult(refreshed);
        Assert.Equal("""{"accepted":true}""", accepted!.Value.GetRawText());
        AssertUpdatedListResult(unlinked);
        Assert.Equal(503, failedUpdate.Status);
        Assert.Equal("Unavailable", failedUpdate.Message);
        Assert.IsType<TimeoutException>(timedOutRefresh.InnerException);
        Assert.Equal(503, failedEvent.Status);
        Assert.Equal("Unavailable", failedEvent.Message);
        Assert.IsType<TimeoutException>(timedOutUnlink.InnerException);
        Assert.Equal(4, eventAttributes.Count);
        Assert.Equal("ext-7", eventAttributes["external_id"]);
        Assert.Equal(4, failedEventAttributes.Count);
        Assert.Equal("ext-9", failedEventAttributes["external_id"]);
        Assert.Equal(12, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Patch, "https://api.getgist.com/ideas/42/issues/7", """{"sync":false,"confirm":true}""");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Patch, "https://api.getgist.com/ideas/42/issues/7", """{"sync":false,"confirm":true}""");
        AssertBodylessRequest(handler.Requests[2], HttpMethod.Post, "https://api.getgist.com/ideas/42/issues/7/refresh");
        AssertBodylessRequest(handler.Requests[3], HttpMethod.Post, "https://api.getgist.com/ideas/42/issues/7/refresh");
        AssertJsonRequest(handler.Requests[4], HttpMethod.Post, "https://api.getgist.com/ideas/42/issues/7/status", StatusEventJson, "oauth-provider-27");
        AssertJsonRequest(handler.Requests[5], HttpMethod.Post, "https://api.getgist.com/ideas/42/issues/7/status", StatusEventJson, "oauth-provider-27");
        AssertJsonRequest(handler.Requests[6], HttpMethod.Delete, "https://api.getgist.com/ideas/42/issues/8", """{"confirm":true}""");
        AssertJsonRequest(handler.Requests[7], HttpMethod.Delete, "https://api.getgist.com/ideas/42/issues/8", """{"confirm":true}""");
        AssertJsonRequest(handler.Requests[8], HttpMethod.Patch, "https://api.getgist.com/ideas/42/issues/9", """{"sync":true,"confirm":true}""");
        AssertBodylessRequest(handler.Requests[9], HttpMethod.Post, "https://api.getgist.com/ideas/42/issues/9/refresh");
        AssertJsonRequest(handler.Requests[10], HttpMethod.Post, "https://api.getgist.com/ideas/42/issues/9/status", failedEventJson, "oauth-provider-27");
        AssertJsonRequest(handler.Requests[11], HttpMethod.Delete, "https://api.getgist.com/ideas/42/issues/10", """{"confirm":true}""");
        Assert.Equal(4, hooks.Pauses.Count);
        Assert.All(hooks.Pauses, pause => Assert.Equal(1.0, pause, precision: 6));
        Assert.DoesNotContain(handler.Requests, request => request.Method == HttpMethod.Get);
    }

    [Fact]
    public async Task IdeaIssuesReaderIsStableAndDoesNotLeakCredentials()
    {
        using var scope = Scope(new MockHttpHandler());
        IdeaIssuesResource resource = scope.Client.IdeaIssues;

        Assert.IsType<IdeaIssuesResource>(resource);
        Assert.Same(resource, scope.Client.IdeaIssues);
        IdeaIssuesResource[] threads = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => scope.Client.IdeaIssues)));
        Assert.All(threads, item => Assert.Same(resource, item));
        Assert.DoesNotContain("tok", scope.Client.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tok", resource.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IdeaIssuesRejectInvalidIdsBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        object?[] required = [null, "", " "];
        object?[] invalid = [".", ".."];
        var attrs = new Dictionary<string, object?> { ["provider"] = "app-27", ["query"] = "Export" };
        var updateAttrs = new Dictionary<string, object?> { ["sync"] = false, ["confirm"] = true };
        var eventAttrs = StatusEventAttributes();

        foreach (object? id in required)
        {
            ArgumentException list = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.ListAsync(id));
            Assert.Equal("idea_id is required", list.Message);
            ArgumentException search = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.SearchAsync(id, attrs));
            Assert.Equal("idea_id is required", search.Message);
            ArgumentException create = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.CreateAsync(id, attrs));
            Assert.Equal("idea_id is required", create.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UpdateAsync(id, 7, updateAttrs));
            Assert.Equal("idea_id is required", update.Message);
            ArgumentException refresh = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.RefreshAsync(id, 7));
            Assert.Equal("idea_id is required", refresh.Message);
            ArgumentException statusEvent = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.StatusEventAsync(id, 7, eventAttrs));
            Assert.Equal("idea_id is required", statusEvent.Message);
            ArgumentException unlink = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UnlinkAsync(id, 7, updateAttrs));
            Assert.Equal("idea_id is required", unlink.Message);
        }

        foreach (object? id in invalid)
        {
            ArgumentException list = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.ListAsync(id));
            Assert.Equal("idea_id is invalid", list.Message);
            ArgumentException search = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.SearchAsync(id, attrs));
            Assert.Equal("idea_id is invalid", search.Message);
            ArgumentException create = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.CreateAsync(id, attrs));
            Assert.Equal("idea_id is invalid", create.Message);
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UpdateAsync(id, 7, updateAttrs));
            Assert.Equal("idea_id is invalid", update.Message);
            ArgumentException refresh = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.RefreshAsync(id, 7));
            Assert.Equal("idea_id is invalid", refresh.Message);
            ArgumentException statusEvent = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.StatusEventAsync(id, 7, eventAttrs));
            Assert.Equal("idea_id is invalid", statusEvent.Message);
            ArgumentException unlink = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UnlinkAsync(id, 7, updateAttrs));
            Assert.Equal("idea_id is invalid", unlink.Message);
        }

        foreach (object? issueId in required)
        {
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UpdateAsync(42, issueId, updateAttrs));
            Assert.Equal("issue_id is required", update.Message);
            ArgumentException refresh = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.RefreshAsync(42, issueId));
            Assert.Equal("issue_id is required", refresh.Message);
            ArgumentException statusEvent = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.StatusEventAsync(42, issueId, eventAttrs));
            Assert.Equal("issue_id is required", statusEvent.Message);
            ArgumentException unlink = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UnlinkAsync(42, issueId, updateAttrs));
            Assert.Equal("issue_id is required", unlink.Message);
        }

        foreach (object? issueId in invalid)
        {
            ArgumentException update = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UpdateAsync(42, issueId, updateAttrs));
            Assert.Equal("issue_id is invalid", update.Message);
            ArgumentException refresh = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.RefreshAsync(42, issueId));
            Assert.Equal("issue_id is invalid", refresh.Message);
            ArgumentException statusEvent = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.StatusEventAsync(42, issueId, eventAttrs));
            Assert.Equal("issue_id is invalid", statusEvent.Message);
            ArgumentException unlink = await Assert.ThrowsAsync<ArgumentException>(
                () => scope.Client.IdeaIssues.UnlinkAsync(42, issueId, updateAttrs));
            Assert.Equal("issue_id is invalid", unlink.Message);
        }

        ArgumentException parentFirst = await Assert.ThrowsAsync<ArgumentException>(
            () => scope.Client.IdeaIssues.UpdateAsync(".", ".", updateAttrs));
        Assert.Equal("idea_id is invalid", parentFirst.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task IdeaIssuesPercentEncodeIdeaIdPathSegmentOnce()
    {
        const string url = "https://api.getgist.com/ideas/a%2Fb/issues";
        var handler = new MockHttpHandler().EnqueueResponse(HttpStatusCode.OK, """{"issues":[]}""");
        using var scope = Scope(handler);

        JsonElement? result = await scope.Client.IdeaIssues.ListAsync("a/b");

        Assert.Equal("""{"issues":[]}""", result!.Value.GetRawText());
        AssertGet(Assert.Single(handler.Requests), url);
    }

    [Fact]
    public async Task IdeaIssuesOmittedAttributesSendEmptyJsonObjects()
    {
        const string listUrl = "https://api.getgist.com/ideas/42/issues";
        const string searchUrl = "https://api.getgist.com/ideas/42/issues/search";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.OK, """{"issues":[]}""")
            .EnqueueResponse(HttpStatusCode.OK, """{"issues":[]}""");
        using var scope = Scope(handler);

        await scope.Client.IdeaIssues.SearchAsync(42);
        await scope.Client.IdeaIssues.CreateAsync(42);

        Assert.Equal(2, handler.Requests.Count);
        AssertJsonRequest(handler.Requests[0], HttpMethod.Post, searchUrl, "{}");
        AssertJsonRequest(handler.Requests[1], HttpMethod.Post, listUrl, "{}");
    }

    [Fact]
    public async Task IdeaIssuesMapScopesHiddenWorkspaceValidationAndProviderErrors()
    {
        const string forbiddenBody =
            """{"errors":[{"code":"action_forbidden","message":"Feedback access denied"}]}""";
        const string readOnlyBody =
            """{"errors":[{"code":"action_forbidden","message":"This API key is read only"}]}""";
        const string invalidBody =
            """{"errors":[{"code":"invalid_record","message":"Invalid Feedback parameters"}]}""";
        const string notFoundBody =
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find Idea_issue"}]}""";
        const string unavailableBody =
            """{"errors":[{"code":"service_unavailable","message":"The issue provider is temporarily unavailable"}]}""";
        const string preservedBody = """{"issues":[],"errors":["partial note"],"extra":"kept"}""";
        var nestedFields = new Dictionary<string, object?> { ["team"] = new[] { 1 } };
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.Forbidden, readOnlyBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.Forbidden, forbiddenBody)
            .EnqueueResponse(HttpStatusCode.NotFound, notFoundBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(HttpStatusCode.UnprocessableEntity, invalidBody)
            .EnqueueResponse(
                HttpStatusCode.Unauthorized,
                """{"errors":[{"code":"authentication_failed","message":"Access token is missing in the request"}]}""")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailableBody)
            .EnqueueResponse(HttpStatusCode.OK, """{"errors":["Something went wrong. Please try again later."]}""")
            .EnqueueResponse(HttpStatusCode.OK, preservedBody);
        using var readOnlyScope = Scope(handler, token: "sk-gist-read-only");
        using var scope = Scope(handler);

        PermissionException readOnly = await Assert.ThrowsAsync<PermissionException>(
            () => readOnlyScope.Client.IdeaIssues.CreateAsync(
                42,
                new Dictionary<string, object?> { ["identifier"] = "ENG-7" }));
        PermissionException authCreate = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.IdeaIssues.CreateAsync(
                43,
                new Dictionary<string, object?> { ["identifier"] = "ENG-7" }));
        PermissionException authSearch = await Assert.ThrowsAsync<PermissionException>(
            () => scope.Client.IdeaIssues.SearchAsync(
                44,
                new Dictionary<string, object?> { ["provider"] = "app-27", ["query"] = "Export" }));
        NotFoundException hidden = await Assert.ThrowsAsync<NotFoundException>(
            () => scope.Client.IdeaIssues.ListAsync(45));
        UnprocessableEntityException invalidSearch = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.SearchAsync(
                46,
                new Dictionary<string, object?> { ["provider"] = "linear", ["query"] = "Export" }));
        UnprocessableEntityException confirmFalse = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.CreateAsync(47, new Dictionary<string, object?>
            {
                ["provider"] = "jira",
                ["identifier"] = "ENG-7",
                ["jira_revision"] = "jira-r1",
                ["confirm"] = false,
            }));
        UnprocessableEntityException nested = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.CreateAsync(48, new Dictionary<string, object?>
            {
                ["provider"] = "jira",
                ["title"] = "Export",
                ["request_id"] = "jira-1",
                ["confirm"] = true,
                ["jira_revision"] = "jira-r1",
                ["fields"] = nestedFields,
            }));
        AuthenticationException auth = await Assert.ThrowsAsync<AuthenticationException>(
            () => scope.Client.IdeaIssues.ListAsync(49));
        ServerException provider = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.IdeaIssues.CreateAsync(
                50,
                new Dictionary<string, object?> { ["identifier"] = "ENG-7" }));
        UnprocessableEntityException error200 = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => scope.Client.IdeaIssues.ListAsync(51));
        JsonElement? preserved = await scope.Client.IdeaIssues.ListAsync(52);

        Assert.Equal(403, readOnly.Status);
        Assert.Equal("action_forbidden", readOnly.Code);
        Assert.Equal("This API key is read only", readOnly.Message);
        Assert.Equal(403, authCreate.Status);
        Assert.Equal("action_forbidden", authCreate.Code);
        Assert.Equal("Feedback access denied", authCreate.Message);
        Assert.Equal(403, authSearch.Status);
        Assert.Equal("Feedback access denied", authSearch.Message);
        Assert.Equal(404, hidden.Status);
        Assert.Equal("not_found", hidden.Code);
        Assert.Equal("Couldn't find Idea_issue", hidden.Message);
        Assert.Equal(422, invalidSearch.Status);
        Assert.Equal("invalid_record", invalidSearch.Code);
        Assert.Equal("Invalid Feedback parameters", invalidSearch.Message);
        Assert.Equal(422, confirmFalse.Status);
        Assert.Equal("Invalid Feedback parameters", confirmFalse.Message);
        Assert.Equal(422, nested.Status);
        Assert.Equal("Invalid Feedback parameters", nested.Message);
        Assert.Single(nestedFields);
        Assert.Equal(1, ((int[])nestedFields["team"]!)[0]);
        Assert.Equal(401, auth.Status);
        Assert.Equal("authentication_failed", auth.Code);
        Assert.Equal("Access token is missing in the request", auth.Message);
        Assert.Equal(503, provider.Status);
        Assert.Equal("service_unavailable", provider.Code);
        Assert.Equal("The issue provider is temporarily unavailable", provider.Message);
        Assert.Equal(200, error200.Status);
        Assert.Equal("Something went wrong. Please try again later.", error200.Message);
        Assert.Equal(preservedBody, preserved!.Value.GetRawText());
        Assert.Equal(11, handler.Requests.Count);
        AssertJsonRequest(
            handler.Requests[0],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/42/issues",
            """{"identifier":"ENG-7"}""",
            "sk-gist-read-only");
        AssertJsonRequest(
            handler.Requests[1],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/43/issues",
            """{"identifier":"ENG-7"}""");
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/44/issues/search",
            """{"provider":"app-27","query":"Export"}""");
        AssertGet(handler.Requests[3], "https://api.getgist.com/ideas/45/issues");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/46/issues/search",
            """{"provider":"linear","query":"Export"}""");
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/47/issues",
            """{"provider":"jira","identifier":"ENG-7","jira_revision":"jira-r1","confirm":false}""");
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/48/issues",
            """{"provider":"jira","title":"Export","request_id":"jira-1","confirm":true,"jira_revision":"jira-r1","fields":{"team":[1]}}""");
        AssertGet(handler.Requests[7], "https://api.getgist.com/ideas/49/issues");
        AssertJsonRequest(
            handler.Requests[8],
            HttpMethod.Post,
            "https://api.getgist.com/ideas/50/issues",
            """{"identifier":"ENG-7"}""");
        AssertGet(handler.Requests[9], "https://api.getgist.com/ideas/51/issues");
        AssertGet(handler.Requests[10], "https://api.getgist.com/ideas/52/issues");
        foreach (RecordedRequest request in handler.Requests)
        {
            Assert.DoesNotContain("?", request.Url, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task IdeaIssuesRetryGetListAnd429PostsButNotSearchOrAmbiguousWrites()
    {
        const string listUrl = "https://api.getgist.com/ideas/42/issues";
        const string searchUrl = "https://api.getgist.com/ideas/42/issues/search";
        const string unavailable = """{"status":"error","errors":"Unavailable"}""";
        var handler = new MockHttpHandler()
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailable)
            .EnqueueResponse(HttpStatusCode.OK, """{"issues":[]}""")
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailable)
            .EnqueueResponse(HttpStatusCode.ServiceUnavailable, unavailable)
            .EnqueueException(() => new TimeoutException("read timeout"))
            .EnqueueResponse(HttpStatusCode.TooManyRequests, """{"message":"Too many requests"}""")
            .EnqueueResponse(HttpStatusCode.OK, "{\"issues\":[" + LinearIssueJson + "]}");
        var hooks = new TestHooks();
        using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);

        JsonElement? list = await scope.Client.IdeaIssues.ListAsync(42);
        ServerException searchError = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.IdeaIssues.SearchAsync(42, new Dictionary<string, object?>
            {
                ["provider"] = "app-27",
                ["query"] = "lost",
            }));
        ServerException create503 = await Assert.ThrowsAsync<ServerException>(
            () => scope.Client.IdeaIssues.CreateAsync(
                42,
                new Dictionary<string, object?> { ["identifier"] = "ENG-7" }));
        ConnectionException lost = await Assert.ThrowsAsync<ConnectionException>(
            () => scope.Client.IdeaIssues.CreateAsync(
                42,
                new Dictionary<string, object?> { ["identifier"] = "ENG-8" }));
        JsonElement? retried = await scope.Client.IdeaIssues.CreateAsync(
            42,
            new Dictionary<string, object?> { ["identifier"] = "ENG-9" });

        Assert.Equal("""{"issues":[]}""", list!.Value.GetRawText());
        Assert.Equal(503, searchError.Status);
        Assert.Equal("Unavailable", searchError.Message);
        Assert.Equal(503, create503.Status);
        Assert.Equal("Unavailable", create503.Message);
        Assert.IsType<TimeoutException>(lost.InnerException);
        Assert.Equal(7, handler.Requests.Count);
        Assert.Equal(2, hooks.Pauses.Count);
        Assert.Equal(0.56, hooks.Pauses[0], precision: 6);
        Assert.Equal(1.0, hooks.Pauses[1], precision: 6);
        AssertGet(handler.Requests[0], listUrl);
        AssertGet(handler.Requests[1], listUrl);
        AssertJsonRequest(
            handler.Requests[2],
            HttpMethod.Post,
            searchUrl,
            """{"provider":"app-27","query":"lost"}""");
        AssertJsonRequest(
            handler.Requests[3],
            HttpMethod.Post,
            listUrl,
            """{"identifier":"ENG-7"}""");
        AssertJsonRequest(
            handler.Requests[4],
            HttpMethod.Post,
            listUrl,
            """{"identifier":"ENG-8"}""");
        AssertJsonRequest(
            handler.Requests[5],
            HttpMethod.Post,
            listUrl,
            """{"identifier":"ENG-9"}""");
        AssertJsonRequest(
            handler.Requests[6],
            HttpMethod.Post,
            listUrl,
            """{"identifier":"ENG-9"}""");
        Assert.Equal("{\"issues\":[" + LinearIssueJson + "]}", retried!.Value.GetRawText());
    }

    [Fact]
    public async Task IdeaIssuePostsAreNotRetriedAfterLostResponseOr503()
    {
        (Func<GistClient, Task> Call, string Url, string Body)[] calls =
        [
            (
                client => client.IdeaIssues.SearchAsync(42, new Dictionary<string, object?>
                {
                    ["provider"] = "app-27",
                    ["query"] = "lost",
                }),
                "https://api.getgist.com/ideas/42/issues/search",
                """{"provider":"app-27","query":"lost"}"""),
            (
                client => client.IdeaIssues.CreateAsync(
                    42,
                    new Dictionary<string, object?> { ["identifier"] = "ENG-7" }),
                "https://api.getgist.com/ideas/42/issues",
                """{"identifier":"ENG-7"}"""),
        ];

        foreach ((Func<GistClient, Task> call, string url, string body) in calls)
        {
            var lostHandler = new MockHttpHandler().EnqueueException(() => new TimeoutException("read timeout"));
            var lostHooks = new TestHooks();
            using var lostScope = Scope(lostHandler, new GistClientOptions { MaxRetries = 2 }, lostHooks);

            ConnectionException lost = await Assert.ThrowsAsync<ConnectionException>(() => call(lostScope.Client));

            Assert.IsType<TimeoutException>(lost.InnerException);
            AssertJsonRequest(Assert.Single(lostHandler.Requests), HttpMethod.Post, url, body);
            Assert.Empty(lostHooks.Pauses);

            var unavailableHandler = new MockHttpHandler().EnqueueResponse(
                HttpStatusCode.ServiceUnavailable,
                """{"status":"error","errors":"Unavailable"}""");
            var unavailableHooks = new TestHooks();
            using var unavailableScope = Scope(
                unavailableHandler,
                new GistClientOptions { MaxRetries = 2 },
                unavailableHooks);

            ServerException unavailable = await Assert.ThrowsAsync<ServerException>(() => call(unavailableScope.Client));

            Assert.Equal(503, unavailable.Status);
            Assert.Equal("Unavailable", unavailable.Message);
            AssertJsonRequest(Assert.Single(unavailableHandler.Requests), HttpMethod.Post, url, body);
            Assert.Empty(unavailableHooks.Pauses);
        }
    }

    [Fact]
    public async Task IdeaIssuesHonorPreCanceledTokenBeforeIo()
    {
        var handler = new MockHttpHandler();
        using var scope = Scope(handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        CancellationToken token = cancellation.Token;
        var attrs = new Dictionary<string, object?> { ["provider"] = "app-27", ["query"] = "Export" };
        var updateAttrs = new Dictionary<string, object?> { ["sync"] = false, ["confirm"] = true };
        var eventAttrs = StatusEventAttributes();

        Task[] calls =
        [
            scope.Client.IdeaIssues.ListAsync(42, token),
            scope.Client.IdeaIssues.SearchAsync(42, attrs, token),
            scope.Client.IdeaIssues.CreateAsync(42, attrs, token),
            scope.Client.IdeaIssues.UpdateAsync(42, 7, updateAttrs, token),
            scope.Client.IdeaIssues.RefreshAsync(42, 7, token),
            scope.Client.IdeaIssues.StatusEventAsync(42, 7, eventAttrs, token),
            scope.Client.IdeaIssues.UnlinkAsync(42, 7, updateAttrs, token),
        ];

        foreach (Task call in calls)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task IdeaIssuesPropagateCancellationDuringIoWithoutRetry()
    {
        async Task AssertCanceledAsync(Func<TestClientScope, CancellationToken, Task> call)
        {
            var handler = new MockHttpHandler();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            handler.Enqueue(async (request, cancellationToken) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            var hooks = new TestHooks();
            using var scope = Scope(handler, new GistClientOptions { MaxRetries = 2 }, hooks);
            using var cancellation = new CancellationTokenSource();

            Task task = call(scope, cancellation.Token);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            Assert.Single(handler.Requests);
            Assert.Empty(hooks.Pauses);
        }

        var attrs = new Dictionary<string, object?> { ["provider"] = "app-27", ["query"] = "Export" };
        var updateAttrs = new Dictionary<string, object?> { ["sync"] = false, ["confirm"] = true };
        var eventAttrs = StatusEventAttributes();
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.ListAsync(42, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.SearchAsync(42, attrs, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.CreateAsync(42, attrs, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.UpdateAsync(42, 7, updateAttrs, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.RefreshAsync(42, 7, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.StatusEventAsync(42, 7, eventAttrs, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.UnlinkAsync(42, 7, updateAttrs, token));
    }
}
