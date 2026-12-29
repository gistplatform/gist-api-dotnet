using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Text.Json;

namespace Gist.Api.Parity.Tests;

public sealed class ParityTests
{
    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Gist.Api.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find the SDK repository root.");
    }

    private const string SampleContract = """
        ## Operation inventory
        | Operation | Verb | Path | IDs | Query | Body | Marker | List | Auth | Notes |
        | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
        | client.token_info | GET | /token/info | none | none | none | workspace_id | none | all | none |
        ## Named behavioural cases
        | Case ID | Ruby example | Behaviour | Input | Expected outcome |
        | --- | --- | --- | --- | --- |
        | CORE-001 | client | constructor | token | success |
        | RES-310 | teams | lookup | id | team |
        """;

    private static string InventoryPath()
        => Path.Combine(RepoRoot(), "tools", "Parity", "contract-inventory.json");

    private static string InventoryJson()
        => File.ReadAllText(InventoryPath());

    private static ContractInventory LoadInventory()
        => InventoryParser.Parse(InventoryJson());

    private static string TestAssemblyPath()
    {
        string baseDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string configuration = Path.GetFileName(Path.GetDirectoryName(baseDirectory) ?? string.Empty);
        string root = RepoRoot();
        string preferred = Path.Combine(root, "tests", "Gist.Api.Tests", "bin", configuration, "net10.0", "Gist.Api.Tests.dll");
        if (File.Exists(preferred))
        {
            return preferred;
        }

        throw new InvalidOperationException($"Gist.Api.Tests.dll not found under {root}.");
    }

    private static Assembly LoadTestAssembly()
    {
        string path = TestAssemblyPath();
        string directory = Path.GetDirectoryName(path)!;
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            string candidate = Path.Combine(directory, $"{name.Name}.dll");
            return File.Exists(candidate) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate) : null;
        };
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
    }

    private static TestDescriptor Runnable(string methodId, string[] operations, string[] cases)
        => new()
        {
            MethodId = methodId,
            DisplayName = methodId,
            Status = TestStatus.Runnable,
            Kind = "Fact",
            Operations = operations,
            Cases = cases,
        };

    [Fact]
    public void RejectsMissingParentIdEvenWhenTheMethodIsAsync()
    {
        ApiInspection api = ApiInspector.Inspect(typeof(GistClient).Assembly);
        var variants = api.Operations["ecommerce.variants.update"];
        variants.Clear();
        variants.Add(Assert.Single(api.Operations["ecommerce.products.update"]));

        List<string> errors = ApiInspector.Validate(LoadInventory(), api);

        Assert.Contains(errors, error => error.Contains("invalid public signature for operation ecommerce.variants.update", StringComparison.Ordinal));
    }

    [Fact]
    public void ParsesContractTables()
    {
        ContractInventory contract = ContractParser.Parse(SampleContract);

        Assert.Equal(new OperationSpec("client.token_info", "GET", "/token/info"), Assert.Single(contract.Operations));
        Assert.Equal(new[] { "CORE-001", "RES-310" }, contract.Cases);
    }

    [Fact]
    public void IgnoresTrailingNonCaseTables()
    {
        string contract = SampleContract
            + "\n## SDK coverage matrix\n| ID | Operation | Ruby |\n| ---: | --- | --- |\n| 1 | client.token_info | [info](https://example.test) |\n";

        ContractInventory parsed = ContractParser.Parse(contract);

        Assert.Equal(new[] { "CORE-001", "RES-310" }, parsed.Cases);
    }

    [Theory]
    [InlineData("| CORE-133 | ./spec/gist_api/client_spec.rb | behaviour | input | outcome |")]
    [InlineData("| RES-561 | ./spec/gist_api/resources/teams_spec.rb | behaviour | input | outcome |")]
    public void RejectsCaseRowsAppendedAfterTrailingMatrixOrOtherTable(string appendedRow)
    {
        string matrix = "\n## SDK coverage matrix\n"
            + "| ID | Operation | Ruby | Python | Node | PHP | Go | Java | .NET |\n"
            + "| ---: | --- | --- | --- | --- | --- | --- | --- | --- |\n"
            + "| 1 | client.token_info | [info](https://example.test#RES-311) | [info](https://example.test) | [info](https://example.test) | [info](https://example.test) | [info](https://example.test) | [info](https://example.test) | [info](https://example.test) |\n";
        string otherTable = "\n## Notes\n| Key | Value |\n| --- | --- |\n| owner | SDK |\n";

        foreach (string trailing in new[] { matrix, otherTable })
        {
            string contract = SampleContract + trailing + appendedRow + "\n";
            FormatException error = Assert.Throws<FormatException>(() => ContractParser.Parse(contract));
            Assert.Contains("appears outside the named case table", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EmbeddedInventoryIncludesEveryOperationAndCase()
    {
        ContractInventory inventory = LoadInventory();

        Assert.Equal(189, inventory.Operations.Count);
        Assert.Equal(560, inventory.Cases.Count);
        Assert.Equal("client.token_info", inventory.Operations[0].Name);
        Assert.Equal("ecommerce.carts.delete", inventory.Operations[^60].Name);
        Assert.Equal(
            new[]
            {
                "article_redirects.list",
                "article_redirects.find",
                "article_redirects.create",
                "article_redirects.update",
                "article_redirects.delete",
                "collections.contents",
                "collections.update_contents",
                "help_center.contents",
                "help_center.update_contents",
                "ticket_types.list",
                "ticket_types.find",
                "ticket_states.list",
                "tickets.list",
                "tickets.find",
                "tickets.search",
                "tickets.create",
                "conversations.convert_to_ticket",
                "tickets.update",
                "tickets.messages",
                "tickets.add_note",
                "tickets.assign",
                "tickets.change_status",
                "tickets.link",
                "tickets.unlink",
                "tickets.share",
                "tickets.delete",
                "ideas.list",
                "ideas.find",
                "ideas.create",
                "ideas.update",
                "ideas.status_preview",
                "ideas.change_status",
                "idea_issues.list",
                "idea_issues.search",
                "idea_issues.create",
                "idea_issues.update",
                "idea_issues.refresh",
                "idea_issues.status_event",
                "idea_issues.unlink",
                "insights.list",
                "insights.find",
                "insights.create",
                "insights.update",
                "insights.extract",
                "insights.extraction",
                "boards.list",
                "boards.find",
                "roadmap.list",
                "roadmap.find",
                "posts.list",
                "posts.find",
                "posts.create",
                "posts.update",
                "posts.preview",
                "posts.publish",
                "posts.unpublish",
                "posts.status_preview",
                "posts.change_status",
                "news_items.shipping_preview",
            },
            inventory.Operations.TakeLast(59).Select(operation => operation.Name).ToArray());
        Assert.Equal("news_items.shipping_preview", inventory.Operations[^1].Name);
        Assert.Equal(132, inventory.Cases.Count(id => id.StartsWith("CORE-", StringComparison.Ordinal)));
        Assert.Equal(428, inventory.Cases.Count(id => id.StartsWith("RES-", StringComparison.Ordinal)));
        string[] expectedCases =
        [
            .. ContractInventory.ExpectedCaseRanges.SelectMany(range =>
                Enumerable.Range(range.Start, range.Count).Select(number => $"{range.Prefix}-{number:000}")),
        ];
        Assert.Equal(expectedCases, inventory.Cases);
        Assert.Equal(1, inventory.Version);
    }

    [Fact]
    public void SupportsExplicitNoncontiguousCaseRangesAndRejectsGaps()
    {
        CaseRange[] ranges =
        [
            new("CORE", 1, 2),
            new("RES", 1, 2),
            new("RES", 5, 6),
        ];
        string[] cases = ["CORE-001", "CORE-002", "RES-001", "RES-002", "RES-005", "RES-006"];

        InventoryParser.ValidateCaseCoverage(cases, ranges, expectedCoreCases: 2, expectedResourceCases: 4);

        FormatException outside = Assert.Throws<FormatException>(() => InventoryParser.ValidateCaseCoverage(
            ["CORE-001", "CORE-002", "RES-001", "RES-003", "RES-005", "RES-006"],
            ranges,
            expectedCoreCases: 2,
            expectedResourceCases: 4));
        Assert.Contains("case ID 'RES-003' is out of range", outside.Message, StringComparison.Ordinal);
        FormatException missing = Assert.Throws<FormatException>(() => InventoryParser.ValidateCaseCoverage(
            ["CORE-001", "CORE-002", "RES-001", "RES-002", "RES-006"],
            ranges,
            expectedCoreCases: 2,
            expectedResourceCases: 4));
        Assert.Contains("expected 6 cases, found 5", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DetectsContractDrift()
    {
        ContractInventory inventory = ContractParser.Parse(SampleContract);
        string text = SampleContract;
        text = text.Replace(
            "| client.token_info | GET | /token/info |",
            "| client.token_info | POST | /token/info |",
            StringComparison.Ordinal);
        string caseLine = text.Split('\n').First(line => line.StartsWith("| CORE-001 |", StringComparison.Ordinal));
        text = text.Replace(caseLine + "\n", string.Empty, StringComparison.Ordinal);

        ContractInventory drifted = ContractParser.Parse(text);
        string[] errors = [.. DriftChecker.Compare(inventory, drifted)];

        Assert.Contains(errors, error => error.Contains("operation changed: client.token_info", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("case missing from contract: CORE-001", StringComparison.Ordinal));
    }

    [Fact]
    public void InspectsActualPublicMethodsIncludingNestedEcommerce()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);

        Assert.Empty(ApiInspector.Validate(inventory, inspection));
        Assert.Equal(189, inspection.Operations.Count);
        Assert.True(inspection.Operations.TryGetValue("ecommerce.stores.list", out List<ApiMethod>? ecommerce));
        ApiMethod method = Assert.Single(ecommerce);
        Assert.Equal("ListAsync", method.Method.Name);
        Assert.Contains("GistClient.Ecommerce.Stores.ListAsync", method.Signature, StringComparison.Ordinal);
        Assert.True(inspection.Operations.TryGetValue("contacts.find_by", out List<ApiMethod>? findBy));
        Assert.Contains("Contacts.FindByAsync", Assert.Single(findBy).Signature, StringComparison.Ordinal);
        foreach (string operation in new[]
        {
            "article_redirects.list",
            "article_redirects.find",
            "article_redirects.create",
            "article_redirects.update",
            "article_redirects.delete",
        })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? redirects));
            Assert.Contains("GistClient.ArticleRedirects.", Assert.Single(redirects).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[] { "collections.contents", "collections.update_contents" })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? contents));
            Assert.Contains("GistClient.Collections.", Assert.Single(contents).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[] { "help_center.contents", "help_center.update_contents" })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? contents));
            Assert.Contains("GistClient.HelpCenter.", Assert.Single(contents).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[] { "ticket_types.list", "ticket_types.find" })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? ticketTypes));
            Assert.Contains("GistClient.TicketTypes.", Assert.Single(ticketTypes).Signature, StringComparison.Ordinal);
        }

        Assert.True(inspection.Operations.TryGetValue("ticket_states.list", out List<ApiMethod>? ticketStates));
        Assert.Contains("GistClient.TicketStates.", Assert.Single(ticketStates).Signature, StringComparison.Ordinal);

        foreach (string operation in new[]
        {
            "tickets.list",
            "tickets.find",
            "tickets.search",
            "tickets.create",
            "tickets.update",
            "tickets.messages",
            "tickets.add_note",
            "tickets.assign",
            "tickets.change_status",
            "tickets.link",
            "tickets.unlink",
            "tickets.share",
            "tickets.delete",
        })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? tickets));
            Assert.Contains("GistClient.Tickets.", Assert.Single(tickets).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[]
        {
            "ideas.list",
            "ideas.find",
            "ideas.create",
            "ideas.update",
            "ideas.status_preview",
            "ideas.change_status",
        })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? ideas));
            Assert.Contains("GistClient.Ideas.", Assert.Single(ideas).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[]
        {
            "idea_issues.list",
            "idea_issues.search",
            "idea_issues.create",
            "idea_issues.update",
            "idea_issues.refresh",
            "idea_issues.status_event",
            "idea_issues.unlink",
        })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? ideaIssues));
            Assert.Contains("GistClient.IdeaIssues.", Assert.Single(ideaIssues).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[]
        {
            "insights.list",
            "insights.find",
            "insights.create",
            "insights.update",
            "insights.extract",
            "insights.extraction",
        })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? insights));
            Assert.Contains("GistClient.Insights.", Assert.Single(insights).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[] { "boards.list", "boards.find" })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? boards));
            Assert.Contains("GistClient.Boards.", Assert.Single(boards).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[] { "roadmap.list", "roadmap.find" })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? roadmap));
            Assert.Contains("GistClient.Roadmap.", Assert.Single(roadmap).Signature, StringComparison.Ordinal);
        }

        foreach (string operation in new[]
        {
            "posts.list",
            "posts.find",
            "posts.create",
            "posts.update",
            "posts.preview",
            "posts.publish",
            "posts.unpublish",
            "posts.status_preview",
            "posts.change_status",
        })
        {
            Assert.True(inspection.Operations.TryGetValue(operation, out List<ApiMethod>? posts));
            Assert.Contains("GistClient.Posts.", Assert.Single(posts).Signature, StringComparison.Ordinal);
        }

        Assert.True(inspection.Operations.TryGetValue("news_items.shipping_preview", out List<ApiMethod>? newsPreview));
        Assert.Contains("GistClient.NewsItems.", Assert.Single(newsPreview).Signature, StringComparison.Ordinal);

        Assert.True(inspection.Operations.TryGetValue("conversations.convert_to_ticket", out List<ApiMethod>? convert));
        Assert.Contains("GistClient.Conversations.", Assert.Single(convert).Signature, StringComparison.Ordinal);
    }

    [Fact]
    public void DetectsMissingArticleRedirectBindingAndAsyncCounterpart()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        var withoutDelete = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
        withoutDelete.Remove("article_redirects.delete");

        List<string> missingErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutDelete });
        Assert.Contains(
            missingErrors,
            error => error.Contains("missing public method for operation article_redirects.delete", StringComparison.Ordinal)
                && error.Contains("GistClient.ArticleRedirects.DeleteAsync", StringComparison.Ordinal));

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["article_redirects.find"] =
            [
                new ApiMethod
                {
                    OperationName = "article_redirects.find",
                    Method = typeof(NonAsyncRedirectBinding).GetMethod(nameof(NonAsyncRedirectBinding.Find))!,
                    OwnerPath = "GistClient.ArticleRedirects",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        Assert.Contains(
            asyncErrors,
            error => error.Contains("invalid public signature for operation article_redirects.find", StringComparison.Ordinal)
                && error.Contains("method name must end with Async", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsMissingHelpCenterContentsBindingAndAsyncCounterpart()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        var withoutUpdate = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
        withoutUpdate.Remove("help_center.update_contents");

        List<string> missingErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutUpdate });
        Assert.Contains(
            missingErrors,
            error => error.Contains("missing public method for operation help_center.update_contents", StringComparison.Ordinal)
                && error.Contains("GistClient.HelpCenter.UpdateContentsAsync", StringComparison.Ordinal));

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["help_center.contents"] =
            [
                new ApiMethod
                {
                    OperationName = "help_center.contents",
                    Method = typeof(NonAsyncHelpCenterBinding).GetMethod(nameof(NonAsyncHelpCenterBinding.Contents))!,
                    OwnerPath = "GistClient.HelpCenter",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        Assert.Contains(
            asyncErrors,
            error => error.Contains("invalid public signature for operation help_center.contents", StringComparison.Ordinal)
                && error.Contains("method name must end with Async", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsMissingTicketReadBindingAndAsyncCounterpart()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        var withoutFind = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
        withoutFind.Remove("tickets.find");

        List<string> missingErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutFind });
        Assert.Contains(
            missingErrors,
            error => error.Contains("missing public method for operation tickets.find", StringComparison.Ordinal)
                && error.Contains("GistClient.Tickets.FindAsync", StringComparison.Ordinal));

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["ticket_states.list"] =
            [
                new ApiMethod
                {
                    OperationName = "ticket_states.list",
                    Method = typeof(NonAsyncTicketStatesBinding).GetMethod(nameof(NonAsyncTicketStatesBinding.List))!,
                    OwnerPath = "GistClient.TicketStates",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        Assert.Contains(
            asyncErrors,
            error => error.Contains("invalid public signature for operation ticket_states.list", StringComparison.Ordinal)
                && error.Contains("method name must end with Async", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsMissingTicketSearchBindingAndAsyncCounterpart()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        var withoutSearch = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
        withoutSearch.Remove("tickets.search");

        List<string> missingErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutSearch });
        Assert.Contains(
            missingErrors,
            error => error.Contains("missing public method for operation tickets.search", StringComparison.Ordinal)
                && error.Contains("GistClient.Tickets.SearchAsync", StringComparison.Ordinal));

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["tickets.search"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.search",
                    Method = typeof(NonAsyncTicketSearchBinding).GetMethod(nameof(NonAsyncTicketSearchBinding.Search))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        Assert.Contains(
            asyncErrors,
            error => error.Contains("invalid public signature for operation tickets.search", StringComparison.Ordinal)
                && error.Contains("method name must end with Async", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsMissingTicketWriteBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("tickets.create", "GistClient.Tickets.CreateAsync"),
            ("conversations.convert_to_ticket", "GistClient.Conversations.ConvertToTicketAsync"),
            ("tickets.update", "GistClient.Tickets.UpdateAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["tickets.create"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.create",
                    Method = typeof(NonAsyncTicketWriteBinding).GetMethod(nameof(NonAsyncTicketWriteBinding.Create))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
            ["conversations.convert_to_ticket"] =
            [
                new ApiMethod
                {
                    OperationName = "conversations.convert_to_ticket",
                    Method = typeof(NonAsyncTicketWriteBinding).GetMethod(nameof(NonAsyncTicketWriteBinding.ConvertToTicket))!,
                    OwnerPath = "GistClient.Conversations",
                },
            ],
            ["tickets.update"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.update",
                    Method = typeof(NonAsyncTicketWriteBinding).GetMethod(nameof(NonAsyncTicketWriteBinding.Update))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingTicketPrivateActivityBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("tickets.messages", "GistClient.Tickets.MessagesAsync"),
            ("tickets.add_note", "GistClient.Tickets.AddNoteAsync"),
            ("tickets.assign", "GistClient.Tickets.AssignAsync"),
            ("tickets.change_status", "GistClient.Tickets.ChangeStatusAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["tickets.messages"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.messages",
                    Method = typeof(NonAsyncTicketActivityBinding).GetMethod(nameof(NonAsyncTicketActivityBinding.Messages))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
            ["tickets.add_note"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.add_note",
                    Method = typeof(NonAsyncTicketActivityBinding).GetMethod(nameof(NonAsyncTicketActivityBinding.AddNote))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
            ["tickets.assign"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.assign",
                    Method = typeof(NonAsyncTicketActivityBinding).GetMethod(nameof(NonAsyncTicketActivityBinding.Assign))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
            ["tickets.change_status"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.change_status",
                    Method = typeof(NonAsyncTicketActivityBinding).GetMethod(nameof(NonAsyncTicketActivityBinding.ChangeStatus))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingTicketLinkShareAndDeletionBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("tickets.link", "GistClient.Tickets.LinkAsync"),
            ("tickets.unlink", "GistClient.Tickets.UnlinkAsync"),
            ("tickets.share", "GistClient.Tickets.ShareAsync"),
            ("tickets.delete", "GistClient.Tickets.DeleteAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["tickets.link"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.link",
                    Method = typeof(NonAsyncTicketLifecycleBinding).GetMethod(nameof(NonAsyncTicketLifecycleBinding.Link))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
            ["tickets.unlink"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.unlink",
                    Method = typeof(NonAsyncTicketLifecycleBinding).GetMethod(nameof(NonAsyncTicketLifecycleBinding.Unlink))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
            ["tickets.share"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.share",
                    Method = typeof(NonAsyncTicketLifecycleBinding).GetMethod(nameof(NonAsyncTicketLifecycleBinding.Share))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
            ["tickets.delete"] =
            [
                new ApiMethod
                {
                    OperationName = "tickets.delete",
                    Method = typeof(NonAsyncTicketLifecycleBinding).GetMethod(nameof(NonAsyncTicketLifecycleBinding.Delete))!,
                    OwnerPath = "GistClient.Tickets",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingIdeaBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("ideas.list", "GistClient.Ideas.ListAsync"),
            ("ideas.find", "GistClient.Ideas.FindAsync"),
            ("ideas.create", "GistClient.Ideas.CreateAsync"),
            ("ideas.update", "GistClient.Ideas.UpdateAsync"),
            ("ideas.status_preview", "GistClient.Ideas.StatusPreviewAsync"),
            ("ideas.change_status", "GistClient.Ideas.ChangeStatusAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["ideas.list"] =
            [
                new ApiMethod
                {
                    OperationName = "ideas.list",
                    Method = typeof(NonAsyncIdeaBinding).GetMethod(nameof(NonAsyncIdeaBinding.List))!,
                    OwnerPath = "GistClient.Ideas",
                },
            ],
            ["ideas.find"] =
            [
                new ApiMethod
                {
                    OperationName = "ideas.find",
                    Method = typeof(NonAsyncIdeaBinding).GetMethod(nameof(NonAsyncIdeaBinding.Find))!,
                    OwnerPath = "GistClient.Ideas",
                },
            ],
            ["ideas.create"] =
            [
                new ApiMethod
                {
                    OperationName = "ideas.create",
                    Method = typeof(NonAsyncIdeaBinding).GetMethod(nameof(NonAsyncIdeaBinding.Create))!,
                    OwnerPath = "GistClient.Ideas",
                },
            ],
            ["ideas.update"] =
            [
                new ApiMethod
                {
                    OperationName = "ideas.update",
                    Method = typeof(NonAsyncIdeaBinding).GetMethod(nameof(NonAsyncIdeaBinding.Update))!,
                    OwnerPath = "GistClient.Ideas",
                },
            ],
            ["ideas.status_preview"] =
            [
                new ApiMethod
                {
                    OperationName = "ideas.status_preview",
                    Method = typeof(NonAsyncIdeaBinding).GetMethod(nameof(NonAsyncIdeaBinding.StatusPreview))!,
                    OwnerPath = "GistClient.Ideas",
                },
            ],
            ["ideas.change_status"] =
            [
                new ApiMethod
                {
                    OperationName = "ideas.change_status",
                    Method = typeof(NonAsyncIdeaBinding).GetMethod(nameof(NonAsyncIdeaBinding.ChangeStatus))!,
                    OwnerPath = "GistClient.Ideas",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingIdeaIssueBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("idea_issues.list", "GistClient.IdeaIssues.ListAsync"),
            ("idea_issues.search", "GistClient.IdeaIssues.SearchAsync"),
            ("idea_issues.create", "GistClient.IdeaIssues.CreateAsync"),
            ("idea_issues.update", "GistClient.IdeaIssues.UpdateAsync"),
            ("idea_issues.refresh", "GistClient.IdeaIssues.RefreshAsync"),
            ("idea_issues.status_event", "GistClient.IdeaIssues.StatusEventAsync"),
            ("idea_issues.unlink", "GistClient.IdeaIssues.UnlinkAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["idea_issues.list"] =
            [
                new ApiMethod
                {
                    OperationName = "idea_issues.list",
                    Method = typeof(NonAsyncIdeaIssueBinding).GetMethod(nameof(NonAsyncIdeaIssueBinding.List))!,
                    OwnerPath = "GistClient.IdeaIssues",
                },
            ],
            ["idea_issues.search"] =
            [
                new ApiMethod
                {
                    OperationName = "idea_issues.search",
                    Method = typeof(NonAsyncIdeaIssueBinding).GetMethod(nameof(NonAsyncIdeaIssueBinding.Search))!,
                    OwnerPath = "GistClient.IdeaIssues",
                },
            ],
            ["idea_issues.create"] =
            [
                new ApiMethod
                {
                    OperationName = "idea_issues.create",
                    Method = typeof(NonAsyncIdeaIssueBinding).GetMethod(nameof(NonAsyncIdeaIssueBinding.Create))!,
                    OwnerPath = "GistClient.IdeaIssues",
                },
            ],
            ["idea_issues.update"] =
            [
                new ApiMethod
                {
                    OperationName = "idea_issues.update",
                    Method = typeof(NonAsyncIdeaIssueBinding).GetMethod(nameof(NonAsyncIdeaIssueBinding.Update))!,
                    OwnerPath = "GistClient.IdeaIssues",
                },
            ],
            ["idea_issues.refresh"] =
            [
                new ApiMethod
                {
                    OperationName = "idea_issues.refresh",
                    Method = typeof(NonAsyncIdeaIssueBinding).GetMethod(nameof(NonAsyncIdeaIssueBinding.Refresh))!,
                    OwnerPath = "GistClient.IdeaIssues",
                },
            ],
            ["idea_issues.status_event"] =
            [
                new ApiMethod
                {
                    OperationName = "idea_issues.status_event",
                    Method = typeof(NonAsyncIdeaIssueBinding).GetMethod(nameof(NonAsyncIdeaIssueBinding.StatusEvent))!,
                    OwnerPath = "GistClient.IdeaIssues",
                },
            ],
            ["idea_issues.unlink"] =
            [
                new ApiMethod
                {
                    OperationName = "idea_issues.unlink",
                    Method = typeof(NonAsyncIdeaIssueBinding).GetMethod(nameof(NonAsyncIdeaIssueBinding.Unlink))!,
                    OwnerPath = "GistClient.IdeaIssues",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingInsightBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("insights.list", "GistClient.Insights.ListAsync"),
            ("insights.find", "GistClient.Insights.FindAsync"),
            ("insights.create", "GistClient.Insights.CreateAsync"),
            ("insights.update", "GistClient.Insights.UpdateAsync"),
            ("insights.extract", "GistClient.Insights.ExtractAsync"),
            ("insights.extraction", "GistClient.Insights.ExtractionAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["insights.list"] =
            [
                new ApiMethod
                {
                    OperationName = "insights.list",
                    Method = typeof(NonAsyncInsightBinding).GetMethod(nameof(NonAsyncInsightBinding.List))!,
                    OwnerPath = "GistClient.Insights",
                },
            ],
            ["insights.find"] =
            [
                new ApiMethod
                {
                    OperationName = "insights.find",
                    Method = typeof(NonAsyncInsightBinding).GetMethod(nameof(NonAsyncInsightBinding.Find))!,
                    OwnerPath = "GistClient.Insights",
                },
            ],
            ["insights.create"] =
            [
                new ApiMethod
                {
                    OperationName = "insights.create",
                    Method = typeof(NonAsyncInsightBinding).GetMethod(nameof(NonAsyncInsightBinding.Create))!,
                    OwnerPath = "GistClient.Insights",
                },
            ],
            ["insights.update"] =
            [
                new ApiMethod
                {
                    OperationName = "insights.update",
                    Method = typeof(NonAsyncInsightBinding).GetMethod(nameof(NonAsyncInsightBinding.Update))!,
                    OwnerPath = "GistClient.Insights",
                },
            ],
            ["insights.extract"] =
            [
                new ApiMethod
                {
                    OperationName = "insights.extract",
                    Method = typeof(NonAsyncInsightBinding).GetMethod(nameof(NonAsyncInsightBinding.Extract))!,
                    OwnerPath = "GistClient.Insights",
                },
            ],
            ["insights.extraction"] =
            [
                new ApiMethod
                {
                    OperationName = "insights.extraction",
                    Method = typeof(NonAsyncInsightBinding).GetMethod(nameof(NonAsyncInsightBinding.Extraction))!,
                    OwnerPath = "GistClient.Insights",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingBoardAndRoadmapBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("boards.list", "GistClient.Boards.ListAsync"),
            ("boards.find", "GistClient.Boards.FindAsync"),
            ("roadmap.list", "GistClient.Roadmap.ListAsync"),
            ("roadmap.find", "GistClient.Roadmap.FindAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["boards.list"] =
            [
                new ApiMethod
                {
                    OperationName = "boards.list",
                    Method = typeof(NonAsyncBoardBinding).GetMethod(nameof(NonAsyncBoardBinding.List))!,
                    OwnerPath = "GistClient.Boards",
                },
            ],
            ["boards.find"] =
            [
                new ApiMethod
                {
                    OperationName = "boards.find",
                    Method = typeof(NonAsyncBoardBinding).GetMethod(nameof(NonAsyncBoardBinding.Find))!,
                    OwnerPath = "GistClient.Boards",
                },
            ],
            ["roadmap.list"] =
            [
                new ApiMethod
                {
                    OperationName = "roadmap.list",
                    Method = typeof(NonAsyncRoadmapBinding).GetMethod(nameof(NonAsyncRoadmapBinding.List))!,
                    OwnerPath = "GistClient.Roadmap",
                },
            ],
            ["roadmap.find"] =
            [
                new ApiMethod
                {
                    OperationName = "roadmap.find",
                    Method = typeof(NonAsyncRoadmapBinding).GetMethod(nameof(NonAsyncRoadmapBinding.Find))!,
                    OwnerPath = "GistClient.Roadmap",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingPostBindingsAndAsyncCounterparts()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        (string Operation, string ExpectedMember)[] operations =
        [
            ("posts.list", "GistClient.Posts.ListAsync"),
            ("posts.find", "GistClient.Posts.FindAsync"),
            ("posts.create", "GistClient.Posts.CreateAsync"),
            ("posts.update", "GistClient.Posts.UpdateAsync"),
            ("posts.preview", "GistClient.Posts.PreviewAsync"),
            ("posts.publish", "GistClient.Posts.PublishAsync"),
            ("posts.unpublish", "GistClient.Posts.UnpublishAsync"),
            ("posts.status_preview", "GistClient.Posts.StatusPreviewAsync"),
            ("posts.change_status", "GistClient.Posts.ChangeStatusAsync"),
        ];

        foreach ((string operation, string expectedMember) in operations)
        {
            var withoutOperation = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
            withoutOperation.Remove(operation);
            List<string> missingErrors = ApiInspector.Validate(
                inventory,
                new ApiInspection { Operations = withoutOperation });
            Assert.Contains(
                missingErrors,
                error => error.Contains($"missing public method for operation {operation}", StringComparison.Ordinal)
                    && error.Contains(expectedMember, StringComparison.Ordinal));
        }

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["posts.list"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.list",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.List))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.find"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.find",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.Find))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.create"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.create",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.Create))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.update"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.update",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.Update))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.preview"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.preview",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.Preview))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.publish"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.publish",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.Publish))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.unpublish"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.unpublish",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.Unpublish))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.status_preview"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.status_preview",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.StatusPreview))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
            ["posts.change_status"] =
            [
                new ApiMethod
                {
                    OperationName = "posts.change_status",
                    Method = typeof(NonAsyncPostBinding).GetMethod(nameof(NonAsyncPostBinding.ChangeStatus))!,
                    OwnerPath = "GistClient.Posts",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        foreach ((string operation, _) in operations)
        {
            Assert.Contains(
                asyncErrors,
                error => error.Contains($"invalid public signature for operation {operation}", StringComparison.Ordinal)
                    && error.Contains("method name must end with Async", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DetectsMissingNewsShippingPreviewBindingAndAsyncCounterpart()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        var withoutShippingPreview = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal);
        withoutShippingPreview.Remove("news_items.shipping_preview");

        List<string> missingErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutShippingPreview });
        Assert.Contains(
            missingErrors,
            error => error.Contains("missing public method for operation news_items.shipping_preview", StringComparison.Ordinal)
                && error.Contains("GistClient.NewsItems.ShippingPreviewAsync", StringComparison.Ordinal));

        var withoutAsync = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["news_items.shipping_preview"] =
            [
                new ApiMethod
                {
                    OperationName = "news_items.shipping_preview",
                    Method = typeof(NonAsyncNewsItemBinding).GetMethod(nameof(NonAsyncNewsItemBinding.ShippingPreview))!,
                    OwnerPath = "GistClient.NewsItems",
                },
            ],
        };
        List<string> asyncErrors = ApiInspector.Validate(
            inventory,
            new ApiInspection { Operations = withoutAsync });
        Assert.Contains(
            asyncErrors,
            error => error.Contains("invalid public signature for operation news_items.shipping_preview", StringComparison.Ordinal)
                && error.Contains("method name must end with Async", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsMissingPublicMethod()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection inspection = ApiInspector.Inspect(typeof(GistClient).Assembly);
        var operations = new Dictionary<string, List<ApiMethod>>(inspection.Operations, StringComparer.Ordinal)
        {
            ["contacts.not_implemented"] = [],
        };
        var missing = new ApiInspection { Operations = operations };
        var expanded = new ContractInventory
        {
            Version = inventory.Version,
            Operations = [.. inventory.Operations, new OperationSpec("contacts.not_implemented", "GET", "/contacts/nope")],
            Cases = inventory.Cases,
        };

        List<string> errors = ApiInspector.Validate(expanded, missing);

        Assert.Contains(errors, error => error.Contains("missing public method for operation contacts.not_implemented", StringComparison.Ordinal));
    }

    [Fact]
    public void DiscoversActualTestsAndMapsAllCasesAndOperations()
    {
        ContractInventory inventory = LoadInventory();
        Assembly assembly = LoadTestAssembly();
        TestDiscoveryResult discovery = TestDiscovery.Discover(assembly);

        Assert.Empty(discovery.Errors);
        Assert.Contains(discovery.Tests, test => test.Kind == "Theory" && test.Status == TestStatus.Runnable);
        Assert.DoesNotContain(discovery.Tests, test => test.Status == TestStatus.Skipped);

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Empty(validation.Errors);
        Assert.Equal(189, validation.OperationTests.Count);
        Assert.Equal(560, validation.CaseTests.Count);
        Assert.All(validation.OperationTests.Values, tests => Assert.NotEmpty(tests));
        Assert.All(validation.CaseTests.Values, tests => Assert.Single(tests));
    }

    [Fact]
    public void AllowsManyTestsForOneOperation()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("contacts.list", "GET", "/contacts")],
            Cases = ["CORE-001", "CORE-002"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(Runnable("Tests.One", ["contacts.list"], ["CORE-001"]));
        discovery.Tests.Add(Runnable("Tests.Two", ["contacts.list"], ["CORE-002"]));

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Empty(validation.Errors);
        Assert.Equal(2, validation.OperationTests["contacts.list"].Count);
    }

    [Fact]
    public void DetectsMissingOperationMapping()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("contacts.list", "GET", "/contacts")],
            Cases = ["CORE-001"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(Runnable("Tests.One", [], ["CORE-001"]));

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Contains(validation.Errors, error => error.Contains("untested operation: contacts.list", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsMissingCaseMapping()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("contacts.list", "GET", "/contacts")],
            Cases = ["CORE-001", "CORE-002"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(Runnable("Tests.One", ["contacts.list"], ["CORE-001"]));

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Contains(validation.Errors, error => error.Contains("missing case mapping: CORE-002", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsUnknownMappings()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("contacts.list", "GET", "/contacts")],
            Cases = ["CORE-001"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(Runnable("Tests.One", ["contacts.unknown"], ["CORE-999"]));

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Contains(validation.Errors, error => error.Contains("unknown Operation trait 'contacts.unknown'", StringComparison.Ordinal));
        Assert.Contains(validation.Errors, error => error.Contains("unknown Case trait 'CORE-999'", StringComparison.Ordinal));
        Assert.Contains(validation.Errors, error => error.Contains("untested operation: contacts.list", StringComparison.Ordinal));
        Assert.Contains(validation.Errors, error => error.Contains("missing case mapping: CORE-001", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsStaleMappingsAfterRemovalFromInventory()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("article_redirects.list", "GET", "/article_redirects")],
            Cases = ["RES-311"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(Runnable(
            "Tests.StaleBinding",
            ["article_redirects.find"],
            ["RES-320"]));

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Contains(validation.Errors, error => error.Contains("unknown Operation trait 'article_redirects.find'", StringComparison.Ordinal));
        Assert.Contains(validation.Errors, error => error.Contains("unknown Case trait 'RES-320'", StringComparison.Ordinal));
        Assert.Contains(validation.Errors, error => error.Contains("untested operation: article_redirects.list", StringComparison.Ordinal));
        Assert.Contains(validation.Errors, error => error.Contains("missing case mapping: RES-311", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsDuplicateCaseOnDistinctTestMethods()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("contacts.list", "GET", "/contacts")],
            Cases = ["CORE-001"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(Runnable("Tests.One", ["contacts.list"], ["CORE-001"]));
        discovery.Tests.Add(Runnable("Tests.Two", ["contacts.list"], ["CORE-001"]));

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Contains(validation.Errors, error => error.Contains("duplicate case mapping: CORE-001", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsDuplicateTraitOnSameMethod()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("contacts.list", "GET", "/contacts")],
            Cases = ["CORE-001"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(Runnable("Tests.One", ["contacts.list", "contacts.list"], ["CORE-001", "CORE-001"]));

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Contains(validation.Errors, error => error.Contains("duplicate Operation trait 'contacts.list'", StringComparison.Ordinal));
        Assert.Contains(validation.Errors, error => error.Contains("duplicate Case trait 'CORE-001'", StringComparison.Ordinal));
    }

    [Fact]
    public void DetectsSkippedTestAndNonRunnableTrait()
    {
        var inventory = new ContractInventory
        {
            Version = 1,
            Operations = [new OperationSpec("contacts.list", "GET", "/contacts")],
            Cases = ["CORE-001"],
        };
        var discovery = new TestDiscoveryResult();
        discovery.Tests.Add(new TestDescriptor
        {
            MethodId = "Tests.Skipped",
            DisplayName = "Tests.Skipped",
            Status = TestStatus.Skipped,
            Kind = "Fact",
            Detail = "skip reason",
            Operations = ["contacts.list"],
            Cases = ["CORE-001"],
        });
        discovery.Tests.Add(new TestDescriptor
        {
            MethodId = "Tests.NotATest",
            DisplayName = "Tests.NotATest",
            Status = TestStatus.NonRunnable,
            Kind = "Trait",
            Detail = "trait on a method without Fact or Theory",
            Operations = ["contacts.list"],
            Cases = ["CORE-001"],
        });

        TestValidationResult validation = TestValidator.Validate(inventory, discovery);

        Assert.Contains(validation.Errors, error => error.Contains("skipped test", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(validation.Errors, error => error.Contains("non-runnable trait", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DiscoversSkippedFactAndNonRunnableTraitFromAssembly()
    {
        AssemblyBuilder assemblyBuilder = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("ParityDiscoveryFixture"),
            AssemblyBuilderAccess.Run);
        ModuleBuilder module = assemblyBuilder.DefineDynamicModule("ParityDiscoveryFixture");
        TypeBuilder type = module.DefineType("ParityDiscoveryFixture.Tests", TypeAttributes.Public | TypeAttributes.Class);

        MethodBuilder skipped = type.DefineMethod("SkippedCase", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
        CustomAttributeBuilder fact = new(
            typeof(FactAttribute).GetConstructor(Type.EmptyTypes)!,
            [],
            [typeof(FactAttribute).GetProperty(nameof(FactAttribute.Skip))!],
            ["skip reason"]);
        skipped.SetCustomAttribute(fact);
        CustomAttributeBuilder caseTrait = new(
            typeof(TraitAttribute).GetConstructor([typeof(string), typeof(string)])!,
            ["Case", "CORE-001"]);
        skipped.SetCustomAttribute(caseTrait);

        MethodBuilder notTest = type.DefineMethod("NotATest", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
        CustomAttributeBuilder operationTrait = new(
            typeof(TraitAttribute).GetConstructor([typeof(string), typeof(string)])!,
            ["Operation", "contacts.list"]);
        notTest.SetCustomAttribute(operationTrait);
        type.CreateType();

        TestDiscoveryResult discovery = TestDiscovery.Discover(assemblyBuilder);

        Assert.Contains(discovery.Tests, test => test.DisplayName.EndsWith("SkippedCase", StringComparison.Ordinal) && test.Status == TestStatus.Skipped && test.Cases.Contains("CORE-001"));
        Assert.Contains(discovery.Tests, test => test.DisplayName.EndsWith("NotATest", StringComparison.Ordinal) && test.Status == TestStatus.NonRunnable && test.Operations.Contains("contacts.list"));
    }

    [Fact]
    public void RejectsMalformedInventory()
    {
        string valid = InventoryJson();
        var malformed = new[]
        {
            "{",
            valid.Replace("\"version\": 1", "\"version\": 99", StringComparison.Ordinal),
            valid.Replace("\"name\": \"client.token_info\"", "\"name\": \"Bad Operation\"", StringComparison.Ordinal),
            valid.Replace("\"RES-428\"", "\"RES-429\"", StringComparison.Ordinal),
            valid.Replace(",\n    \"RES-428\"", string.Empty, StringComparison.Ordinal),
        };

        foreach (string json in malformed)
        {
            FormatException error = Assert.Throws<FormatException>(() => InventoryParser.Parse(json));
            Assert.False(string.IsNullOrWhiteSpace(error.Message));
        }

        FormatException rangeError = Assert.Throws<FormatException>(
            () => InventoryParser.Parse(valid.Replace("\"RES-428\"", "\"RES-429\"", StringComparison.Ordinal)));
        Assert.Contains("out of range", rangeError.Message, StringComparison.Ordinal);
        FormatException missingCaseError = Assert.Throws<FormatException>(
            () => InventoryParser.Parse(valid.Replace(",\n    \"RES-428\"", string.Empty, StringComparison.Ordinal)));
        Assert.Contains("expected 560 cases, found 559", missingCaseError.Message, StringComparison.Ordinal);

        using var document = System.Text.Json.JsonDocument.Parse(valid);
        string operations = string.Join(
            ",",
            document.RootElement.GetProperty("operations").EnumerateArray().Skip(1).Select(operation => operation.GetRawText()));
        string cases = document.RootElement.GetProperty("cases").GetRawText();
        string missingOperation = $"{{\"version\":1,\"operations\":[{operations}],\"cases\":{cases}}}";
        FormatException countError = Assert.Throws<FormatException>(() => InventoryParser.Parse(missingOperation));
        Assert.Contains("189", countError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EvaluatePrintsEveryOperationWithSignatureAndEvidence()
    {
        ContractInventory inventory = LoadInventory();
        ApiInspection api = ApiInspector.Inspect(typeof(GistClient).Assembly);
        TestDiscoveryResult discovery = TestDiscovery.Discover(LoadTestAssembly());

        ParityResult result = ParityChecker.Evaluate(inventory, null, api, discovery);

        Assert.True(result.Success, string.Join(Environment.NewLine, result.Errors));
        string[] operationLines = [.. result.ReportLines.Where(line => line.StartsWith("OK ", StringComparison.Ordinal))];
        Assert.Equal(189, operationLines.Length);
        string tokenInfo = Assert.Single(operationLines, line => line.Contains(" client.token_info |", StringComparison.Ordinal));
        Assert.Contains("TokenInfoAsync", tokenInfo, StringComparison.Ordinal);
        Assert.Contains("tests:", tokenInfo, StringComparison.Ordinal);
        Assert.Contains("CORE-017", tokenInfo, StringComparison.Ordinal);
        string ecommerce = Assert.Single(operationLines, line => line.Contains(" ecommerce.stores.list |", StringComparison.Ordinal));
        Assert.Contains("Ecommerce.Stores.ListAsync", ecommerce, StringComparison.Ordinal);
        string redirects = Assert.Single(operationLines, line => line.Contains(" article_redirects.find |", StringComparison.Ordinal));
        Assert.Contains("ArticleRedirects.FindAsync", redirects, StringComparison.Ordinal);
        Assert.Contains("RES-313", redirects, StringComparison.Ordinal);
        Assert.Contains("RES-314", redirects, StringComparison.Ordinal);
        string updateContents = Assert.Single(operationLines, line => line.Contains(" collections.update_contents |", StringComparison.Ordinal));
        Assert.Contains("Collections.UpdateContentsAsync", updateContents, StringComparison.Ordinal);
        Assert.Contains("RES-323", updateContents, StringComparison.Ordinal);
        Assert.Contains("RES-324", updateContents, StringComparison.Ordinal);
        string helpCenter = Assert.Single(operationLines, line => line.Contains(" help_center.contents |", StringComparison.Ordinal));
        Assert.Contains("HelpCenter.ContentsAsync", helpCenter, StringComparison.Ordinal);
        Assert.Contains("RES-325", helpCenter, StringComparison.Ordinal);
        Assert.Contains("RES-326", helpCenter, StringComparison.Ordinal);
        string ticketTypesList = Assert.Single(operationLines, line => line.Contains(" ticket_types.list |", StringComparison.Ordinal));
        Assert.Contains("TicketTypes.ListAsync", ticketTypesList, StringComparison.Ordinal);
        Assert.Contains("RES-329", ticketTypesList, StringComparison.Ordinal);
        Assert.Contains("RES-330", ticketTypesList, StringComparison.Ordinal);
        string ticketTypesFind = Assert.Single(operationLines, line => line.Contains(" ticket_types.find |", StringComparison.Ordinal));
        Assert.Contains("TicketTypes.FindAsync", ticketTypesFind, StringComparison.Ordinal);
        Assert.Contains("RES-331", ticketTypesFind, StringComparison.Ordinal);
        Assert.Contains("RES-332", ticketTypesFind, StringComparison.Ordinal);
        string ticketStatesList = Assert.Single(operationLines, line => line.Contains(" ticket_states.list |", StringComparison.Ordinal));
        Assert.Contains("TicketStates.ListAsync", ticketStatesList, StringComparison.Ordinal);
        Assert.Contains("RES-333", ticketStatesList, StringComparison.Ordinal);
        Assert.Contains("RES-334", ticketStatesList, StringComparison.Ordinal);
        string ticketsList = Assert.Single(operationLines, line => line.Contains(" tickets.list |", StringComparison.Ordinal));
        Assert.Contains("Tickets.ListAsync", ticketsList, StringComparison.Ordinal);
        Assert.Contains("RES-335", ticketsList, StringComparison.Ordinal);
        Assert.Contains("RES-336", ticketsList, StringComparison.Ordinal);
        string ticketsFind = Assert.Single(operationLines, line => line.Contains(" tickets.find |", StringComparison.Ordinal));
        Assert.Contains("Tickets.FindAsync", ticketsFind, StringComparison.Ordinal);
        Assert.Contains("RES-337", ticketsFind, StringComparison.Ordinal);
        Assert.Contains("RES-338", ticketsFind, StringComparison.Ordinal);
        string ticketsSearch = Assert.Single(operationLines, line => line.Contains(" tickets.search |", StringComparison.Ordinal));
        Assert.Contains("Tickets.SearchAsync", ticketsSearch, StringComparison.Ordinal);
        Assert.Contains("RES-339", ticketsSearch, StringComparison.Ordinal);
        Assert.Contains("RES-340", ticketsSearch, StringComparison.Ordinal);
        string ticketsCreate = Assert.Single(operationLines, line => line.Contains(" tickets.create |", StringComparison.Ordinal));
        Assert.Contains("Tickets.CreateAsync", ticketsCreate, StringComparison.Ordinal);
        Assert.Contains("RES-341", ticketsCreate, StringComparison.Ordinal);
        Assert.Contains("RES-342", ticketsCreate, StringComparison.Ordinal);
        string convertToTicket = Assert.Single(operationLines, line => line.Contains(" conversations.convert_to_ticket |", StringComparison.Ordinal));
        Assert.Contains("Conversations.ConvertToTicketAsync", convertToTicket, StringComparison.Ordinal);
        Assert.Contains("RES-343", convertToTicket, StringComparison.Ordinal);
        Assert.Contains("RES-344", convertToTicket, StringComparison.Ordinal);
        string ticketsUpdate = Assert.Single(operationLines, line => line.Contains(" tickets.update |", StringComparison.Ordinal));
        Assert.Contains("Tickets.UpdateAsync", ticketsUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-345", ticketsUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-346", ticketsUpdate, StringComparison.Ordinal);
        string ticketsMessages = Assert.Single(operationLines, line => line.Contains(" tickets.messages |", StringComparison.Ordinal));
        Assert.Contains("Tickets.MessagesAsync", ticketsMessages, StringComparison.Ordinal);
        Assert.Contains("RES-347", ticketsMessages, StringComparison.Ordinal);
        Assert.Contains("RES-348", ticketsMessages, StringComparison.Ordinal);
        string ticketsAddNote = Assert.Single(operationLines, line => line.Contains(" tickets.add_note |", StringComparison.Ordinal));
        Assert.Contains("Tickets.AddNoteAsync", ticketsAddNote, StringComparison.Ordinal);
        Assert.Contains("RES-349", ticketsAddNote, StringComparison.Ordinal);
        Assert.Contains("RES-350", ticketsAddNote, StringComparison.Ordinal);
        string ticketsAssign = Assert.Single(operationLines, line => line.Contains(" tickets.assign |", StringComparison.Ordinal));
        Assert.Contains("Tickets.AssignAsync", ticketsAssign, StringComparison.Ordinal);
        Assert.Contains("RES-351", ticketsAssign, StringComparison.Ordinal);
        Assert.Contains("RES-352", ticketsAssign, StringComparison.Ordinal);
        string ticketsChangeStatus = Assert.Single(operationLines, line => line.Contains(" tickets.change_status |", StringComparison.Ordinal));
        Assert.Contains("Tickets.ChangeStatusAsync", ticketsChangeStatus, StringComparison.Ordinal);
        Assert.Contains("RES-353", ticketsChangeStatus, StringComparison.Ordinal);
        Assert.Contains("RES-354", ticketsChangeStatus, StringComparison.Ordinal);
        string ticketsLink = Assert.Single(operationLines, line => line.Contains(" tickets.link |", StringComparison.Ordinal));
        Assert.Contains("Tickets.LinkAsync", ticketsLink, StringComparison.Ordinal);
        Assert.Contains("RES-355", ticketsLink, StringComparison.Ordinal);
        Assert.Contains("RES-356", ticketsLink, StringComparison.Ordinal);
        string ticketsUnlink = Assert.Single(operationLines, line => line.Contains(" tickets.unlink |", StringComparison.Ordinal));
        Assert.Contains("Tickets.UnlinkAsync", ticketsUnlink, StringComparison.Ordinal);
        Assert.Contains("RES-357", ticketsUnlink, StringComparison.Ordinal);
        Assert.Contains("RES-358", ticketsUnlink, StringComparison.Ordinal);
        string ticketsShare = Assert.Single(operationLines, line => line.Contains(" tickets.share |", StringComparison.Ordinal));
        Assert.Contains("Tickets.ShareAsync", ticketsShare, StringComparison.Ordinal);
        Assert.Contains("RES-359", ticketsShare, StringComparison.Ordinal);
        Assert.Contains("RES-360", ticketsShare, StringComparison.Ordinal);
        string ticketsDelete = Assert.Single(operationLines, line => line.Contains(" tickets.delete |", StringComparison.Ordinal));
        Assert.Contains("Tickets.DeleteAsync", ticketsDelete, StringComparison.Ordinal);
        Assert.Contains("RES-361", ticketsDelete, StringComparison.Ordinal);
        Assert.Contains("RES-362", ticketsDelete, StringComparison.Ordinal);
        string ideasList = Assert.Single(operationLines, line => line.Contains(" ideas.list |", StringComparison.Ordinal));
        Assert.Contains("Ideas.ListAsync", ideasList, StringComparison.Ordinal);
        Assert.Contains("RES-363", ideasList, StringComparison.Ordinal);
        Assert.Contains("RES-364", ideasList, StringComparison.Ordinal);
        string ideasFind = Assert.Single(operationLines, line => line.Contains(" ideas.find |", StringComparison.Ordinal));
        Assert.Contains("Ideas.FindAsync", ideasFind, StringComparison.Ordinal);
        Assert.Contains("RES-365", ideasFind, StringComparison.Ordinal);
        Assert.Contains("RES-366", ideasFind, StringComparison.Ordinal);
        string ideasCreate = Assert.Single(operationLines, line => line.Contains(" ideas.create |", StringComparison.Ordinal));
        Assert.Contains("Ideas.CreateAsync", ideasCreate, StringComparison.Ordinal);
        Assert.Contains("RES-367", ideasCreate, StringComparison.Ordinal);
        Assert.Contains("RES-368", ideasCreate, StringComparison.Ordinal);
        string ideasUpdate = Assert.Single(operationLines, line => line.Contains(" ideas.update |", StringComparison.Ordinal));
        Assert.Contains("Ideas.UpdateAsync", ideasUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-369", ideasUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-370", ideasUpdate, StringComparison.Ordinal);
        string ideasStatusPreview = Assert.Single(operationLines, line => line.Contains(" ideas.status_preview |", StringComparison.Ordinal));
        Assert.Contains("Ideas.StatusPreviewAsync", ideasStatusPreview, StringComparison.Ordinal);
        Assert.Contains("RES-371", ideasStatusPreview, StringComparison.Ordinal);
        Assert.Contains("RES-372", ideasStatusPreview, StringComparison.Ordinal);
        string ideasChangeStatus = Assert.Single(operationLines, line => line.Contains(" ideas.change_status |", StringComparison.Ordinal));
        Assert.Contains("Ideas.ChangeStatusAsync", ideasChangeStatus, StringComparison.Ordinal);
        Assert.Contains("RES-373", ideasChangeStatus, StringComparison.Ordinal);
        Assert.Contains("RES-374", ideasChangeStatus, StringComparison.Ordinal);
        string ideaIssuesList = Assert.Single(operationLines, line => line.Contains(" idea_issues.list |", StringComparison.Ordinal));
        Assert.Contains("IdeaIssues.ListAsync", ideaIssuesList, StringComparison.Ordinal);
        Assert.Contains("RES-375", ideaIssuesList, StringComparison.Ordinal);
        Assert.Contains("RES-376", ideaIssuesList, StringComparison.Ordinal);
        string ideaIssuesSearch = Assert.Single(operationLines, line => line.Contains(" idea_issues.search |", StringComparison.Ordinal));
        Assert.Contains("IdeaIssues.SearchAsync", ideaIssuesSearch, StringComparison.Ordinal);
        Assert.Contains("RES-377", ideaIssuesSearch, StringComparison.Ordinal);
        Assert.Contains("RES-378", ideaIssuesSearch, StringComparison.Ordinal);
        string ideaIssuesCreate = Assert.Single(operationLines, line => line.Contains(" idea_issues.create |", StringComparison.Ordinal));
        Assert.Contains("IdeaIssues.CreateAsync", ideaIssuesCreate, StringComparison.Ordinal);
        Assert.Contains("RES-379", ideaIssuesCreate, StringComparison.Ordinal);
        Assert.Contains("RES-380", ideaIssuesCreate, StringComparison.Ordinal);
        string ideaIssuesUpdate = Assert.Single(operationLines, line => line.Contains(" idea_issues.update |", StringComparison.Ordinal));
        Assert.Contains("IdeaIssues.UpdateAsync", ideaIssuesUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-381", ideaIssuesUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-382", ideaIssuesUpdate, StringComparison.Ordinal);
        string ideaIssuesRefresh = Assert.Single(operationLines, line => line.Contains(" idea_issues.refresh |", StringComparison.Ordinal));
        Assert.Contains("IdeaIssues.RefreshAsync", ideaIssuesRefresh, StringComparison.Ordinal);
        Assert.Contains("RES-383", ideaIssuesRefresh, StringComparison.Ordinal);
        Assert.Contains("RES-384", ideaIssuesRefresh, StringComparison.Ordinal);
        string ideaIssuesStatusEvent = Assert.Single(operationLines, line => line.Contains(" idea_issues.status_event |", StringComparison.Ordinal));
        Assert.Contains("IdeaIssues.StatusEventAsync", ideaIssuesStatusEvent, StringComparison.Ordinal);
        Assert.Contains("RES-385", ideaIssuesStatusEvent, StringComparison.Ordinal);
        Assert.Contains("RES-386", ideaIssuesStatusEvent, StringComparison.Ordinal);
        string ideaIssuesUnlink = Assert.Single(operationLines, line => line.Contains(" idea_issues.unlink |", StringComparison.Ordinal));
        Assert.Contains("IdeaIssues.UnlinkAsync", ideaIssuesUnlink, StringComparison.Ordinal);
        Assert.Contains("RES-387", ideaIssuesUnlink, StringComparison.Ordinal);
        Assert.Contains("RES-388", ideaIssuesUnlink, StringComparison.Ordinal);
        string insightsList = Assert.Single(operationLines, line => line.Contains(" insights.list |", StringComparison.Ordinal));
        Assert.Contains("Insights.ListAsync", insightsList, StringComparison.Ordinal);
        Assert.Contains("RES-389", insightsList, StringComparison.Ordinal);
        Assert.Contains("RES-390", insightsList, StringComparison.Ordinal);
        string insightsFind = Assert.Single(operationLines, line => line.Contains(" insights.find |", StringComparison.Ordinal));
        Assert.Contains("Insights.FindAsync", insightsFind, StringComparison.Ordinal);
        Assert.Contains("RES-391", insightsFind, StringComparison.Ordinal);
        Assert.Contains("RES-392", insightsFind, StringComparison.Ordinal);
        string insightsCreate = Assert.Single(operationLines, line => line.Contains(" insights.create |", StringComparison.Ordinal));
        Assert.Contains("Insights.CreateAsync", insightsCreate, StringComparison.Ordinal);
        Assert.Contains("RES-393", insightsCreate, StringComparison.Ordinal);
        Assert.Contains("RES-394", insightsCreate, StringComparison.Ordinal);
        string insightsUpdate = Assert.Single(operationLines, line => line.Contains(" insights.update |", StringComparison.Ordinal));
        Assert.Contains("Insights.UpdateAsync", insightsUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-395", insightsUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-396", insightsUpdate, StringComparison.Ordinal);
        string insightsExtract = Assert.Single(operationLines, line => line.Contains(" insights.extract |", StringComparison.Ordinal));
        Assert.Contains("Insights.ExtractAsync", insightsExtract, StringComparison.Ordinal);
        Assert.Contains("RES-397", insightsExtract, StringComparison.Ordinal);
        Assert.Contains("RES-398", insightsExtract, StringComparison.Ordinal);
        string insightsExtraction = Assert.Single(operationLines, line => line.Contains(" insights.extraction |", StringComparison.Ordinal));
        Assert.Contains("Insights.ExtractionAsync", insightsExtraction, StringComparison.Ordinal);
        Assert.Contains("RES-399", insightsExtraction, StringComparison.Ordinal);
        Assert.Contains("RES-400", insightsExtraction, StringComparison.Ordinal);
        string boardsList = Assert.Single(operationLines, line => line.Contains(" boards.list |", StringComparison.Ordinal));
        Assert.Contains("Boards.ListAsync", boardsList, StringComparison.Ordinal);
        Assert.Contains("RES-401", boardsList, StringComparison.Ordinal);
        Assert.Contains("RES-402", boardsList, StringComparison.Ordinal);
        string boardsFind = Assert.Single(operationLines, line => line.Contains(" boards.find |", StringComparison.Ordinal));
        Assert.Contains("Boards.FindAsync", boardsFind, StringComparison.Ordinal);
        Assert.Contains("RES-403", boardsFind, StringComparison.Ordinal);
        Assert.Contains("RES-404", boardsFind, StringComparison.Ordinal);
        string roadmapList = Assert.Single(operationLines, line => line.Contains(" roadmap.list |", StringComparison.Ordinal));
        Assert.Contains("Roadmap.ListAsync", roadmapList, StringComparison.Ordinal);
        Assert.Contains("RES-405", roadmapList, StringComparison.Ordinal);
        Assert.Contains("RES-406", roadmapList, StringComparison.Ordinal);
        string roadmapFind = Assert.Single(operationLines, line => line.Contains(" roadmap.find |", StringComparison.Ordinal));
        Assert.Contains("Roadmap.FindAsync", roadmapFind, StringComparison.Ordinal);
        Assert.Contains("RES-407", roadmapFind, StringComparison.Ordinal);
        Assert.Contains("RES-408", roadmapFind, StringComparison.Ordinal);
        string postsList = Assert.Single(operationLines, line => line.Contains(" posts.list |", StringComparison.Ordinal));
        Assert.Contains("Posts.ListAsync", postsList, StringComparison.Ordinal);
        Assert.Contains("RES-409", postsList, StringComparison.Ordinal);
        Assert.Contains("RES-410", postsList, StringComparison.Ordinal);
        string postsFind = Assert.Single(operationLines, line => line.Contains(" posts.find |", StringComparison.Ordinal));
        Assert.Contains("Posts.FindAsync", postsFind, StringComparison.Ordinal);
        Assert.Contains("RES-411", postsFind, StringComparison.Ordinal);
        Assert.Contains("RES-412", postsFind, StringComparison.Ordinal);
        string postsCreate = Assert.Single(operationLines, line => line.Contains(" posts.create |", StringComparison.Ordinal));
        Assert.Contains("Posts.CreateAsync", postsCreate, StringComparison.Ordinal);
        Assert.Contains("RES-413", postsCreate, StringComparison.Ordinal);
        Assert.Contains("RES-414", postsCreate, StringComparison.Ordinal);
        string postsUpdate = Assert.Single(operationLines, line => line.Contains(" posts.update |", StringComparison.Ordinal));
        Assert.Contains("Posts.UpdateAsync", postsUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-415", postsUpdate, StringComparison.Ordinal);
        Assert.Contains("RES-416", postsUpdate, StringComparison.Ordinal);
        string postsPreview = Assert.Single(operationLines, line => line.Contains(" posts.preview |", StringComparison.Ordinal));
        Assert.Contains("Posts.PreviewAsync", postsPreview, StringComparison.Ordinal);
        Assert.Contains("RES-417", postsPreview, StringComparison.Ordinal);
        Assert.Contains("RES-418", postsPreview, StringComparison.Ordinal);
        string postsPublish = Assert.Single(operationLines, line => line.Contains(" posts.publish |", StringComparison.Ordinal));
        Assert.Contains("Posts.PublishAsync", postsPublish, StringComparison.Ordinal);
        Assert.Contains("RES-419", postsPublish, StringComparison.Ordinal);
        Assert.Contains("RES-420", postsPublish, StringComparison.Ordinal);
        string postsUnpublish = Assert.Single(operationLines, line => line.Contains(" posts.unpublish |", StringComparison.Ordinal));
        Assert.Contains("Posts.UnpublishAsync", postsUnpublish, StringComparison.Ordinal);
        Assert.Contains("RES-421", postsUnpublish, StringComparison.Ordinal);
        Assert.Contains("RES-422", postsUnpublish, StringComparison.Ordinal);
        string postsStatusPreview = Assert.Single(operationLines, line => line.Contains(" posts.status_preview |", StringComparison.Ordinal));
        Assert.Contains("Posts.StatusPreviewAsync", postsStatusPreview, StringComparison.Ordinal);
        Assert.Contains("RES-423", postsStatusPreview, StringComparison.Ordinal);
        Assert.Contains("RES-424", postsStatusPreview, StringComparison.Ordinal);
        string postsChangeStatus = Assert.Single(operationLines, line => line.Contains(" posts.change_status |", StringComparison.Ordinal));
        Assert.Contains("Posts.ChangeStatusAsync", postsChangeStatus, StringComparison.Ordinal);
        Assert.Contains("RES-425", postsChangeStatus, StringComparison.Ordinal);
        Assert.Contains("RES-426", postsChangeStatus, StringComparison.Ordinal);
        string newsShippingPreview = Assert.Single(operationLines, line => line.Contains(" news_items.shipping_preview |", StringComparison.Ordinal));
        Assert.Contains("NewsItems.ShippingPreviewAsync", newsShippingPreview, StringComparison.Ordinal);
        Assert.Contains("RES-427", newsShippingPreview, StringComparison.Ordinal);
        Assert.Contains("RES-428", newsShippingPreview, StringComparison.Ordinal);
    }

    private sealed class NonAsyncRedirectBinding
    {
        public Task<JsonElement?> Find(object? id, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncHelpCenterBinding
    {
        public Task<JsonElement?> Contents(
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncTicketStatesBinding
    {
        public Task List(CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class NonAsyncTicketSearchBinding
    {
        public Task<Page> Search(
            object? filterQuery = null,
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Page>(null!);
    }

    private sealed class NonAsyncTicketWriteBinding
    {
        public Task<JsonElement?> Create(
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> ConvertToTicket(
            object? conversationId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Update(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncTicketActivityBinding
    {
        public Task<Page> Messages(
            object? ticketId,
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Page>(null!);

        public Task<JsonElement?> AddNote(
            object? ticketId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Assign(
            object? ticketId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> ChangeStatus(
            object? ticketId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncTicketLifecycleBinding
    {
        public Task<JsonElement?> Link(
            object? ticketId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Unlink(
            object? ticketId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Share(
            object? ticketId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Delete(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncIdeaBinding
    {
        public Task<Page> List(
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Page>(null!);

        public Task<JsonElement?> Find(object? id, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Create(
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Update(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> StatusPreview(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> ChangeStatus(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncIdeaIssueBinding
    {
        public Task<JsonElement?> List(object? ideaId, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Search(
            object? ideaId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Create(
            object? ideaId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Update(
            object? ideaId,
            object? issueId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Refresh(
            object? ideaId,
            object? issueId,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> StatusEvent(
            object? ideaId,
            object? issueId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Unlink(
            object? ideaId,
            object? issueId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncInsightBinding
    {
        public Task<Page> List(
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Page>(null!);

        public Task<JsonElement?> Find(object? id, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Create(
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Update(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Extract(
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Extraction(object? requestId, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncBoardBinding
    {
        public Task<Page> List(
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Page>(null!);

        public Task<JsonElement?> Find(object? id, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncRoadmapBinding
    {
        public Task<Page> List(
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Page>(null!);

        public Task<JsonElement?> Find(object? postId, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncPostBinding
    {
        public Task<Page> List(
            IReadOnlyDictionary<string, object?>? query = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<Page>(null!);

        public Task<JsonElement?> Find(object? id, CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Create(
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Update(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Preview(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Publish(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> Unpublish(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> StatusPreview(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);

        public Task<JsonElement?> ChangeStatus(
            object? id,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }

    private sealed class NonAsyncNewsItemBinding
    {
        public Task<JsonElement?> ShippingPreview(
            object? newsCenterId,
            IReadOnlyDictionary<string, object?>? attributes = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<JsonElement?>(null);
    }
}
