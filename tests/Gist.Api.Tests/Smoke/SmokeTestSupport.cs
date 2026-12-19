using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Gist.Api.Tests.Smoke;

internal sealed record RecordedSmokeRequest(
    string Method,
    Uri Uri,
    string Body,
    IReadOnlyDictionary<string, string> Headers,
    IReadOnlyDictionary<string, string> ContentHeaders)
{
    internal string? Header(string name)
        => Headers.TryGetValue(name, out string? value) ? value : null;

    internal string? ContentHeader(string name)
        => ContentHeaders.TryGetValue(name, out string? value) ? value : null;
}

internal sealed class RecordingHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string, HttpResponseMessage> _responder;
    private readonly List<RecordedSmokeRequest> _requests = [];
    private readonly object _gate = new();

    internal RecordingHandler(Func<HttpRequestMessage, string, HttpResponseMessage> responder)
    {
        _responder = responder;
    }

    internal IReadOnlyList<RecordedSmokeRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToArray();
            }
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IEnumerable<string>> header in request.Headers)
        {
            headers[header.Key] = string.Join(", ", header.Value);
        }

        var contentHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (request.Content is not null)
        {
            foreach (KeyValuePair<string, IEnumerable<string>> header in request.Content.Headers)
            {
                contentHeaders[header.Key] = string.Join(", ", header.Value);
            }
        }

        var recorded = new RecordedSmokeRequest(request.Method.Method, request.RequestUri!, body, headers, contentHeaders);
        lock (_gate)
        {
            _requests.Add(recorded);
        }

        return _responder(request, body);
    }
}

internal sealed class ThrowingHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => throw new HttpRequestException("TRANSPORT-SECRET-MARKER");
}

internal static class SmokeTestResponses
{
    internal static HttpResponseMessage Json(HttpStatusCode status, string json)
        => new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    internal static GistClient CreateClient(HttpMessageHandler handler, string token, int maxRetries = 2)
    {
        var httpClient = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        return new GistClient(token, httpClient, new GistClientOptions { MaxRetries = maxRetries });
    }
}

internal sealed class SmokeFakeApi
{
    internal bool ContactsHasNext { get; set; } = true;

    internal bool SearchHasNext { get; set; } = true;

    internal bool NewsCentersEmpty { get; set; }

    private JsonObject _contact = new()
    {
        ["id"] = 101,
    };

    private JsonObject _company = new()
    {
        ["id"] = 501,
    };

    private JsonObject _pipeline = new()
    {
        ["id"] = 601,
    };

    private JsonObject _stage = new()
    {
        ["id"] = 602,
    };

    private JsonObject _deal = new()
    {
        ["id"] = 603,
    };

    private JsonObject _collection = new()
    {
        ["id"] = "collection-701",
    };

    private JsonObject _article = new()
    {
        ["id"] = "article-702",
    };

    private JsonObject _newsItem = new()
    {
        ["id"] = 802,
    };

    private JsonObject _store = new()
    {
        ["store_id"] = "store-901",
    };

    private JsonObject _conversation = new()
    {
        ["id"] = 401,
    };

    private bool _contactDeleted;

    internal HttpResponseMessage Respond(HttpRequestMessage request, string bodyText)
    {
        string method = request.Method.Method;
        string path = request.RequestUri!.AbsolutePath;
        string[] segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString)
            .ToArray();
        Dictionary<string, string> query = ParseQuery(request.RequestUri);
        string? auth = request.Headers.Authorization?.ToString();
        if (auth == "Bearer bad")
        {
            return SmokeTestResponses.Json(HttpStatusCode.Unauthorized, "{\"message\":\"Invalid token\"}");
        }

        JsonNode? body = null;
        if (!string.IsNullOrWhiteSpace(bodyText))
        {
            try
            {
                body = JsonNode.Parse(bodyText);
            }
            catch (JsonException)
            {
                body = null;
            }
        }

        if (method == "GET" && path == "/token/info")
        {
            return Envelope("workspace_id", "4uowcpnl");
        }

        if (TryHandleLookupResource(method, segments, query, body, out HttpResponseMessage? response))
        {
            return response!;
        }

