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
        }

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
            """{"errors":[{"code":"not_found","field":null,"value":null,"message":"Couldn't find IdeaIssue"}]}""";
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
        Assert.Equal("Couldn't find IdeaIssue", hidden.Message);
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

        Task[] calls =
        [
            scope.Client.IdeaIssues.ListAsync(42, token),
            scope.Client.IdeaIssues.SearchAsync(42, attrs, token),
            scope.Client.IdeaIssues.CreateAsync(42, attrs, token),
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
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.ListAsync(42, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.SearchAsync(42, attrs, token));
        await AssertCanceledAsync((scope, token) => scope.Client.IdeaIssues.CreateAsync(42, attrs, token));
    }
}