        if (TryHandleContacts(method, segments, query, body, out response))
        {
            return response!;
        }

        if (TryHandleCompanies(method, segments, query, body, out response))
        {
            return response!;
        }

        if (TryHandleNotes(method, segments, body, out response))
        {
            return response!;
        }

        if (TryHandleCrm(method, segments, body, query, out response))
        {
            return response!;
        }

        if (TryHandleContent(method, segments, query, body, out response))
        {
            return response!;
        }

        if (TryHandleConversations(method, segments, query, body, out response))
        {
            return response!;
        }

        if (TryHandleEcommerce(method, segments, body, out response))
        {
            return response!;
        }

        return SmokeTestResponses.Json(HttpStatusCode.NotFound, $"{{\"message\":\"Unhandled {method} {path}\"}}");
    }

    private bool TryHandleLookupResource(
        string method,
        string[] segments,
        Dictionary<string, string> query,
        JsonNode? body,
        out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length == 0)
        {
            return false;
        }

        if (method == "GET" && segments is ["teammates"])
        {
            if (query.ContainsKey("email"))
            {
                response = Envelope("teammate", new JsonObject { ["id"] = 42, ["email"] = query["email"] });
            }
            else
            {
                response = Envelope("teammates", new JsonArray(new JsonObject { ["id"] = 42, ["email"] = "teammate@example.com" }));
            }

            return true;
        }

        if (method == "GET" && segments is ["teammates", var teammateId])
        {
            response = Envelope("teammate", new JsonObject { ["id"] = ParseId(teammateId), ["email"] = "teammate@example.com" });
            return true;
        }

        if (method == "GET" && segments is ["teams"])
        {
            response = Envelope("teams", new JsonArray(new JsonObject { ["id"] = 7 }));
            return true;
        }

        if (method == "GET" && segments is ["teams", var teamId])
        {
            response = Envelope("team", new JsonObject { ["id"] = ParseId(teamId) });
            return true;
        }

        if (method == "GET" && segments is ["segments"])
        {
            response = Envelope("segments", new JsonArray(new JsonObject { ["id"] = 21 }));
            return true;
        }

        if (method == "GET" && segments is ["segments", var segmentId])
        {
            response = Envelope("segment", new JsonObject { ["id"] = ParseId(segmentId) });
            return true;
        }

        if (method == "GET" && segments is ["forms"])
        {
            if (query.TryGetValue("form_id", out string? formId))
            {
                response = Envelope("form", new JsonObject { ["id"] = ParseId(formId) });
            }
            else
            {
                response = Envelopes(("forms", new JsonArray(new JsonObject { ["id"] = 22 })), ("page", new JsonObject()));
            }

            return true;
        }

        if (method == "GET" && segments is ["campaigns"])
        {
            response = Envelopes(
                ("campaigns", new JsonArray(new JsonObject { ["id"] = 31, ["name"] = "Campaign" })),
                ("page", new JsonObject()));
            return true;
        }

        if (method == "GET" && segments is ["campaigns", var campaignId])
        {
            response = Envelope("campaign", new JsonObject { ["id"] = ParseId(campaignId) });
            return true;
        }

        if (method == "POST" && segments is ["campaigns"])
        {
            response = Envelope("campaign", new JsonObject { ["id"] = body?["id"]?.DeepClone() ?? JsonValue.Create(31) });
            return true;
        }

        if (method == "GET" && segments is ["subscription_types"])
        {
            response = Envelope("subscription_types", new JsonArray(new JsonObject { ["id"] = 23 }));
            return true;
        }

        if (method == "GET" && segments is ["subscription_types", var subscriptionTypeId])
        {
            response = Envelope("subscription_type", new JsonObject { ["id"] = ParseId(subscriptionTypeId) });
            return true;
        }

        if (method == "GET" && segments is ["events"])
        {
            response = Envelopes(("events", new JsonArray(new JsonObject { ["id"] = 41 })), ("pages", new JsonObject()));
            return true;
        }

        if (method == "POST" && segments is ["events"])
        {
            response = Envelope("event", new JsonObject { ["id"] = 42 });
            return true;
        }

        if (method == "POST" && segments is ["tags"])
        {
            response = SmokeTestResponses.Json(
                HttpStatusCode.Created,
                new JsonObject { ["tag"] = new JsonObject { ["id"] = 701, ["name"] = body?["name"]?.DeepClone() } }.ToJsonString());
            return true;
        }

        if (method == "DELETE" && segments is ["tags", var tagId])
        {
            response = Envelope("tag", new JsonObject { ["id"] = ParseId(tagId) });
            return true;
        }

        return false;
    }

    private bool TryHandleContacts(
        string method,
        string[] segments,
        Dictionary<string, string> query,
        JsonNode? body,
        out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length == 0 || segments[0] != "contacts")
        {
            return false;
        }

        if (method == "POST" && segments is ["contacts"])
        {
            var updated = body as JsonObject ?? new JsonObject();
            updated["id"] = _contact["id"]?.DeepClone() ?? 101;
            _contact = (JsonObject)updated.DeepClone();
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["contact"] = _contact.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["contacts"])
        {
            if (query.TryGetValue("email", out string? email))
            {
                response = Envelope("contact", _contact.DeepClone());
            }
            else if (query.TryGetValue("page", out string? page) && page == "2")
            {
                response = Envelopes(("contacts", new JsonArray(new JsonObject { ["id"] = 102 })), ("pages", new JsonObject()));
            }
            else
            {
                var pages = new JsonObject();
                if (ContactsHasNext)
                {
                    pages["next"] = "https://api.getgist.com/contacts?page=2&per_page=2";
                }

                response = Envelopes(("contacts", new JsonArray(new JsonObject { ["id"] = 100 })), ("pages", pages));
            }

            return true;
        }

        if (method == "DELETE" && segments is ["contacts", var deleteId])
        {
            _contactDeleted = true;
            response = Envelope("contact", _contact.DeepClone());
            return true;
        }

        if (method == "GET" && segments is ["contacts", var findId])
        {
            if (_contactDeleted && findId == "101")
            {
                response = SmokeTestResponses.Json(
                    HttpStatusCode.NotFound,
                    "{\"errors\":[{\"code\":\"not_found\",\"message\":\"Contact not found\"}]}");
            }
            else
            {
                response = Envelope("contact", _contact.DeepClone());
            }

            return true;
        }

        if (method == "POST" && segments is ["contacts", var contactCompaniesId, "companies"])
        {
            response = Envelope("company", new JsonObject { ["id"] = _company["id"]?.DeepClone() ?? JsonValue.Create(501) });
            return true;
        }

        if (method == "GET" && segments is ["contacts", var contactId, "companies"])
        {
            response = Envelopes(
                ("companies", new JsonArray(new JsonObject { ["id"] = _company["id"]?.DeepClone() ?? JsonValue.Create(501) })),
                ("pages", new JsonObject()));
            return true;
        }

        if (method == "DELETE" && segments is ["contacts", var contactCompanyId, "companies", var companyId])
        {
            response = Envelope("company", new JsonObject { ["id"] = ParseId(companyId) });
            return true;
        }

        return false;
    }

    private bool TryHandleCompanies(
        string method,
        string[] segments,
        Dictionary<string, string> query,
        JsonNode? body,
        out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length == 0 || segments[0] != "companies")
        {
            return false;
        }

        if (method == "POST" && segments is ["companies"])
        {
            _company = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _company["id"] = 501;
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["company"] = _company.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["companies"])
        {
            if (query.ContainsKey("external_id") || query.ContainsKey("domain"))
            {
                response = Envelope("company", _company.DeepClone());
            }
            else
            {
                response = Envelopes(("companies", new JsonArray(_company.DeepClone())), ("pages", new JsonObject()));
            }

            return true;
        }

        if (method == "GET" && segments is ["companies", var companyId])
        {
            response = Envelope("company", _company.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["companies", var patchId])
        {
            MergeObject(_company, body);
            response = Envelope("company", _company.DeepClone());
            return true;
        }

        if (method == "GET" && segments is ["companies", var contactsCompanyId, "contacts"])
        {
            response = Envelopes(
                ("contacts", new JsonArray(new JsonObject { ["id"] = _contact["id"]?.DeepClone() ?? JsonValue.Create(101) })),
                ("pages", new JsonObject()));
            return true;
        }

        return false;
    }

    private bool TryHandleNotes(string method, string[] segments, JsonNode? body, out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length < 3 || segments[2] != "notes" || segments[0] is not ("contacts" or "companies"))
        {
            return false;
        }

        if (method == "POST" && segments.Length == 3)
        {
            var note = new JsonObject { ["id"] = 701, ["content"] = body?["content"]?.DeepClone() };
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["note"] = note.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments.Length == 3)
        {
            response = Envelopes(("notes", new JsonArray(new JsonObject { ["id"] = 701 })), ("pages", new JsonObject()));
            return true;
        }

        if (method == "GET" && segments.Length == 4)
        {
            response = Envelope("note", new JsonObject { ["id"] = ParseId(segments[3]) });
            return true;
        }

        if (method == "PATCH" && segments.Length == 4)
        {
            response = Envelope("note", new JsonObject { ["id"] = ParseId(segments[3]), ["content"] = body?["content"]?.DeepClone() });
            return true;
        }

        if (method == "DELETE" && segments.Length == 4)
        {
            response = Envelope("note", new JsonObject { ["id"] = ParseId(segments[3]) });
            return true;
        }

        return false;
    }

    private bool TryHandleCrm(
        string method,
        string[] segments,
        JsonNode? body,
        Dictionary<string, string> query,
        out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length == 0)
        {
            return false;
        }

        if (method == "GET" && segments is ["company_properties"])
        {
            response = Envelope("company_properties", new JsonArray());
            return true;
        }

        if (method == "POST" && segments is ["pipelines"])
        {
            _pipeline = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _pipeline["id"] = 601;
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["pipeline"] = _pipeline.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["pipelines"])
        {
            response = Envelopes(("pipelines", new JsonArray(new JsonObject { ["id"] = 601 })), ("total_count", 1));
            return true;
        }

        if (method == "GET" && segments is ["pipelines", var pipelineId])
        {
            response = Envelope("pipeline", _pipeline.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["pipelines", var updatePipelineId])
        {
            MergeObject(_pipeline, body);
            response = Envelope("pipeline", _pipeline.DeepClone());
            return true;
        }

        if (method == "DELETE" && segments is ["pipelines", var deletePipelineId])
        {
            response = Envelope("pipeline", _pipeline.DeepClone());
            return true;
        }

        if (method == "POST" && segments is ["pipelines", var stagesPipelineId, "stages"])
        {
            _stage = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _stage["id"] = 602;
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["stage"] = _stage.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["pipelines", var listStagesPipelineId, "stages"])
        {
            response = Envelopes(("stages", new JsonArray(new JsonObject { ["id"] = 602 })), ("total_count", 1));
            return true;
        }

        if (method == "GET" && segments is ["pipelines", var findStagePipelineId, "stages", var stageId])
        {
            response = Envelope("stage", _stage.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["pipelines", var updateStagePipelineId, "stages", var updateStageId])
        {
            MergeObject(_stage, body);
            response = Envelope("stage", _stage.DeepClone());
            return true;
        }

        if (method == "DELETE" && segments is ["pipelines", var deleteStagePipelineId, "stages", var deleteStageId])
        {
            response = Envelope("stage", _stage.DeepClone());
            return true;
        }

        if (method == "POST" && segments is ["deals"])
        {
            _deal = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _deal["id"] = 603;
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["deal"] = _deal.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["deals"])
        {
            if (query.ContainsKey("external_id"))
            {
                response = Envelope("deal", _deal.DeepClone());
            }
            else
            {
                response = Envelopes(("deals", new JsonArray(new JsonObject { ["id"] = 603 })), ("pages", new JsonObject()));
            }

            return true;
        }

        if (method == "GET" && segments is ["deals", var dealId])
        {
            response = Envelope("deal", _deal.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["deals", var updateDealId])
        {
            MergeObject(_deal, body);
            response = Envelope("deal", _deal.DeepClone());
            return true;
        }

        if (method == "DELETE" && segments is ["deals", var deleteDealId])
        {
            response = Envelope("deal", _deal.DeepClone());
            return true;
        }

        return false;
    }

    private bool TryHandleContent(
        string method,
        string[] segments,
        Dictionary<string, string> query,
        JsonNode? body,
        out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length == 0)
        {
            return false;
        }

        if (method == "POST" && segments is ["assets"])
        {
            response = SmokeTestResponses.Json(
                HttpStatusCode.Created,
                "{\"asset\":{\"url\":\"https://cdn.example.com/smoke.png\"}}");
            return true;
        }

        if (method == "POST" && segments is ["collections"])
        {
            _collection = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _collection["id"] = "collection-701";
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["collection"] = _collection.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["collections"])
        {
            response = Envelopes(("collections", new JsonArray(new JsonObject { ["id"] = "collection-701" })), ("pages", new JsonObject()));
            return true;
        }

        if (method == "GET" && segments is ["collections", var collectionId])
        {
            response = Envelope("collection", _collection.DeepClone());
            return true;
        }

        if (method == "DELETE" && segments is ["collections", var deleteCollectionId])
        {
            response = Envelope("message", "deleted");
            return true;
        }

        if (method == "POST" && segments is ["articles"])
        {
            _article = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _article["id"] = "article-702";
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["article"] = _article.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["articles"])
        {
            response = Envelopes(("articles", new JsonArray(new JsonObject { ["id"] = "article-702" })), ("pages", new JsonObject()));
            return true;
        }

        if (method == "GET" && segments is ["articles", "search"])
        {
            response = Envelopes(("articles", new JsonArray(new JsonObject { ["id"] = "article-702" })), ("pages", new JsonObject()));
            return true;
        }

        if (method == "GET" && segments is ["articles", "settings"])
        {
            response = Envelope("knowledgebase_setting", new JsonObject { ["id"] = 1 });
            return true;
        }

        if (method == "GET" && segments is ["articles", var articleId])
        {
            response = Envelope("article", _article.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["articles", var updateArticleId])
        {
            MergeObject(_article, body);
            response = Envelope("article", _article.DeepClone());
            return true;
        }

        if (method == "DELETE" && segments is ["articles", var deleteArticleId])
        {
            response = Envelope("message", "deleted");
            return true;
        }

        if (method == "GET" && segments is ["news_centers"])
        {
            var centers = NewsCentersEmpty
                ? new JsonArray()
                : new JsonArray(new JsonObject { ["id"] = 801 });
            response = Envelopes(("news_centers", centers), ("pages", new JsonObject()));
            return true;
        }

        if (method == "GET" && segments is ["news_centers", var centerId])
        {
            response = Envelope("news_center", new JsonObject { ["id"] = ParseId(centerId) });
            return true;
        }

        if (method == "POST" && segments is ["news_centers", var newsCentersId, "news_items"])
        {
            _newsItem = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _newsItem["id"] = 802;
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["news_item"] = _newsItem.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["news_centers", var listCenterId, "news_items"])
        {
            response = Envelopes(("news_items", new JsonArray(new JsonObject { ["id"] = 802 })), ("pages", new JsonObject()));
            return true;
        }

        if (method == "GET" && segments is ["news_centers", var findCenterId, "news_items", var newsItemId])
        {
            response = Envelope("news_item", _newsItem.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["news_centers", var updateCenterId, "news_items", var updateNewsItemId])
        {
            MergeObject(_newsItem, body);
            response = Envelope("news_item", _newsItem.DeepClone());
            return true;
        }

        if (method == "DELETE" && segments is ["news_centers", var deleteCenterId, "news_items", var deleteNewsItemId])
        {
            response = Envelope("message", "deleted");
            return true;
        }

        return false;
    }

    private bool TryHandleConversations(
        string method,
        string[] segments,
        Dictionary<string, string> query,
        JsonNode? body,
        out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length == 0 || segments[0] != "conversations")
        {
            return false;
        }

        if (method == "POST" && segments is ["conversations", "search"])
        {
            if (query.TryGetValue("page", out string? page) && page == "2")
            {
                response = Envelopes(("conversations", new JsonArray(new JsonObject { ["id"] = 302 })), ("pages", new JsonObject()));
            }
            else
            {
                var pages = new JsonObject();
                if (SearchHasNext)
                {
                    pages["next"] = "https://api.getgist.com/conversations/search?page=2&per_page=1";
                }

                response = Envelopes(("conversations", new JsonArray(new JsonObject { ["id"] = 301 })), ("pages", pages));
            }

            return true;
        }

        if (method == "POST" && segments is ["conversations"])
        {
            _conversation = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _conversation["id"] = 401;
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["conversation"] = _conversation.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["conversations", var conversationId])
        {
            response = Envelope("conversation", _conversation.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["conversations", var patchConversationId])
        {
            MergeObject(_conversation, body);
            response = Envelope("conversation", _conversation.DeepClone());
            return true;
        }

        if (method == "DELETE" && segments is ["conversations", var deleteConversationId])
        {
            response = Envelope("conversation", _conversation.DeepClone());
            return true;
        }

        if (method == "POST" && segments is ["conversations", var messagesConversationId, "messages"])
        {
            response = SmokeTestResponses.Json(
                HttpStatusCode.Created,
                new JsonObject { ["message"] = new JsonObject { ["id"] = 501, ["body"] = body?["body"]?.DeepClone() } }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["conversations", var listMessagesConversationId, "messages"])
        {
            response = Envelopes(
                ("messages", new JsonArray(
                    new JsonObject { ["id"] = 501 },
                    new JsonObject { ["id"] = 502 },
                    new JsonObject { ["id"] = 503 })),
                ("pages", new JsonObject()));
            return true;
        }

        if (method == "PATCH" && segments is ["conversations", var assignConversationId, "assign"])
        {
            response = Envelope("conversation", _conversation.DeepClone());
            return true;
        }

        if (method == "POST" && segments is ["conversations", var tagConversationId, "tags"])
        {
            string tagName = body?["tags"]?.GetValue<string>() ?? string.Empty;
            var result = _conversation.DeepClone().AsObject();
            result["tags"] = new JsonArray(new JsonObject { ["id"] = 601, ["name"] = tagName });
            response = Envelope("conversation", result);
            return true;
        }

        if (method == "DELETE" && segments is ["conversations", var untagConversationId, "tags"])
        {
            response = Envelope("conversation", _conversation.DeepClone());
            return true;
        }

        return false;
    }

    private bool TryHandleEcommerce(
        string method,
        string[] segments,
        JsonNode? body,
        out HttpResponseMessage? response)
    {
        response = null;
        if (segments.Length < 2 || segments[0] != "ecommerce" || segments[1] != "stores")
        {
            return false;
        }

        if (method == "GET" && segments is ["ecommerce", "stores"])
        {
            response = Envelopes(("ecommerce_stores", new JsonArray()), ("pages", new JsonObject()));
            return true;
        }

        if (method == "POST" && segments is ["ecommerce", "stores"])
        {
            _store = (JsonObject)(body as JsonObject ?? new JsonObject()).DeepClone();
            _store["store_id"] = "store-901";
            response = SmokeTestResponses.Json(HttpStatusCode.Created, new JsonObject { ["ecommerce_store"] = _store.DeepClone() }.ToJsonString());
            return true;
        }

        if (method == "GET" && segments is ["ecommerce", "stores", var storeId])
        {
            response = Envelope("ecommerce_store", _store.DeepClone());
            return true;
        }

        if (method == "PATCH" && segments is ["ecommerce", "stores", var updateStoreId])
        {
            MergeObject(_store, body);
            response = Envelope("ecommerce_store", _store.DeepClone());
            return true;
        }

        if (segments.Length >= 4)
        {
            string resource = segments[3];
            string? id = segments.Length >= 5 ? segments[4] : null;
            string? child = segments.Length >= 6 ? segments[5] : null;

            if (resource == "customers" && method == "POST" && id is null)
            {
                response = EcommerceCreated("ecommerce_customer", body);
                return true;
            }

            if (resource == "customers" && method == "GET" && id is not null)
            {
                response = Envelope("ecommerce_customer", new JsonObject { ["id"] = id });
                return true;
            }

            if (resource == "customers" && method == "PATCH" && id is not null)
            {
                response = Envelope("ecommerce_customer", new JsonObject { ["id"] = id });
                return true;
            }

            if (resource == "customers" && child == "cart" && method == "POST" && id is not null)
            {
                response = Envelope("ecommerce_cart", new JsonObject { ["id"] = "cart-1" });
                return true;
            }

            if (resource == "customers" && child == "cart" && method == "DELETE" && id is not null)
            {
                response = Envelope("ecommerce_cart", new JsonObject { ["id"] = "cart-1" });
                return true;
            }

            if (resource == "categories" && method == "POST" && id is null)
            {
                response = EcommerceCreated("ecommerce_category", body);
                return true;
            }

            if (resource == "categories" && method == "GET" && id is not null)
            {
                response = Envelope("ecommerce_category", new JsonObject { ["id"] = id });
                return true;
            }

            if (resource == "categories" && method == "PATCH" && id is not null)
            {
                response = Envelope("ecommerce_category", new JsonObject { ["id"] = id });
                return true;
            }

            if (resource == "products" && method == "POST" && id is null)
            {
                response = EcommerceCreated("ecommerce_product", body);
                return true;
            }

            if (resource == "products" && method == "GET" && id is not null && child is null)
            {
                response = Envelope("ecommerce_product", new JsonObject { ["id"] = id });
                return true;
            }

            if (resource == "products" && method == "PATCH" && id is not null && child is null)
            {
                response = Envelope("ecommerce_product", new JsonObject { ["id"] = id });
                return true;
            }

            if (resource == "products" && child == "variants" && method == "POST" && id is not null)
            {
                response = EcommerceCreated("ecommerce_product_variant", body);
                return true;
            }

            if (resource == "products" && child == "variants" && method == "GET" && id is not null)
            {
                string variantId = segments[6];
                response = Envelope("ecommerce_product_variant", new JsonObject { ["id"] = variantId });
                return true;
            }

            if (resource == "products" && child == "variants" && method == "PATCH" && id is not null)
            {
                string variantId = segments[6];
                response = Envelope("ecommerce_product_variant", new JsonObject { ["id"] = variantId });
                return true;
            }

            if (resource == "orders" && method == "POST" && id is null)
            {
                response = EcommerceCreated("ecommerce_order", body);
                return true;
            }

            if (resource == "orders" && method == "PATCH" && id is not null)
            {
                response = Envelope("ecommerce_order", new JsonObject { ["id"] = id });
                return true;
            }
        }

        return false;
    }

    private static HttpResponseMessage EcommerceCreated(string envelope, JsonNode? body)
    {
        JsonObject result = (body as JsonObject ?? new JsonObject()).DeepClone().AsObject();
        if (!result.ContainsKey("id"))
        {
            result["id"] = "created-1";
        }

        return SmokeTestResponses.Json(
            HttpStatusCode.Created,
            new JsonObject { [envelope] = result }.ToJsonString());
    }

    private static HttpResponseMessage Envelope(string property, JsonNode? value)
    {
        var payload = new JsonObject { [property] = value };
        return SmokeTestResponses.Json(HttpStatusCode.OK, payload.ToJsonString());
    }

    private static HttpResponseMessage Envelopes(params (string Key, JsonNode? Value)[] entries)
    {
        var payload = new JsonObject();
        foreach ((string key, JsonNode? value) in entries)
        {
            payload[key] = value;
        }

        return SmokeTestResponses.Json(HttpStatusCode.OK, payload.ToJsonString());
    }

    private static void MergeObject(JsonObject target, JsonNode? source)
    {
        if (source is not JsonObject sourceObject)
        {
            return;
        }

        foreach (KeyValuePair<string, JsonNode?> property in sourceObject)
        {
            target[property.Key] = property.Value?.DeepClone();
        }
    }

    private static JsonNode ParseId(string value)
        => long.TryParse(value, out long number)
            ? JsonValue.Create(number)!
            : JsonValue.Create(value)!;

    private static Dictionary<string, string> ParseQuery(Uri uri)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string query = uri.Query.TrimStart('?');
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=', 2);
            string key = Uri.UnescapeDataString(parts[0].Replace('+', ' '));
            string value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : string.Empty;
            result[key] = value;
        }

        return result;
    }
}
