# Gist.Api

The official .NET 10 client for the [Gist API](https://developers.getgist.com/): contacts, conversations, companies, notes, deals and pipelines, events, tags, subscription types, segments, forms, campaigns, teams and teammates, help center articles, collections, help center contents, article redirects, ticket types, ticket states, tickets, ideas, idea issues, insights, public feedback boards and roadmap, private feedback posts, news, file uploads and ecommerce.

`Gist.Api` targets `net10.0`, uses `HttpClient`, `System.Text.Json` and async streams, and has no runtime package dependencies.

## Installation

```sh
dotnet add package Gist.Api
```

Requires .NET 10 (LTS). The package contains only the `net10.0` library, README, CHANGELOG and MIT license.

## Quick start

```csharp
using System.Text.Json;
using Gist.Api;

using var client = new GistClient(Environment.GetEnvironmentVariable("GIST_API_KEY")!);

JsonElement? contact = await client.Contacts.CreateAsync(new Dictionary<string, object?>
{
    ["email"] = "ada@example.com",
    ["name"] = "Ada Lovelace",
});
Console.WriteLine(contact?.GetProperty("id")); // 42

Page contacts = await client.Contacts.ListAsync(new Dictionary<string, object?> { ["per_page"] = 50 });
foreach (JsonElement record in contacts)
{
    Console.WriteLine(record.GetProperty("email"));
}
```

Resource methods return `Task<JsonElement?>`: plain JSON with string keys, with the API's outer wrapper removed where the operation unwraps one. `null` represents an empty 2xx response; returned `JsonElement` values are detached copies that remain usable after the HTTP response is disposed. Unknown response fields are preserved. Attribute methods accept a `Dictionary<string, object?>` (declared as `IReadOnlyDictionary<string, object?>?`) with wire keys; caller dictionaries, arrays and nested values are not mutated, and unknown API fields pass straight through. List methods return a `Page` (see [Pagination](#pagination)). `GistClient` never includes the access token in `ToString()`, diagnostics or exceptions.

The examples below assume `using Gist.Api; using System.Text.Json;` and a `GistClient client` variable are in scope.

## Configuration

`new GistClient(...)` accepts:

| Option | Default | Description |
| --- | --- | --- |
| `access_token` | required | API key or OAuth access token. Raw tokens and `"Bearer <token>"` are both accepted: the token is trimmed, one case-insensitive `Bearer` prefix followed by whitespace is removed, trimmed again, and must be nonempty printable ASCII `U+0021` to `U+007E` without spaces. The client always sends exactly one `Authorization: Bearer <token>` header. |
| `BaseUrl` | `"https://api.getgist.com"` (`GistClient.DefaultBaseUrl`) | Absolute HTTP(S) URL with a nonempty host, optional port and optional path prefix. Trailing slashes are stripped; the path prefix is preserved exactly once on requests and pagination links. Credentials/userinfo, query strings, fragments and malformed URLs are rejected. Redirects are not followed, so a 3xx response raises `ApiException`. |
| `OpenTimeout` | `5` seconds (`TimeSpan.FromSeconds(5)`) | Positive connection timeout up to 2,147,483,647 ms. |
| `ReadTimeout` | `30` seconds (`TimeSpan.FromSeconds(30)`) | Positive timeout up to 4,294,967,294 ms. One budget covers sending through the end of the response body per attempt. |
| `MaxRetries` | `2` | Extra attempts for retryable failures. Must be a nonnegative integer; set to `0` to disable retries. |

```csharp
using Gist.Api;

using var client = new GistClient(
    "your-token",
    new GistClientOptions
    {
        BaseUrl = "https://api.getgist.com",
        OpenTimeout = TimeSpan.FromSeconds(5),
        ReadTimeout = TimeSpan.FromSeconds(30),
        MaxRetries = 2,
    });
```

Invalid options (blank or malformed token, non-HTTP base URL or one with credentials, query or fragment, timeouts outside the ranges above, negative `MaxRetries`, missing `HttpClient` or options) throw `ArgumentException` before any request is sent.

Each request sends `Authorization: Bearer <token>`, `Accept: application/json` and `User-Agent: gist-api-dotnet/<package version> dotnet/<runtime version>`. The SDK version is derived from assembly metadata without build suffix, so 1.0.0 sends `gist-api-dotnet/1.0.0 dotnet/<runtime version>`. `Content-Type: application/json` and a JSON body are sent only for JSON requests with a non-null body; bodyless GET and DELETE requests omit `Content-Type`, and `Conversations.UntagAsync` sends a JSON DELETE body. Tokens are never sent in query parameters.

Positional IDs accept strings or integers, are required, and reject null, blank, `.` and `..` locally with `ArgumentException`. Parent IDs are validated before child IDs. Path segments are percent-encoded as one UTF-8 segment each: form-component encoding, then `+` becomes `%20` and every `.` becomes `%2E` (so `/` becomes `%2F`, `@` becomes `%40`, and so on). Query values use form encoding (space as `+`), and `null` query entries are omitted while `false` and `0` are preserved.

## Client lifetime and injected HttpClient

`GistClient` implements `IDisposable`. Create one per configuration and dispose it when finished, either with `using var client = ...` or an explicit `client.Dispose()`; requesting through a disposed client throws `ObjectDisposedException`. Resource readers are built once per client and return the same object on each access (`client.Contacts is client.Contacts`). `ContactNotes` and `CompanyNotes` are separate `NotesResource` instances bound to contact and company paths, and `client.Ecommerce` is a namespace with seven resource readers (`Stores`, `Customers`, `Orders`, `Products`, `Variants`, `Categories`, `Carts`). Resource objects are plain readers, not subclasses of `GistClient`.

The `new GistClient(accessToken)` and `new GistClient(accessToken, options)` constructors create and own an HTTP transport with safe defaults: redirects disabled, cookies disabled, `ConnectTimeout` equal to `OpenTimeout`, automatic decompression disabled, and `HttpClient.Timeout` set to `Timeout.InfiniteTimeSpan`. `Dispose()` disposes the owned `HttpClient` and its handler.

The `new GistClient(accessToken, httpClient)` and `new GistClient(accessToken, httpClient, options)` constructors are for applications that supply their own client, including one from `IHttpClientFactory`. The SDK never disposes or mutates the supplied `HttpClient`, its handler or its `DefaultRequestHeaders`; the application retains ownership and must configure the handler to meet the same requirements:

```csharp
using System.Net;
using Gist.Api;

using var httpClient = new HttpClient(new SocketsHttpHandler
{
    AllowAutoRedirect = false,
    UseCookies = false,
    ConnectTimeout = TimeSpan.FromSeconds(5),
    AutomaticDecompression = DecompressionMethods.None,
})
{
    Timeout = Timeout.InfiniteTimeSpan,
};
using var client = new GistClient(Environment.GetEnvironmentVariable("GIST_API_KEY")!, httpClient);
```

- **Disable redirects** (`AllowAutoRedirect = false` on `SocketsHttpHandler` or `HttpClientHandler`). The SDK must see redirects as 3xx responses so they raise `ApiException` and never forward credentials to a redirected destination.
- **Do not add retry handlers or policies** (for example Polly handlers, custom retrying `DelegatingHandler`s or handler-level retries). The SDK owns the retry policy; an extra layer can replay a write after an uncertain delivery. Keep the handler and any delegating pipeline free of additional retries.
- **Set `HttpClient.Timeout = Timeout.InfiniteTimeSpan`** so a competing overall client timeout does not race the SDK's `OpenTimeout`, `ReadTimeout` or retry budget.
- **Match the handler's `ConnectTimeout` to `GistClientOptions.OpenTimeout`** (5 seconds by default). The SDK does not mutate an injected handler; the handler's connect timeout enforces the open timeout and supplies the pre-connection failure classification used by retries.
- **Custom handlers and read-timeout start:** the SDK starts its read timeout when the request content begins to serialize (after connect on a network handler) or when response headers arrive. A custom handler or test double that neither serializes the request content nor returns response headers before blocking will not start the SDK read timeout, so it must serialize request content or return headers to start the read timeout. Production applications should use a real network handler such as `SocketsHttpHandler`.

With `IHttpClientFactory`, configure the named client's handler and infinite `Timeout` in the factory registration, then pass the client returned by `CreateClient` to `new GistClient(accessToken, httpClient)`. The SDK does not dispose that factory-owned client.

## Authentication

Use an API key from the Gist dashboard: [Settings → API key](https://app.getgist.com/projects/_/settings/api-key). Full API keys cover these operations subject to endpoint-specific access checks, key state and expiry.

OAuth access tokens work only on the resources an app's scopes cover; elsewhere the API returns `401` (`AuthenticationException`). The SDK does not perform OAuth authorization flows or token refresh; provide a ready access token.

| Resource | OAuth token |
| --- | --- |
| `Contacts` (except `BatchStatusAsync`, `CompaniesAsync`, `AddCompanyAsync`, `RemoveCompanyAsync`) | Yes |
| `Conversations` (including `SearchAsync`; `ConvertToTicketAsync` also requires `write_tickets`) | Yes |
| `Events.ListAsync` | Yes |
| `Tags` | Yes |
| `Teams`, `Teammates` | Yes |
| `TicketTypes`, `TicketStates`, ticket reads (`ListAsync`, `FindAsync`, `SearchAsync`, `MessagesAsync`) | Yes (`read_tickets` scope) |
| `Tickets.CreateAsync`, `Tickets.UpdateAsync`, `Tickets.AddNoteAsync`, `Tickets.AssignAsync`, `Tickets.ChangeStatusAsync`, `Tickets.LinkAsync`, `Tickets.UnlinkAsync`, `Tickets.ShareAsync`, `Tickets.DeleteAsync` | Yes (`write_tickets`; customer `CreateAsync` also requires `write_conversations`) |
| `Ideas.ListAsync`, `Ideas.FindAsync` | Yes (`read_ideas` scope) |
| `Ideas.CreateAsync`, `Ideas.UpdateAsync` | Yes (`write_ideas` scope) |
| `Ideas.StatusPreviewAsync`, `Ideas.ChangeStatusAsync` | Yes (`publish_feedback` scope) |
| `IdeaIssues.ListAsync`, `IdeaIssues.SearchAsync` | Yes (`read_ideas` scope) |
| `IdeaIssues.CreateAsync`, `IdeaIssues.RefreshAsync`, `IdeaIssues.UnlinkAsync` | Yes (`write_ideas` scope; controlling links also require `publish_feedback` for refresh and unlink) |
| `IdeaIssues.UpdateAsync` | Yes (`publish_feedback` scope) |
| `IdeaIssues.StatusEventAsync` | Provider OAuth only: the linked provider application's Gist OAuth grant with `write_ideas` (controlling links also require `publish_feedback`; workspace keys and other OAuth applications get 403) |
| `Insights.ListAsync`, `Insights.FindAsync` | Yes (`read_insights` scope; read-only API keys can read) |
| `Insights.CreateAsync`, `Insights.UpdateAsync` | Yes (`write_insights` scope; full API keys only) |
| `Insights.ExtractAsync`, `Insights.ExtractionAsync` | No: full workspace API key only (read-only keys get 403; OAuth tokens get 401) |
| `Boards.ListAsync`, `Boards.FindAsync`, `Roadmap.ListAsync`, `Roadmap.FindAsync` | Yes (`read_ideas` scope; read-only API keys can read) |
| `Posts.ListAsync`, `Posts.FindAsync`, `Posts.CreateAsync`, `Posts.UpdateAsync`, `Posts.PreviewAsync`, `Posts.PublishAsync`, `Posts.UnpublishAsync`, `Posts.StatusPreviewAsync`, `Posts.ChangeStatusAsync` | Yes (`publish_feedback` scope; read-only API keys get 403 even on GET) |
| `NewsItems.ShippingPreviewAsync` | No: full workspace API key with publish access only (OAuth tokens get 401; read-only keys get 403) |
| `client.TokenInfoAsync` | Yes, with any valid token |
| Everything else: `Events.TrackAsync`, subscription types, segments, forms, campaigns, companies, company properties, contact and company notes, pipelines, stages, deals, articles, collections, help center contents, article redirects, assets, news centers, news items, ecommerce | No: API key only |

Read-only API keys allow ordinary GET requests plus the allowlisted `Conversations.SearchAsync` (`POST /conversations/search`), `Tickets.SearchAsync` (`POST /tickets/search`) and `IdeaIssues.SearchAsync` (`POST /ideas/{ideaId}/issues/search`); any other POST, PATCH or DELETE call raises `PermissionException` (`403`). Private `Posts` calls, including `ListAsync` and `FindAsync`, and `Insights.ExtractionAsync` reject read-only API keys with `PermissionException` (`403`) even on GET.

The API rate limit is 100 requests per 10 seconds per workspace. Requests over the limit return `429` (`RateLimitException`); the client retries them as described under [Retries](#retries).

## Cancellation

Every network operation accepts an optional trailing `CancellationToken`. Cancellation is propagated as `OperationCanceledException` (including `TaskCanceledException`) during I/O, retry delays and paging; a canceled call is never retried and is not wrapped in `ConnectionException`. `Page.NextPageAsync` and `Page.AutoPagingAsync` accept the same token and do not prefetch pages after cancellation or early exit.

```csharp
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
JsonElement? contact = await client.Contacts.FindAsync(42, cancellation.Token);
```

Local misuse validation happens before I/O and throws `ArgumentException` (also an `OperationCanceledException` if the token is already canceled before the request starts).

## Contacts

```csharp
// List contacts (accepts query params such as page, per_page, order, order_by)
Page contacts = await client.Contacts.ListAsync(new Dictionary<string, object?> { ["per_page"] = 50, ["page"] = 1 });
foreach (JsonElement contact in contacts)
{
    Console.WriteLine(contact.GetProperty("email"));
}

// Find by id, email or user_id
JsonElement? byId = await client.Contacts.FindAsync(42);
JsonElement? byEmail = await client.Contacts.FindByAsync(email: "ada@example.com");
JsonElement? byUserId = await client.Contacts.FindByAsync(userId: "user-123");

// Create or update (upsert) by id, email or user_id
JsonElement? created = await client.Contacts.CreateAsync(new Dictionary<string, object?>
{
    ["email"] = "ada@example.com",
    ["name"] = "Ada Lovelace",
});
JsonElement? updated = await client.Contacts.CreateAsync(new Dictionary<string, object?>
{
    ["id"] = 42,
    ["name"] = "Ada Byron",
});
JsonElement? byUser = await client.Contacts.CreateAsync(new Dictionary<string, object?>
{
    ["user_id"] = "user-123",
    ["email"] = "ada@example.com",
});

// Delete by id, email or user_id.
// Deletes run in the background: FindAsync can still return the contact for a few seconds.
JsonElement? deleted = await client.Contacts.DeleteAsync(42);
JsonElement? deletedByEmail = await client.Contacts.DeleteByAsync(email: "ada@example.com");
JsonElement? deletedByUserId = await client.Contacts.DeleteByAsync(userId: "user-123");

// Batch create and check the import status
JsonElement? batch = await client.Contacts.BatchCreateAsync(new[]
{
    new Dictionary<string, object?> { ["email"] = "ada@example.com" },
    new Dictionary<string, object?> { ["email"] = "grace@example.com" },
});
if (batch is JsonElement batchBody)
{
    JsonElement? batchStatus = await client.Contacts.BatchStatusAsync(batchBody.GetProperty("batch_id").GetString()!);
}
```

`FindByAsync` and `DeleteByAsync` take exactly one of `email:` or `userId:` and throw `ArgumentException` otherwise; a missing, blank, `.` or `..` `id` also throws `ArgumentException`. `CreateAsync` sends `POST /contacts` for both creation and update, matching by `id`, then `user_id`, then `email`; an email-only contact creates a lead while `user_id` creates a user. `BatchCreateAsync` requires the `contacts` argument to be an array (a non-array throws `ArgumentException` before I/O), queues the import and returns the whole body; `BatchStatusAsync` returns the whole body unchanged, including import `errors`, because it has no expected marker.

`Contacts.ListAsync` with `email` or `user_id` falls into the server's single-contact branch and produces an empty page because there is no `contacts` array; use `FindByAsync` instead.

Companies a contact belongs to:

```csharp
// List the companies a contact belongs to
Page contactCompanies = await client.Contacts.CompaniesAsync(42);

// Add a company by id or external_id
JsonElement? addedById = await client.Contacts.AddCompanyAsync(42, new Dictionary<string, object?> { ["id"] = 7 });
JsonElement? addedByExternalId = await client.Contacts.AddCompanyAsync(42, new Dictionary<string, object?> { ["external_id"] = "acme-1" });

// Remove a company from a contact
JsonElement? removedCompany = await client.Contacts.RemoveCompanyAsync(42, 7);
```

## Conversations

```csharp
// List conversations (status, order, order_by, page, per_page,
// updated_since, created_since, starting_after)
Page conversations = await client.Conversations.ListAsync(new Dictionary<string, object?>
{
    ["status"] = "open",
    ["per_page"] = 20,
    ["page"] = 1,
});
Page byUpdated = await client.Conversations.ListAsync(new Dictionary<string, object?>
{
    ["order"] = "asc",
    ["order_by"] = "updated_at",
    ["updated_since"] = 1_700_000_000,
});
Page cursorPage = await client.Conversations.ListAsync(new Dictionary<string, object?> { ["starting_after"] = "opaque-cursor" });

// Find, create and delete
int conversationId = 101;
JsonElement? conversation = await client.Conversations.FindAsync(conversationId);
JsonElement? createdConversation = await client.Conversations.CreateAsync(new Dictionary<string, object?>
{
    ["from"] = new Dictionary<string, object?> { ["email"] = "ada@example.com" },
    ["body"] = "Hello",
});
JsonElement? deletedConversation = await client.Conversations.DeleteAsync(conversationId);

// Close, snooze and reopen a conversation
JsonElement? closed = await client.Conversations.UpdateAsync(conversationId, new Dictionary<string, object?>
{
    ["state"] = "closed",
    ["teammate_id"] = 9,
});
JsonElement? snoozed = await client.Conversations.UpdateAsync(conversationId, new Dictionary<string, object?>
{
    ["state"] = "snoozed",
    ["snooze_until"] = 1_800_000_000,
    ["teammate_id"] = 9,
});
JsonElement? reopened = await client.Conversations.UpdateAsync(conversationId, new Dictionary<string, object?>
{
    ["state"] = "open",
    ["teammate_id"] = 9,
});

// Messages and replies (message_type "reply" or "note")
Page messages = await client.Conversations.MessagesAsync(conversationId, new Dictionary<string, object?> { ["per_page"] = 50 });
Page messagesWithNotes = await client.Conversations.MessagesAsync(conversationId, new Dictionary<string, object?> { ["with_notes"] = true });
JsonElement? reply = await client.Conversations.ReplyAsync(conversationId, new Dictionary<string, object?>
{
    ["message_type"] = "reply",
    ["from"] = new Dictionary<string, object?> { ["type"] = "teammate", ["teammate_id"] = 9 },
    ["body"] = "Hi Ada!",
});
JsonElement? note = await client.Conversations.ReplyAsync(conversationId, new Dictionary<string, object?>
{
    ["message_type"] = "note",
    ["from"] = new Dictionary<string, object?> { ["type"] = "teammate", ["teammate_id"] = 9 },
    ["body"] = "Follow up next week",
});

// Assignment and priority
JsonElement? assigned = await client.Conversations.AssignAsync(conversationId, new Dictionary<string, object?>
{
    ["teammate_id"] = 9,
    ["assignee_id"] = 9,
    ["assignee_type"] = "teammate",
});
JsonElement? unassigned = await client.Conversations.UnassignAsync(conversationId, new Dictionary<string, object?> { ["teammate_id"] = 9 }); // sends assignee_id: null
JsonElement? prioritized = await client.Conversations.PrioritizeAsync(conversationId, new Dictionary<string, object?>
{
    ["teammate_id"] = 9,
    ["priority"] = "priority",
});

// Conversation counts
JsonElement? counts = await client.Conversations.CountsAsync();
JsonElement? teamCounts = await client.Conversations.TeamCountsAsync();
JsonElement? teammateCounts = await client.Conversations.TeammateCountsAsync();

// Tag and untag a message
JsonElement? tagged = await client.Conversations.TagAsync(conversationId, new Dictionary<string, object?>
{
    ["message_id"] = 500,
    ["tags"] = "vip, trial",
});
// Conversation tags are separate from contact tags: take tag_id from the
// conversation's "tags", not from Tags.ListAsync.
JsonElement? untagged = await client.Conversations.UntagAsync(conversationId, new Dictionary<string, object?>
{
    ["message_id"] = 500,
    ["tag_id"] = 12,
});
```

`UnassignAsync` forces `assignee_id` to JSON `null` over any caller value without mutating the caller's dictionary. `UntagAsync` sends a DELETE with a JSON body and `Content-Type: application/json`. Literal wire keys such as `"from"` are preserved; there is no keyword mapping. Forced fields are applied to copies of caller attributes.

### Search

`SearchAsync(filterQuery, query)` sends `POST /conversations/search`. The JSON body always contains `filter_query`; `null` becomes `[]`. List options (`page`, `per_page`, `order`, `order_by`, `status`, `updated_since`, `created_since`, `starting_after`) go in the query string. `NextPageAsync` and `AutoPagingAsync` re-POST the exact original filter body to the link's path and query; they never switch to GET. Foreign link hosts are ignored and resolved to the configured `BaseUrl`, so the token never goes to the link host. POST search is not retried after a 503.

```csharp
var filterQuery = new[]
{
    new Dictionary<string, object?>
    {
        ["criteria"] = new[]
        {
            new Dictionary<string, object?> { ["key"] = "state", ["operator"] = "=", ["value"] = "open" },
        },
    },
};
Page results = await client.Conversations.SearchAsync(filterQuery, new Dictionary<string, object?> { ["per_page"] = 50 });
Page? nextResults = await results.NextPageAsync();
await foreach (JsonElement conversation in results.AutoPagingAsync())
{
    Console.WriteLine(conversation.GetProperty("id"));
}
```

The first argument is `filter_query`; see the API reference for [`filter_query`](https://developers.getgist.com/api/#search-conversations).

## Events

```csharp
// List events; event_type "all" includes built-in events
Page events = await client.Events.ListAsync(new Dictionary<string, object?> { ["event_type"] = "all", ["per_page"] = 50 });

// Track an event
JsonElement? tracked = await client.Events.TrackAsync(new Dictionary<string, object?>
{
    ["event_name"] = "Clicked Signup Button",
    ["email"] = "ada@example.com",
    ["properties"] = new Dictionary<string, object?> { ["plan"] = "pro" },
});
```

`Events.TrackAsync` is API key only.

## Tags

```csharp
// List, create and rename tags
Page tags = await client.Tags.ListAsync(new Dictionary<string, object?> { ["per_page"] = 50 });
JsonElement? tag = await client.Tags.CreateAsync("VIP");
if (tag is JsonElement createdTag)
{
    JsonElement? renamed = await client.Tags.UpdateAsync(createdTag.GetProperty("id").GetInt64(), "VIP customers");
    JsonElement? deletedTag = await client.Tags.DeleteAsync(createdTag.GetProperty("id").GetInt64());
}

// Tag contacts (creates the tag if needed); pass id: to use an existing tag
JsonElement? taggedContact = await client.Tags.TagContactsAsync(
    "VIP",
    new[] { new Dictionary<string, object?> { ["email"] = "ada@example.com" } });
JsonElement? taggedExisting = await client.Tags.TagContactsAsync(
    "VIP",
    new[]
    {
        new Dictionary<string, object?> { ["id"] = 42 },
        new Dictionary<string, object?> { ["user_id"] = "user-123" },
    },
    id: 727);

// Remove a tag from contacts
JsonElement? untaggedContact = await client.Tags.UntagContactsAsync(
    "VIP",
    new[] { new Dictionary<string, object?> { ["email"] = "ada@example.com" } });
JsonElement? untaggedExisting = await client.Tags.UntagContactsAsync(
    "VIP",
    new[] { new Dictionary<string, object?> { ["id"] = 42 } },
    id: 727);
```

`Tags.CreateAsync` and `Tags.UpdateAsync` require a non-blank `name`; `UpdateAsync` sends the positional `id` and `name`. `TagContactsAsync` and `UntagContactsAsync` require a non-blank `name` and a non-empty `contacts` array of maps, and omit an optional `id` when it is `null`. `UntagContactsAsync` forces `untag: true` on string-keyed copies without mutating caller inputs. Tag list metadata is read from `page` when `pages` is absent.

## Subscription types

```csharp
Page subscriptionTypes = await client.SubscriptionTypes.ListAsync();
JsonElement? subscriptionType = await client.SubscriptionTypes.FindAsync(43);

// Subscribe or unsubscribe a contact by email, user_id or contact_id
JsonElement? subscribedByEmail = await client.SubscriptionTypes.SubscribeAsync(43, new Dictionary<string, object?> { ["email"] = "ada@example.com" });
JsonElement? subscribedByUserId = await client.SubscriptionTypes.SubscribeAsync(43, new Dictionary<string, object?> { ["user_id"] = "user-123" });
JsonElement? subscribedByContactId = await client.SubscriptionTypes.SubscribeAsync(43, new Dictionary<string, object?> { ["contact_id"] = 42 });
JsonElement? unsubscribed = await client.SubscriptionTypes.UnsubscribeAsync(43, new Dictionary<string, object?> { ["email"] = "ada@example.com" });
```

`SubscribeAsync` forces `subscribed_status: true` and `UnsubscribeAsync` forces `subscribed_status: false`. Both return the whole contact body from the response; they have no expected marker, so HTTP 200 bodies with `errors` are returned unchanged. These operations and subscription type list/find are API key only and not paginated.

## Segments

```csharp
Page segments = await client.Segments.ListAsync(new Dictionary<string, object?> { ["page"] = 1, ["per_page"] = 20, ["include_count"] = true });
JsonElement? segment = await client.Segments.FindAsync(7, new Dictionary<string, object?> { ["include_count"] = true });
```

## Forms

```csharp
Page forms = await client.Forms.ListAsync(new Dictionary<string, object?> { ["page"] = 1, ["per_page"] = 20 });
JsonElement? form = await client.Forms.FindAsync(42161287);
Page submissions = await client.Forms.SubmissionsAsync(42161287, new Dictionary<string, object?>
{
    ["page"] = 1,
    ["per_page"] = 50,
    ["subscription_state"] = "active",
});
JsonElement? formSubscription = await client.Forms.SubscribeAsync(42161287, new Dictionary<string, object?>
{
    ["fields"] = new Dictionary<string, object?> { ["name"] = "Ada", ["email"] = "ada@example.com" },
});
```

`Forms.FindAsync` sends `form_id` as a query parameter. `Forms.SubscribeAsync` accepts a `fields` object containing at least `email` and returns the flat acknowledgement or redirect object including `confirmation_pending`; it has no expected marker, so HTTP 200 error bodies are returned unchanged. Forms operations are API key only.

## Campaigns

```csharp
Page campaigns = await client.Campaigns.ListAsync(new Dictionary<string, object?> { ["page"] = 1, ["per_page"] = 20 });
JsonElement? campaign = await client.Campaigns.FindAsync(39);
JsonElement? campaignSubscribed = await client.Campaigns.SubscribeAsync(39, new Dictionary<string, object?> { ["email"] = "ada@example.com" });
JsonElement? campaignSubscribedByUserId = await client.Campaigns.SubscribeAsync(39, new Dictionary<string, object?> { ["user_id"] = "user-123" });
JsonElement? campaignUnsubscribed = await client.Campaigns.UnsubscribeAsync(3, new Dictionary<string, object?> { ["email"] = "jane@example.com" });
```

`SubscribeAsync` forces the positional `id`; `UnsubscribeAsync` forces `id` and `unsubscribed: true`. Both return the whole response body including the `campaign` wrapper and have no expected marker. Campaigns are API key only.

## Teams

```csharp
Page teams = await client.Teams.ListAsync();
JsonElement? team = await client.Teams.FindAsync(814865);
```

Teams are not paginated: the page object has empty `Pages` and `HasNextPage` is false.

## Teammates

```csharp
Page teammates = await client.Teammates.ListAsync();
JsonElement? teammate = await client.Teammates.FindAsync(9539);
JsonElement? teammateByEmail = await client.Teammates.FindByAsync("agent@example.com");
```

Until the API is fixed:

- When no active teammate matches, `Teammates.FindAsync` and `Teammates.FindByAsync` raise `ServerException` (the API answers HTTP 500 instead of 404). Teams and teammates are not paginated.

## Companies

```csharp
// List companies (external_id and domain aren't filters: use FindByAsync)
Page companies = await client.Companies.ListAsync(new Dictionary<string, object?> { ["page"] = 1, ["per_page"] = 20 });

// Find by id, external_id or domain
JsonElement? company = await client.Companies.FindAsync(7);
JsonElement? companyByExternalId = await client.Companies.FindByAsync(externalId: "acme-1");
JsonElement? companyByDomain = await client.Companies.FindByAsync(domain: "acme.com");

// Create or update: matches an existing company by external_id, then domain
JsonElement? createdCompany = await client.Companies.CreateAsync(new Dictionary<string, object?>
{
    ["external_id"] = "acme-1",
    ["name"] = "Acme",
    ["domain"] = "acme.com",
});

// Update and delete
JsonElement? updatedCompany = await client.Companies.UpdateAsync(7, new Dictionary<string, object?> { ["name"] = "Acme Inc" });
JsonElement? deletedCompany = await client.Companies.DeleteAsync(7);

// List a company's contacts
Page companyContacts = await client.Companies.ContactsAsync(7);

// Company properties (custom fields)
Page companyProperties = await client.CompanyProperties.ListAsync();
JsonElement? companyProperty = await client.CompanyProperties.CreateAsync(new Dictionary<string, object?>
{
    ["name"] = "Monthly Spend",
    ["data_type"] = "number",
    ["description"] = "MRR in USD",
});
```

`Companies.ListAsync` rejects `external_id` and `domain` locally with `ArgumentException` pointing to `Companies.FindByAsync`; `Companies.FindByAsync` requires exactly one non-blank `externalId` or `domain`. `Companies.CreateAsync` upserts by `external_id` then normalized domain and returns the unwrapped company; conflicting identifiers raise plain `ApiException` with status 409. `Companies.DeleteAsync` returns the pre-delete company. Company operations are API key only.

## Notes

```csharp
// Notes on a contact
Page contactNotes = await client.ContactNotes.ListAsync(42);

// Create a note; author_id is a teammate id
JsonElement? note = await client.ContactNotes.CreateAsync(42, new Dictionary<string, object?>
{
    ["content"] = "Called about renewal",
    ["author_id"] = 9,
});

// Find, update and delete a note
JsonElement? foundNote = await client.ContactNotes.FindAsync(42, 5);
JsonElement? updatedNote = await client.ContactNotes.UpdateAsync(42, 5, new Dictionary<string, object?> { ["content"] = "Updated note" });
JsonElement? deletedNote = await client.ContactNotes.DeleteAsync(42, 5);
```

`client.CompanyNotes` takes a company id the same way:

```csharp
Page companyNotes = await client.CompanyNotes.ListAsync(7);
JsonElement? companyNote = await client.CompanyNotes.CreateAsync(7, new Dictionary<string, object?>
{
    ["content"] = "Renewal is next month",
    ["author_id"] = 9,
});
```

Parent IDs are positional and parent-first; errors name the parent (`contact_id` or `company_id`). Notes are API key only.

## Pipelines and stages

```csharp
// Pipelines
Page pipelines = await client.Pipelines.ListAsync();
JsonElement? pipeline = await client.Pipelines.FindAsync(3);
JsonElement? createdPipeline = await client.Pipelines.CreateAsync(new Dictionary<string, object?>
{
    ["name"] = "Sales",
    ["stages"] = new[]
    {
        new Dictionary<string, object?> { ["name"] = "Lead", ["probability"] = 10 },
        new Dictionary<string, object?> { ["name"] = "Won", ["probability"] = 100 },
    },
});
JsonElement? updatedPipeline = await client.Pipelines.UpdateAsync(3, new Dictionary<string, object?> { ["name"] = "Sales" });
// Deleting a pipeline that still has deals raises ApiException with status 409.
JsonElement? deletedPipeline = await client.Pipelines.DeleteAsync(3);

// Stages belong to a pipeline
Page stages = await client.Stages.ListAsync(3);
JsonElement? stage = await client.Stages.FindAsync(3, 11);
JsonElement? createdStage = await client.Stages.CreateAsync(3, new Dictionary<string, object?>
{
    ["name"] = "Demo",
    ["probability"] = 50,
});
JsonElement? updatedStage = await client.Stages.UpdateAsync(3, 11, new Dictionary<string, object?> { ["name"] = "Demo booked" });
JsonElement? deletedStage = await client.Stages.DeleteAsync(3, 11);
```

Pipelines and stages are not paginated; list pages have empty metadata. A pipeline with deals raises `ApiException` status 409 with code `not_empty`; deleting the default pipeline or changing won/lost stage probability or position raises `UnprocessableEntityException`. These operations are API key only.

## Deals

```csharp
// List deals (external_id isn't a filter: use FindByAsync)
Page deals = await client.Deals.ListAsync(new Dictionary<string, object?> { ["pipeline_id"] = 3, ["status"] = "open" });

// Find by id or external_id
JsonElement? deal = await client.Deals.FindAsync(21);
JsonElement? dealByExternalId = await client.Deals.FindByAsync(externalId: "crm-21");

// Create or update: matches an existing deal by external_id
JsonElement? createdDeal = await client.Deals.CreateAsync(new Dictionary<string, object?>
{
    ["external_id"] = "crm-21",
    ["name"] = "Acme renewal",
    ["stage_id"] = 11,
    ["amount"] = 4990,
});

// Update and delete
JsonElement? updatedDeal = await client.Deals.UpdateAsync(21, new Dictionary<string, object?> { ["amount"] = 5000 });
JsonElement? deletedDeal = await client.Deals.DeleteAsync(21);
```

`Deals.ListAsync` rejects `external_id` locally with `ArgumentException` pointing to `Deals.FindByAsync`; `Deals.FindByAsync` requires a non-blank `externalId`. A new deal requires `name` and `stage_id`; `amount` defaults to `0`. Updating `contact_ids` replaces the deal's linked contacts, and `custom_properties` merges with `null` deleting keys. Deals are API key only.

## Articles and collections

```csharp
// IDs are the slug_id from the API responses
Page published = await client.Articles.ListAsync(new Dictionary<string, object?> { ["status"] = "published" });
JsonElement? article = await client.Articles.FindAsync("how-to-reset");
Page articleSearch = await client.Articles.SearchAsync(new Dictionary<string, object?> { ["search_text"] = "refund" });
JsonElement? settings = await client.Articles.SettingsAsync();

// Create, update and delete articles; parent_id is the collection's id
JsonElement? createdArticle = await client.Articles.CreateAsync(new Dictionary<string, object?>
{
    ["parent_id"] = 2,
    ["translations"] = new Dictionary<string, object?>
    {
        ["en"] = new Dictionary<string, object?>
        {
            ["title"] = "Refunds",
            ["description"] = "How refunds work",
            ["html_text"] = "<p>…</p>",
            ["status"] = "draft",
            ["author_id"] = 9,
        },
    },
});
JsonElement? updatedArticle = await client.Articles.UpdateAsync("how-to-reset", new Dictionary<string, object?>
{
    ["translations"] = new Dictionary<string, object?>
    {
        ["en"] = new Dictionary<string, object?>
        {
            ["title"] = "Refund policy",
            ["html_text"] = "<p>…</p>",
            ["status"] = "published",
            ["author_id"] = 9,
        },
    },
});
JsonElement? deletedArticle = await client.Articles.DeleteAsync("how-to-reset"); // removes every translation; => {"message": ...}

// Collections
Page collections = await client.Collections.ListAsync();
JsonElement? collection = await client.Collections.FindAsync("getting-started");
JsonElement? createdCollection = await client.Collections.CreateAsync(new Dictionary<string, object?>
{
    ["translations"] = new Dictionary<string, object?>
    {
        ["en"] = new Dictionary<string, object?> { ["name"] = "Billing" },
    },
    ["parent_collection_id"] = "getting-started",
});
// Collections.UpdateAsync currently returns HTTP 500 from the API (fixed server-side separately).
JsonElement? updatedCollection = await client.Collections.UpdateAsync("getting-started", new Dictionary<string, object?>
{
    ["translations"] = new Dictionary<string, object?>
    {
        ["en"] = new Dictionary<string, object?> { ["name"] = "Getting started" },
    },
});
JsonElement? deletedCollection = await client.Collections.DeleteAsync("getting-started"); // => {"message": ...}

// Collection contents (read language, page and per_page)
Page collectionContents = await client.Collections.ContentsAsync("42", new Dictionary<string, object?>
{
    ["language"] = "en",
    ["page"] = 1,
    ["per_page"] = 50,
});
JsonElement? orderedContents = await client.Collections.UpdateContentsAsync("42", new Dictionary<string, object?>
{
    ["order"] = new[] { "article_7", "collection_8" },
});
JsonElement? movedContents = await client.Collections.UpdateContentsAsync("42", new Dictionary<string, object?>
{
    ["move"] = new object?[]
    {
        "article_7",
        new Dictionary<string, object?> { ["type"] = "collection", ["id"] = 8 },
    },
    ["position"] = 1,
});
JsonElement? removedContents = await client.Collections.UpdateContentsAsync("42", new Dictionary<string, object?>
{
    ["remove"] = new[] { "collection_8" },
});

// Help Center home contents
Page homeContents = await client.HelpCenter.ContentsAsync(new Dictionary<string, object?> { ["language"] = "en" });
JsonElement? homeOrdered = await client.HelpCenter.UpdateContentsAsync(new Dictionary<string, object?>
{
    ["order"] = new[] { "collection_42", "collection_57" },
});
JsonElement? homeRemoved = await client.HelpCenter.UpdateContentsAsync(new Dictionary<string, object?>
{
    ["remove"] = new[] { "collection_57" },
});
```

Until the API is fixed:

- The page links of `Articles.SearchAsync` drop `search_text` and other unlisted filters, so `NextPageAsync` and `AutoPagingAsync` return unfiltered results. Work around it by passing `["page"]` explicitly on each `Articles.SearchAsync` call with the original `["search_text"]`.
- `Collections.UpdateAsync` currently returns HTTP 500 from the API (tracked in external-api issue #97); skip it in live runs until the API is fixed.

Article and collection IDs are `slug_id` strings; `parent_id` and `secondary_ids` on articles and `parent_collection_id` on collections are collection IDs. Article translations require `title`, `html_text`, `author_id` and default to `status` `"draft"`; collection translations are locale maps with `name`, `description` and `icon`. `Articles.SearchAsync` uses `GET /articles/search`, filters with `language` (not `locale`), and returns only published articles. Deleting articles or collections returns the whole `{"message": ...}` body. Create/update validation failures sometimes arrive as HTTP 200 with `errors` and raise `UnprocessableEntityException` retaining status 200. Content resources are API key only.

`Collections.ContentsAsync` and `HelpCenter.ContentsAsync` return an `items` page with `page` metadata and forward `language`, `page` and `per_page`; following page links preserves `language`. `Collections.UpdateContentsAsync` and `HelpCenter.UpdateContentsAsync` send only a JSON object with exactly one of `order`, `move` or `remove` and an optional positive `position` with `move`; entries are `article_N`/`collection_N` strings or `{type, id}` objects sent unchanged. Home and `remove` accept collections only, and invalid combinations (such as `position` without `move`, mixed actions, or articles on home) surface the API's flat 422 message as `UnprocessableEntityException`. Both update methods return the whole `{"success": ...}` body after requiring the `success` marker. Collection contents validate `collectionId` locally as a nonblank string other than `.` or `..`, or an integer; null, blank, `.`, `..` and other types raise `ArgumentException` before I/O, and the API validates that the collection slug ID is numeric. Read-only keys can read contents but updates raise `PermissionException` (403), and lost update responses are never retried.

### Article redirects

```csharp
// List redirects (locale, q, page, per_page up to 100)
Page redirects = await client.ArticleRedirects.ListAsync(new Dictionary<string, object?>
{
    ["locale"] = "en",
    ["q"] = "100% old",
    ["page"] = 1,
    ["per_page"] = 25,
});
if (redirects.HasNextPage)
{
    Page? nextRedirects = await redirects.NextPageAsync();
}

// Find a rule by id
JsonElement? redirect = await client.ArticleRedirects.FindAsync(8);

// Create an article redirect (target_type: article, collection or help_center)
JsonElement? createdRedirect = await client.ArticleRedirects.CreateAsync(new Dictionary<string, object?>
{
    ["from_url"] = "/article/42-old.md?ref=email",
    ["locale"] = "en",
    ["target_type"] = "article",
    ["target_id"] = 71,
    ["anchor"] = "#tags",
});

// Update only the destination; source fields are rejected by the API
JsonElement? updatedRedirect = await client.ArticleRedirects.UpdateAsync(8, new Dictionary<string, object?>
{
    ["target_type"] = "collection",
    ["target_id"] = 99,
});

// Delete returns the whole {"id":8,"deleted":true} result
JsonElement? deletedRedirect = await client.ArticleRedirects.DeleteAsync(8);
```

`ArticleRedirects` operations require a workspace API key (OAuth tokens get 401). Read-only keys can list and find; writes raise `PermissionException` (403). `ListAsync` forwards `locale`, literal `q`, `page` and `per_page` and follows server page links unchanged. `CreateAsync` forwards `from_url`, `locale`, `target_type`, `target_id` and optional `anchor`; `UpdateAsync` replaces the destination and an omitted `anchor` clears it, while source edits return 422 `UnprocessableEntityException`. `FindAsync`, `UpdateAsync` and `DeleteAsync` reject invalid IDs before I/O. DELETE is bodyless and returns the whole body after requiring the `deleted` marker, so an HTTP 200 errors body raises `UnprocessableEntityException`. Lost write responses are never retried automatically.

## Tickets

```csharp
// Ticket types are a single page; archived=true selects archived types only
Page ticketTypes = await client.TicketTypes.ListAsync();
Page archivedTicketTypes = await client.TicketTypes.ListAsync(
    new Dictionary<string, object?> { ["archived"] = true });
JsonElement? ticketType = await client.TicketTypes.FindAsync(7);
JsonElement? archivedTicketType = await client.TicketTypes.FindAsync(
    7,
    new Dictionary<string, object?> { ["archived"] = true });

// Ticket states include archived states and have no next page
Page ticketStates = await client.TicketStates.ListAsync();

// Tickets are paginated; filter by kind and page or cursor
Page tickets = await client.Tickets.ListAsync(new Dictionary<string, object?>
{
    ["kind"] = "internal",
    ["page"] = 1,
    ["per_page"] = 50,
    ["order_by"] = "updated_at",
    ["order"] = "desc",
});
Page cursorTickets = await client.Tickets.ListAsync(new Dictionary<string, object?>
{
    ["kind"] = "internal",
    ["order_by"] = "updated_at",
    ["order"] = "asc",
    ["starting_after"] = "WyJ1cGRhdGVkX2F0IiwiYXNjIiwxNzM1MDAwMDAwMDAwMDAwLDdd.1735000001000000",
});
JsonElement? ticket = await client.Tickets.FindAsync(7);

// Search tickets with nested filter_query criteria and paging, sort and time filters
Page searchedTickets = await client.Tickets.SearchAsync(
    new object[]
    {
        new Dictionary<string, object?>
        {
            ["criteria"] = new object[]
            {
                new Dictionary<string, object?> { ["key"] = "kind", ["operator"] = "=", ["value"] = "internal" },
                new Dictionary<string, object?> { ["key"] = "title", ["operator"] = "~", ["value"] = "refund" },
            },
        },
    },
    new Dictionary<string, object?>
    {
        ["per_page"] = 25,
        ["order_by"] = "created_at",
        ["order"] = "asc",
        ["created_since"] = 1_735_000_000,
        ["updated_since"] = 1_735_000_100,
    });
foreach (JsonElement searchedTicket in searchedTickets)
{
    Console.WriteLine(searchedTicket.GetProperty("id"));
}
Page? nextSearchedTickets = await searchedTickets.NextPageAsync();

// Create a customer ticket with contact, message, actor and custom fields
JsonElement? createdTicket = await client.Tickets.CreateAsync(new Dictionary<string, object?>
{
    ["ticket_type_id"] = 9,
    ["ticket_state_id"] = 3,
    ["company_id"] = 12,
    ["title"] = "Refund",
    ["description"] = "Charged twice",
    ["fields"] = new Dictionary<string, object?> { ["14"] = "Size", ["15"] = true },
    ["skip_notifications"] = false,
    ["contact"] = new Dictionary<string, object?> { ["email"] = "ada@example.com" },
    ["message"] = new Dictionary<string, object?>
    {
        ["body"] = "I was charged twice",
        ["from"] = new Dictionary<string, object?> { ["type"] = "contact" },
    },
    ["teammate_id"] = 5,
});

// Create an internal ticket; omit team_assigned_id to inherit the type default,
// or set it explicitly to null to keep no team
JsonElement? internalTicket = await client.Tickets.CreateAsync(new Dictionary<string, object?>
{
    ["ticket_type_id"] = 10,
    ["title"] = "Stock",
    ["contact"] = new Dictionary<string, object?> { ["id"] = 42 },
    ["conversation_id"] = 77,
    ["team_assigned_id"] = null,
    ["teammate_assigned_id"] = 5,
    ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
});

// Convert a conversation to a ticket; a duplicate conversion raises ApiException
// with status 409 and the existing ticket in Body
JsonElement? convertedTicket = await client.Conversations.ConvertToTicketAsync(
    42,
    new Dictionary<string, object?>
    {
        ["ticket_type_id"] = 9,
        ["title"] = "Charged twice",
        ["skip_notifications"] = false,
        ["teammate_id"] = 5,
    });

// Update ticket fields; false skip_notifications and nested custom fields are
// preserved, and explicit null clears nullable values such as description
JsonElement? updatedTicket = await client.Tickets.UpdateAsync(7, new Dictionary<string, object?>
{
    ["title"] = "Recount",
    ["description"] = null,
    ["fields"] = new Dictionary<string, object?> { ["14"] = "Billing", ["15"] = null, ["16"] = 3, ["17"] = false },
    ["skip_notifications"] = false,
    ["from"] = new Dictionary<string, object?> { ["type"] = "teammate", ["teammate_id"] = 5 },
});

// List private notes on an internal ticket; paging and cursor filters are forwarded
Page ticketMessages = await client.Tickets.MessagesAsync(7, new Dictionary<string, object?>
{
    ["page"] = 2,
    ["per_page"] = 50,
    ["order_by"] = "created_at",
    ["order"] = "desc",
});
Page? nextTicketMessages = await ticketMessages.NextPageAsync();

// Add a private note with a teammate or bot actor; message_type must stay a note
JsonElement? addedNote = await client.Tickets.AddNoteAsync(7, new Dictionary<string, object?>
{
    ["teammate_id"] = 5,
    ["body"] = "Stock checked",
    ["message_type"] = "note",
});

// Assign a teammate, assign a team, or clear both with an explicit null assignee_id
JsonElement? assignedTicket = await client.Tickets.AssignAsync(7, new Dictionary<string, object?>
{
    ["assignee_id"] = 5,
    ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
});
JsonElement? teamTicket = await client.Tickets.AssignAsync(7, new Dictionary<string, object?>
{
    ["assignee_id"] = 9,
    ["assignee_type"] = "team",
});
JsonElement? unassignedTicket = await client.Tickets.AssignAsync(7, new Dictionary<string, object?>
{
    ["assignee_id"] = null,
});

// Close a ticket or snooze it until an explicit Unix timestamp
JsonElement? closedTicket = await client.Tickets.ChangeStatusAsync(7, new Dictionary<string, object?>
{
    ["state"] = "closed",
    ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
});
JsonElement? snoozedTicket = await client.Tickets.ChangeStatusAsync(7, new Dictionary<string, object?>
{
    ["state"] = "snoozed",
    ["snooze_until"] = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(),
    ["email"] = "ada@example.com",
});

// Link an internal ticket to a conversation with conversation_id in the JSON body
JsonElement? linkedTicket = await client.Tickets.LinkAsync(7, new Dictionary<string, object?>
{
    ["conversation_id"] = 42,
    ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
});

// Share a different, already linked internal ticket; omit attributes to send {}
JsonElement? sharedTicket = await client.Tickets.ShareAsync(8, new Dictionary<string, object?>
{
    ["teammate_id"] = 5,
});

// Unlink a conversation with conversation_id in the DELETE JSON body, never the query string
JsonElement? unlinkedTicket = await client.Tickets.UnlinkAsync(7, new Dictionary<string, object?>
{
    ["conversation_id"] = 42,
    ["teammate_id"] = 5,
});

// Delete another internal ticket; the deleted record returns on HTTP 200.
// Omit attributes to send no body or Content-Type, or pass actor attributes as JSON.
JsonElement? deletedTicket = await client.Tickets.DeleteAsync(9);
JsonElement? deletedWithActor = await client.Tickets.DeleteAsync(10, new Dictionary<string, object?>
{
    ["from"] = new Dictionary<string, object?> { ["type"] = "bot" },
});
```

These read operations require the `read_tickets` OAuth scope or an API key (full or read-only). `TicketTypes.ListAsync` and `TicketStates.ListAsync` return single-page `Page` results with empty `Pages` and no next link; `TicketTypes.ListAsync` and `TicketTypes.FindAsync` accept `archived` in the query map (`true` selects archived types only, omitted selects active types, and an archived type raises `NotFoundException` on find). `TicketStates.ListAsync` includes archived states. `TicketTypes.FindAsync` and `Tickets.FindAsync` validate IDs locally before I/O and unwrap the `ticket_type`/`ticket` envelope. `Tickets.ListAsync` forwards `kind`, `page`, `per_page`, `sort`/`order_by`, `order` and `starting_after` without local business validation, treats `{"tickets":{}}` as an empty `Page`, and follows server `pages.next` links unchanged. Ascending `updated_at` cursors carry an opaque `.bound` microseconds suffix that `NextPageAsync` and `AutoPagingAsync` preserve verbatim through filters to the empty final page.

`Tickets.SearchAsync(filterQuery, query)` sends `POST /tickets/search`. The JSON body always contains `filter_query`; `null` becomes `[]`, and caller dictionaries and arrays are never mutated. Paging and time options (`page`, `per_page` up to 150, `order`, `order_by`/`sort`, `starting_after`, `created_since`, `updated_since` as Unix seconds) go in the query string, and invalid values are forwarded to the server without local business validation. `NextPageAsync` and `AutoPagingAsync` re-POST the exact original serialized filter body snapshot to each server `pages.next` link (including query filters and the opaque `.bound` cursor suffix), even after callers mutate nested filter inputs; they never switch to GET, do not prefetch, stop when `pages.next` repeats, and end iteration on an empty `{"tickets":{}}` object. POST search is not retried after a 503. Search is permitted for OAuth tokens with `read_tickets`, full API keys, and read-only API keys because `POST /tickets/search` is allowlisted. An unavailable ticket workspace or a foreign, missing or malformed ticket/ticket type returns `NotFoundException` (404); invalid `filter_query` or pagination returns `BadRequestException` (400), missing credentials return `AuthenticationException` (401), insufficient permission returns `PermissionException` (403), and HTTP 200 error bodies raise `UnprocessableEntityException` retaining status 200.

`Tickets.CreateAsync(attributes)` sends `POST /tickets` and unwraps the `ticket` envelope returned with HTTP 201. Customer creation accepts `ticket_type_id`, `title`, `contact` (exactly one of `id`, `user_id` or `email`) and a `message` with `body` and a contact or teammate `from`; internal creation instead accepts `conversation_id`, `team_assigned_id` and `teammate_assigned_id`, where omitting `team_assigned_id` inherits the type default and explicit `null` keeps no team. Both accept actor fields (`teammate_id`, `email` or a bot/teammate `from`) and the shared write fields including custom `fields` and `skip_notifications`. `Conversations.ConvertToTicketAsync(conversationId, attributes)` validates `conversationId` locally before I/O, sends `POST /conversations/{conversationId}/convert` and unwraps the HTTP 201 `ticket`. A duplicate conversion returns HTTP 409 as plain `ApiException` whose `Body` retains the existing `ticket`; the SDK never converts again automatically. `Tickets.UpdateAsync(id, attributes)` validates `id` locally, sends `PATCH /tickets/{id}` and unwraps the HTTP 200 `ticket`. Attributes are copied and passed through without new client business validation; nested custom fields, explicit `null` versus omitted keys and `skip_notifications: false` are preserved, and caller dictionaries are not mutated. Update accepts `ticket_type_id` and shared fields and leaves rejection of `contact`, `message`, `conversation_id`, `team_assigned_id` and `teammate_assigned_id` to the API's 422 response. Ticket writes require OAuth `write_tickets` (customer `CreateAsync` and `ConvertToTicketAsync` also require `write_conversations`) or a full API key; read-only keys fail with `PermissionException` (403), unavailable workspaces with `NotFoundException` (404) and validation errors with `UnprocessableEntityException` (422). Writes are never retried after an uncertain delivery, read timeout, reset or 5xx, and cancellation is propagated without retry.

`Tickets.MessagesAsync(ticketId, query)` validates `ticketId` locally, sends `GET /tickets/{ticketId}/messages` and returns a `messages` page with `pages` metadata; it forwards paging, sort and cursor filters (`page`, `per_page`, `order_by`/`sort`, `order`, `starting_after`) without local business validation and follows server `pages.next` links verbatim, preserving opaque `.bound` suffixes. `Tickets.AddNoteAsync(ticketId, attributes)` sends `POST /tickets/{ticketId}/messages` and unwraps the `message` envelope; the actor may be `teammate_id`, `email` or a bot/teammate `from`, and `message_type` stays caller-supplied so the API rejects a public `reply` with 422 `internal_ticket_notes_only` and the note never becomes a customer conversation message. `Tickets.AssignAsync(ticketId, attributes)` sends `PATCH /tickets/{ticketId}/assign` and unwraps the `ticket`, including team assignment via `assignee_type: "team"` and explicit `assignee_id: null` to clear both assignments. `Tickets.ChangeStatusAsync(ticketId, attributes)` sends `PATCH /tickets/{ticketId}/status` and unwraps the `ticket`, preserving `snooze_until` for snoozed states. All four validate `ticketId` locally before I/O, copy attributes without mutating caller dictionaries, and treat internal tickets only: a customer ticket returns HTTP 422 `use_conversation` as `UnprocessableEntityException` without any conversation request. `MessagesAsync` requires `read_tickets` or an API key (full or read-only); `AddNoteAsync`, `AssignAsync` and `ChangeStatusAsync` require `write_tickets` or a full API key and fail 403 for read-only keys. Unavailable workspaces and missing, foreign or deleted tickets return `NotFoundException` (404), invalid input returns `UnprocessableEntityException` (422), and missing credentials return `AuthenticationException` (401). GET messages retry transient 502/503/504 and post-connect read failures, all four retry 429 and pre-connection failures, and writes are never retried after an uncertain delivery, read timeout, reset or 5xx; cancellation is propagated without retry.

`Tickets.LinkAsync(ticketId, attributes)` sends `POST /tickets/{ticketId}/link` and unwraps the HTTP 200 `ticket`; `attributes` carries `conversation_id` in the JSON body plus optional actor fields (`teammate_id`, `email` or a bot/teammate `from`), and the API rejects a conversation with a different contact with 422 `other_contact`. `Tickets.UnlinkAsync(ticketId, attributes)` sends `DELETE /tickets/{ticketId}/link` with `conversation_id` and optional actor fields in the JSON body and an `application/json` Content-Type, never in the query string; unlink returns the ticket with `linked_conversation_id` cleared, and a shared ticket returns 422 `shared`. `Tickets.ShareAsync(ticketId, attributes)` sends `POST /tickets/{ticketId}/share`, sending `{}` when attributes are omitted, and unwraps the `ticket` with `shared: true`; an already shared ticket returns 422 `already_shared`, and sharing requires a paid plan (403 `plan_required`). `Tickets.DeleteAsync(id, attributes)` sends `DELETE /tickets/{id}` and unwraps the HTTP 200 `ticket` containing the deleted record. When attributes are omitted or empty, the DELETE has no body and no Content-Type; passing actor attributes sends them as JSON. All four validate `ticketId`/`id` locally before I/O, copy attributes without mutating caller dictionaries, and perform no additional client business validation. They act on internal tickets only: a customer ticket returns 422 `use_conversation` as `UnprocessableEntityException`, unavailable or missing tickets return `NotFoundException` (404), invalid input returns `BadRequestException` (400) or `UnprocessableEntityException` (422), missing credentials return `AuthenticationException` (401), and read-only keys or missing `write_tickets` scope return `PermissionException` (403). OAuth tokens need `write_tickets`; full API keys work and read-only keys fail. All four retry 429 and pre-connection failures, and are never retried after an uncertain delivery, read timeout, reset or 5xx; cancellation is propagated without retry.

## Ideas

```csharp
// List ideas with q and status filters; page links keep the filters
Page ideas = await client.Ideas.ListAsync(new Dictionary<string, object?>
{
    ["q"] = "export report",
    ["status"] = "open",
    ["page"] = 1,
    ["per_page"] = 20,
});
foreach (JsonElement idea in ideas)
{
    Console.WriteLine(idea.GetProperty("title"));
}
Page? nextIdeas = await ideas.NextPageAsync();

// Find one idea by its idea ID (42); linked posts use separate post IDs
JsonElement? foundIdea = await client.Ideas.FindAsync(42);

// Create with flat title and optional description
JsonElement? createdIdea = await client.Ideas.CreateAsync(new Dictionary<string, object?>
{
    ["title"] = "Export reports as CSV",
    ["description"] = "Download the filtered report.",
});

// Update title or description; an explicit null clears the description,
// while an omitted key preserves the existing description.
JsonElement? clearedIdea = await client.Ideas.UpdateAsync(42, new Dictionary<string, object?>
{
    ["description"] = null,
});
JsonElement? retitledIdea = await client.Ideas.UpdateAsync(42, new Dictionary<string, object?>
{
    ["title"] = "Export filtered reports as CSV",
});

// Preview a status change. This makes one POST and does not write anything.
JsonElement? preview = await client.Ideas.StatusPreviewAsync(42, new Dictionary<string, object?>
{
    ["status"] = "in_progress",
    ["update_both"] = false,
});
// Show the proposed changes without printing the review token.
foreach (JsonProperty field in preview!.Value.EnumerateObject())
{
    if (field.Name != "review")
    {
        Console.WriteLine($"{field.Name} = {field.Value}");
    }
}
Console.Write("Apply this status change? [y/N] ");
if (!string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
{
    return;
}

string review = preview.Value.GetProperty("review").GetString()!;
try
{
    JsonElement? changedIdea = await client.Ideas.ChangeStatusAsync(42, new Dictionary<string, object?>
    {
        ["status"] = "in_progress",
        ["update_both"] = false,
        ["review"] = review,
    });
    Console.WriteLine(changedIdea?.GetProperty("status"));
}
catch (ApiException error) when (error.Status == 409)
{
    Console.WriteLine($"Review no longer valid ({error.Code}); preview and ask again.");
}
```

`Ideas.ListAsync` sends `GET /ideas` with optional `q`, `status`, `page` and `per_page` (default 50, maximum 60) filters and returns an `ideas` page with `total_count` and `pages`; `NextPageAsync` and `AutoPagingAsync` follow server links unchanged, retaining the filters, and end at a blank page. `Ideas.FindAsync(id)` sends `GET /ideas/{id}` and unwraps the `idea` envelope. `Ideas.CreateAsync(attributes)` sends flat `title` and optional `description` JSON to `POST /ideas` and unwraps the `idea`; `Ideas.UpdateAsync(id, attributes)` patches flat `title` and/or `description` at `PATCH /ideas/{id}` and unwraps the `idea`. Explicit `null` clears a description; an omitted description preserves it, and no `version` or status fields are injected. `Ideas.StatusPreviewAsync(id, attributes)` sends `status` and optional `update_both` (including explicit `false`) to `POST /ideas/{id}/status_preview`, unwraps the `preview` with `review`, `can_update_both`, `next_idea` and linked post details, and performs no write. `Ideas.ChangeStatusAsync(id, attributes)` posts `status`, optional `update_both` and the caller-supplied `review` from an approved preview to `POST /ideas/{id}/change_status` and unwraps the updated `idea`. The SDK never previews automatically, approves a change, refreshes or resubmits a stale review after a 409 conflict, or applies the linked post version. All four id methods validate `id` locally before I/O, and attribute dictionaries are copied without mutation. `ListAsync` and `FindAsync` accept OAuth `read_ideas`, full keys and read-only keys; `CreateAsync` and `UpdateAsync` need OAuth `write_ideas` or a full key; `StatusPreviewAsync` and `ChangeStatusAsync` need OAuth `publish_feedback` or a full key. Read-only keys fail writes with `PermissionException` (403); hidden or unavailable workspaces and foreign ideas return `NotFoundException` (404), invalid input returns `UnprocessableEntityException` (422), and stale or mismatched reviews return plain `ApiException` with status 409. `ListAsync` retries transient GET failures; all writes retry 429 and pre-connection failures, and are never retried after an uncertain delivery, read timeout, reset, 5xx or 409; cancellation is propagated without retry.

### Idea issues

```csharp
// List linked issues and the provider/destination metadata for an idea.
JsonElement? issueLinks = await client.IdeaIssues.ListAsync(42);

// Search one configured external provider; read-only keys can make this POST.
JsonElement? foundIssues = await client.IdeaIssues.SearchAsync(42, new Dictionary<string, object?>
{
    ["provider"] = "app-27",
    ["query"] = "Export report",
});

// The create calls below are alternatives, not a sequence. Pass only the
// inputs the caller has approved; list results may supply destinations and
// revisions, and request_id is always caller-owned.

// Alternative: link an existing Linear issue (provider defaults to linear).
JsonElement? linkedLinear = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
{
    ["identifier"] = "ENG-7",
});

// Alternative: link an existing GitHub issue; github_revision is optional.
JsonElement? linkedGitHub = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
{
    ["provider"] = "github",
    ["identifier"] = "#8",
    ["github_revision"] = "gh-r1",
});

// Alternatives: Jira and external (app-N) links require explicit caller confirmation and the current revision.
JsonElement? linkedJira = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
{
    ["provider"] = "jira",
    ["identifier"] = "ENG-7",
    ["jira_revision"] = "jira-r1",
    ["confirm"] = true,
});
JsonElement? linkedExternal = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
{
    ["provider"] = "app-27",
    ["provider_revision"] = "r1",
    ["identifier"] = "stable-id",
    ["confirm"] = true,
});

// Alternative: create a new Linear issue with an explicit request ID and confirmation.
JsonElement? createdLinear = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
{
    ["title"] = "Export reports",
    ["request_id"] = "create-1",
    ["confirm"] = true,
    ["destination"] = "linear-destination-v1",
    ["projects_developer_app_id"] = 9,
});

// Alternative: create a GitHub issue using the returned github_destination strings.
if (issueLinks is JsonElement links &&
    links.TryGetProperty("github_destination", out var githubDestination) &&
    githubDestination.ValueKind == JsonValueKind.Object &&
    githubDestination.TryGetProperty("repository", out var repository) &&
    githubDestination.TryGetProperty("repository_id", out var repositoryId) &&
    githubDestination.TryGetProperty("visibility", out var visibility) &&
    repository.ValueKind == JsonValueKind.String &&
    repositoryId.ValueKind == JsonValueKind.String &&
    visibility.ValueKind == JsonValueKind.String)
{
    JsonElement? createdGitHub = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
    {
        ["provider"] = "github",
        ["title"] = "Export reports",
        ["request_id"] = "gh-1",
        ["confirm"] = true,
        ["repository"] = repository.GetString(),
        ["repository_id"] = repositoryId.GetString(),
        ["visibility"] = visibility.GetString(),
    });
}

// Alternative: create a Jira issue with scalar string/number fields.
JsonElement? createdJira = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
{
    ["provider"] = "jira",
    ["title"] = "Export reports",
    ["request_id"] = "jira-1",
    ["confirm"] = true,
    ["jira_revision"] = "jira-r1",
    ["fields"] = new Dictionary<string, object?> { ["priority"] = "3", ["customfield_1"] = 2.5 },
});

// Alternative: create an external provider issue with the current provider revision.
JsonElement? createdExternal = await client.IdeaIssues.CreateAsync(42, new Dictionary<string, object?>
{
    ["provider"] = "app-27",
    ["provider_revision"] = "r1",
    ["title"] = "Export reports",
    ["request_id"] = "app-1",
    ["confirm"] = true,
});

// Toggle sync with caller-owned sync and explicit confirmation.
JsonElement? unsyncedIssue = await client.IdeaIssues.UpdateAsync(42, 7, new Dictionary<string, object?>
{
    ["sync"] = false,
    ["confirm"] = true,
});

// Refresh a link from its provider; sends a bodyless POST with no attributes.
JsonElement? refreshedIssue = await client.IdeaIssues.RefreshAsync(42, 7);

// Status events use a separate client authenticated with the linked provider
// application's Gist OAuth grant. For an explicit repeat, reuse the same
// caller-owned delivery_id and timestamp unchanged.
var statusEvent = new Dictionary<string, object?>
{
    ["delivery_id"] = Guid.NewGuid().ToString(),
    ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
    ["external_id"] = "ext-7",
    ["state_type"] = "completed",
};
using var providerClient = new GistClient(
    Environment.GetEnvironmentVariable("GIST_PROVIDER_OAUTH_TOKEN")!);
JsonElement? acceptedEvent = await providerClient.IdeaIssues.StatusEventAsync(42, 7, statusEvent);

// Unlink with explicit confirmation in the DELETE JSON body, never the query string.
JsonElement? unlinkedIssue = await client.IdeaIssues.UnlinkAsync(42, 7, new Dictionary<string, object?>
{
    ["confirm"] = true,
});
```

`IdeaIssues.ListAsync(ideaId)` sends `GET /ideas/{ideaId}/issues`; `IdeaIssues.SearchAsync(ideaId, attributes)` sends `POST /ideas/{ideaId}/issues/search` with the caller's `provider` and `query` JSON; `IdeaIssues.CreateAsync(ideaId, attributes)` sends one `POST /ideas/{ideaId}/issues` that either links an existing issue or creates a new one. `IdeaIssues.UpdateAsync(ideaId, issueId, attributes)` sends `PATCH /ideas/{ideaId}/issues/{issueId}` with caller-owned `sync` and `confirm` attributes; `IdeaIssues.RefreshAsync(ideaId, issueId)` sends a bodyless `POST /ideas/{ideaId}/issues/{issueId}/refresh` with no attributes, no body and no `Content-Type`; `IdeaIssues.StatusEventAsync(ideaId, issueId, attributes)` sends `POST /ideas/{ideaId}/issues/{issueId}/status` with the caller's flat event object; and `IdeaIssues.UnlinkAsync(ideaId, issueId, attributes)` sends `DELETE /ideas/{ideaId}/issues/{issueId}` with its attributes as a JSON body and `Content-Type: application/json`, never in the query string. `ListAsync`, `SearchAsync`, `CreateAsync`, `UpdateAsync`, `RefreshAsync` and `UnlinkAsync` return the whole JSON body after requiring the `issues` marker; `StatusEventAsync` returns the whole JSON body after requiring the `accepted` marker. These operations never unwrap an envelope or return a `Page`, preserving `issues`, `accepted`, `providers`, `github_destination`, `jira_destination`, duplicate-delivery `accepted: true` and unknown keys without paging or link following. The create calls above are alternatives; the SDK forwards attributes without new business validation, defaults or automatic confirmations, so send provider, identifiers, explicit `confirm: true`, caller-owned `request_id`, destinations, revisions, Jira `fields`, update `sync`/`confirm`, and status event `delivery_id`, `timestamp`, `external_id` and `state_type` only when the caller has approved them. Omitted update, status-event and unlink attributes send `{}` as JSON; the SDK never infers `confirm: true`, generates a status event, refreshes `delivery_id` or `timestamp`, or generates a new event on a repeat. All seven validate `ideaId` locally before I/O; the four mutations also validate `issueId` locally after the parent and percent-encode both path segments once, and the attribute-taking methods copy attribute maps without mutating inputs. List and search accept OAuth `read_ideas`, full keys and read-only keys (search is an allowlisted POST); create, refresh and unlink require OAuth `write_ideas` or a full key; update requires OAuth `publish_feedback` or a full key; status_event requires a separate client authenticated with the linked provider application's Gist OAuth grant and `write_ideas`, so workspace keys and other OAuth applications return 403. Controlling links (`sync: true`) also require `publish_feedback` for refresh, status_event and unlink. Missing credentials return `AuthenticationException` (401), missing or hidden ideas, providers or links return `NotFoundException` (404) (missing idea issue links use message `Couldn't find Idea_issue`), permission failures and read-only writes return `PermissionException` (403), invalid input returns `UnprocessableEntityException` (422), stale destinations, revisions, connections, links or reused request IDs and link conflicts return plain `ApiException` with status 409 and field `issue`, and provider outages return `ServerException` (503). A 200 body with `errors` but no `issues` (or no `accepted` for `StatusEventAsync`) raises `UnprocessableEntityException`; a body containing the marker is returned whole even if `errors` is also present. `ListAsync` follows GET retry rules; search and the four mutations retry 429 and pre-connection failures, are never retried after an uncertain delivery, read timeout, reset or 5xx (a refresh 503 makes one POST), and propagate cancellation without retry.

## Insights

```csharp
// List visible insights with optional q, origin, source_name, kind, idea_id,
// from/to dates (YYYY-MM-DD) and paging (default per_page 50, maximum 60).
Page insights = await client.Insights.ListAsync(new Dictionary<string, object?>
{
    ["origin"] = "external",
    ["kind"] = "asked",
    ["idea_id"] = 7,
    ["from"] = "2026-01-01",
    ["to"] = "2026-02-01",
    ["page"] = 1,
    ["per_page"] = 20,
});
foreach (JsonElement insight in insights)
{
    Console.WriteLine(insight.GetProperty("quote"));
}
Page? nextInsights = await insights.NextPageAsync();

// Find one insight by its insight ID
JsonElement? foundInsight = await client.Insights.FindAsync(42);

// Capture external evidence (requires external insights enabled on the server).
JsonElement? externalInsight = await client.Insights.CreateAsync(new Dictionary<string, object?>
{
    ["origin"] = "external",
    ["kind"] = "asked",
    ["quote"] = "Export all results",
    ["said_at"] = "2026-12-01T09:00:00Z",
    ["source_name"] = "Support call",
    ["source_url"] = "https://example.org/cases/12",
    ["external_id"] = "case-12",
    ["idea_id"] = 7,
    ["contact_id"] = 9,
    ["request_id"] = "case-12",
});

// Capture exact evidence from a customer message in a Gist conversation.
JsonElement? gistInsight = await client.Insights.CreateAsync(new Dictionary<string, object?>
{
    ["origin"] = "gist",
    ["conversation_id"] = 42,
    ["message_id"] = 7,
    ["quote"] = "Export all results",
    ["quote_start"] = 0,
    ["quote_length"] = 18,
    ["kind"] = "asked",
    ["idea_id"] = 7,
    ["request_id"] = "gist-1",
});

// Correct an insight; explicit null clears nullable links and attribution
// while an omitted key preserves the current value.
JsonElement? correctedInsight = await client.Insights.UpdateAsync(42, new Dictionary<string, object?>
{
    ["kind"] = "struggled",
    ["quote"] = "Export selected rows",
    ["source_url"] = null,
});
JsonElement? unlinkedInsight = await client.Insights.UpdateAsync(42, new Dictionary<string, object?>
{
    ["idea_id"] = null,
    ["contact_id"] = null,
});

// Submit a confirmed transcript extraction; the caller owns request_id and
// confirm, and the SDK never polls or retrieves the result automatically.
JsonElement? extraction = await client.Insights.ExtractAsync(new Dictionary<string, object?>
{
    ["request_id"] = "interview-42",
    ["confirm"] = true,
    ["messages"] = new[]
    {
        new Dictionary<string, object?> { ["from"] = "teammate", ["text"] = "We export every Friday." },
        new Dictionary<string, object?> { ["from"] = "customer", ["text"] = "Need a calendar for me@example.org" },
        new Dictionary<string, object?> { ["from"] = "assistant", ["text"] = "I can share a sample." },
    },
});

// Retrieve the extraction explicitly later with the same full workspace key.
JsonElement? fetchedExtraction = await client.Insights.ExtractionAsync("interview-42");
```

`Insights.ListAsync(query)` sends `GET /insights` with optional `q`, `origin` (`gist` or `external`), `source_name`, `kind` (`asked` or `struggled`), `idea_id`, `from`/`to` (`YYYY-MM-DD`) and `page`/`per_page` (default 50, maximum 60) filters, and returns an `insights` page. `NextPageAsync` and `AutoPagingAsync` follow `pages.next` links lazily with the existing host confinement and loop protection, retaining filters; `total_count` stays on the wire outside `Page`. `Insights.FindAsync(id)` sends `GET /insights/{id}` and unwraps the `insight` envelope. `Insights.CreateAsync(attributes)` sends flat attributes to `POST /insights` and unwraps the `insight`; `Insights.UpdateAsync(id, attributes)` patches flat fields at `PATCH /insights/{id}` and unwraps the `insight`. External captures send `said_at` and nullable attribution; Gist captures send `conversation_id`, `message_id`, the exact normalized `quote` and integer `quote_start`/`quote_length` (zero offsets are preserved). `request_id` is caller-owned and never generated: the same key and payload replay the existing insight, while the same key with a different payload raises a plain `ApiException` with status `409`, code `not_unique`, field `request_id` and message `Request already used`. Update accepts flat fields only: Gist-origin insights allow `kind` and `idea_id`, while external-origin insights also allow `quote`, `said_at`, contact and source fields. Explicit `null` clears `idea_id` (both origins) and `contact_id`, `source_name`, `source_url` or `external_id` (external origin); an omitted key preserves the current value. All four id methods validate `id` locally before I/O, and attribute methods copy caller dictionaries without mutating inputs or adding business validation.

`Insights.ExtractAsync(attributes)` sends `POST /insights/extractions` with the caller's flat attributes and unwraps the `extraction` envelope. The caller owns `request_id` (an opaque string matching the server's `[a-zA-Z0-9_-]{1,128}` rule), explicit `confirm: true` and the ordered `messages` array of `{from, text}` objects; the SDK forwards them without business validation, generating IDs, inferring confirmation, polling or automatically retrieving results. `Insights.ExtractionAsync(requestId)` sends `GET /insights/extractions/{requestId}` and unwraps the `extraction` object in any state (`queued`, `running`, `completed` or `failed`), preserving unknown server fields. It validates `requestId` locally as `request_id` (missing, blank, `.` and `..` reject before I/O) and percent-encodes the opaque ID once as one path segment. Results are stored per workspace and API key, so only the same full workspace key can retrieve a submission; another full key or a missing result gets `NotFoundException` (404) with message `Couldn't find Insight_extraction`. Each extraction expires one hour after creation or its last state replacement; after expiry, `ExtractionAsync` returns `NotFoundException` (404) and resubmitting the same `request_id` can queue new work. A conflicting payload for the same `request_id` raises plain `ApiException` with status `409`, code `not_unique`, field `request_id` and message `Request already used`; missing, false or omitted confirmation or `request_id` and other validation failures surface the API's `UnprocessableEntityException` (422). Both operations are full workspace API-key-only: read-only keys fail with `PermissionException` (403) and OAuth tokens get `AuthenticationException` (401). `ExtractAsync` retries 429 and pre-connection failures only and is never retried after an uncertain delivery, read timeout, reset or 5xx; `ExtractionAsync` follows GET retry rules. Transcript text and credentials never appear in client or resource `ToString()` output or error diagnostics.

`Insights.ListAsync` and `Insights.FindAsync` require OAuth `read_insights` or a workspace API key (read-only keys can read). `Insights.CreateAsync` and `Insights.UpdateAsync` require OAuth `write_insights` or a full workspace API key (read-only keys fail with `PermissionException` 403). Missing or invalid credentials return `AuthenticationException` (401); missing scope or Feedback access denial returns `PermissionException` (403); unavailable or hidden workspaces, missing, foreign, hidden or dismissed records, hidden `idea_id` filters and disabled external capture return `NotFoundException` (404); validation failures return `UnprocessableEntityException` (422). HTTP 200 error bodies raise `UnprocessableEntityException` retaining status 200 for all six operations. `ListAsync`, `FindAsync` and `ExtractionAsync` follow GET retry rules; `CreateAsync`, `UpdateAsync` and `ExtractAsync` retry 429 and pre-connection failures only, and are never retried after an uncertain delivery, read timeout, reset or 5xx. Cancellation is propagated without retry.

## Boards and roadmap

```csharp
// List public boards; only page and per_page are accepted by the server.
Page boards = await client.Boards.ListAsync(new Dictionary<string, object?>
{
    ["page"] = 1,
    ["per_page"] = 20,
});
foreach (JsonElement board in boards)
{
    Console.WriteLine(board.GetProperty("name"));
}
Page? nextBoards = await boards.NextPageAsync();

// Find one public board by its board ID
JsonElement? board3 = await client.Boards.FindAsync(3);

// List live roadmap entries, optionally filtered by board and status.
Page roadmap = await client.Roadmap.ListAsync(new Dictionary<string, object?>
{
    ["board_id"] = 3,
    ["status"] = "planned",
    ["page"] = 1,
    ["per_page"] = 20,
});
Page? nextRoadmap = await roadmap.NextPageAsync();

// Find one live roadmap post by its public post ID (not its idea ID).
JsonElement? post7 = await client.Roadmap.FindAsync(7);
```

`Boards.ListAsync(query)` sends `GET /boards` with optional `page`/`per_page` (default 50, maximum 60) and returns a `boards` page; other filters such as `q` or `board_id` are forwarded without local business validation so the API can reject them with 422 `invalid_record`. `Boards.FindAsync(id)` sends `GET /boards/{id}` and unwraps the `board` envelope. `Roadmap.ListAsync(query)` sends `GET /roadmap` with optional `board_id`, `status` (`open`, `considering`, `planned`, `in_progress`, `shipped` or `not_planned`), `page` and `per_page`, preserving filters and unknown server fields; `Roadmap.FindAsync(postId)` sends `GET /roadmap/{postId}` and unwraps the live `post` envelope by public post ID. Roadmap posts have `id`, `title`, `body_html`, `board_id`, `status`, `votes` and `published_at`; draft, private, unpublished and out-of-window posts return `NotFoundException` (404) without any draft lookup or fallback. Both lists return `Page` results with `total_count` kept on the wire outside `Page`, and `NextPageAsync`/`AutoPagingAsync` follow `pages.next` lazily with host confinement, loop protection and cancellation. Both id methods validate `id`/`post_id` locally before I/O and percent-encode each path segment once; missing ids and `.`/`..` raise `ArgumentException` with no request.

All four operations accept OAuth tokens with `read_ideas`, full workspace API keys and read-only API keys. Missing or invalid credentials return `AuthenticationException` (401); tokens without `read_ideas` and teammates without Feedback read permission return `PermissionException` (403); missing or unavailable boards, posts or Feedback portals return `NotFoundException` (404); malformed paging, unknown filters, malformed ids and other validation failures return `UnprocessableEntityException` (422). HTTP 200 error bodies lacking the marker raise `UnprocessableEntityException` retaining status 200. All four follow GET retry rules (transient 503/504/502 and post-connect failures, plus 429), and cancellation is propagated without retry.

## Posts

```csharp
// List private posts, optionally filtered by state and idea ID.
Page posts = await client.Posts.ListAsync(new Dictionary<string, object?>
{
    ["state"] = "draft",
    ["idea_id"] = 42,
    ["page"] = 1,
    ["per_page"] = 20,
});
Page? nextPosts = await posts.NextPageAsync();

// Find one private post by its post ID.
JsonElement? privatePost7 = await client.Posts.FindAsync(7);

// Create a draft post from a visible idea ID.
JsonElement? createdDraft = await client.Posts.CreateAsync(new Dictionary<string, object?>
{
    ["idea_id"] = 42,
});

// Replace the full draft with its current version. Explicit null clears board and assignee.
JsonElement? updatedDraft = await client.Posts.UpdateAsync(7, new Dictionary<string, object?>
{
    ["title"] = "Export filtered reports",
    ["body_html"] = "<p>Download the selected rows.</p>",
    ["board_id"] = null,
    ["assignee_id"] = null,
    ["version"] = 2,
});

// Preview version 2 and inspect the proposed publication before approving.
JsonElement? publicationPreview = await client.Posts.PreviewAsync(7, new Dictionary<string, object?>
{
    ["version"] = 2,
    ["status"] = "planned",
});
// Show the proposed publication without printing the review token.
foreach (JsonProperty field in publicationPreview!.Value.EnumerateObject())
{
    if (field.Name != "review")
    {
        Console.WriteLine($"{field.Name} = {field.Value}");
    }
}
Console.Write("Publish this version? [y/N] ");
if (string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        JsonElement? published = await client.Posts.PublishAsync(7, new Dictionary<string, object?>
        {
            ["version"] = 2,
            ["status"] = "planned",
            ["review"] = publicationPreview.Value.GetProperty("review").GetString()!,
        });
        Console.WriteLine(published?.GetProperty("state"));
    }
    catch (ApiException error) when (error.Status == 409)
    {
        Console.WriteLine($"Review no longer valid ({error.Code}); preview and ask again.");
    }
}

// Unpublish an explicitly versioned post (version only); confirm separately.
Console.Write("Unpublish post 9 at version 4? [y/N] ");
if (string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
{
    JsonElement? unpublished = await client.Posts.UnpublishAsync(9, new Dictionary<string, object?>
    {
        ["version"] = 4,
    });
    Console.WriteLine(unpublished?.GetProperty("state"));
}

// Preview a status change with explicit update_both false, inspect it, then apply separately.
JsonElement? statusPreview = await client.Posts.StatusPreviewAsync(8, new Dictionary<string, object?>
{
    ["version"] = 4,
    ["status"] = "planned",
    ["update_both"] = false,
});
foreach (JsonProperty field in statusPreview!.Value.EnumerateObject())
{
    if (field.Name != "review")
    {
        Console.WriteLine($"{field.Name} = {field.Value}");
    }
}
Console.Write("Change this status? [y/N] ");
if (string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        JsonElement? changedStatusPost = await client.Posts.ChangeStatusAsync(8, new Dictionary<string, object?>
        {
            ["version"] = 4,
            ["status"] = "planned",
            ["update_both"] = false,
            ["review"] = statusPreview.Value.GetProperty("review").GetString()!,
        });
        Console.WriteLine(changedStatusPost?.GetProperty("status"));
    }
    catch (ApiException error) when (error.Status == 409)
    {
        Console.WriteLine($"Review no longer valid ({error.Code}); preview and ask again.");
    }
}
```

`Posts.ListAsync(query)` sends `GET /posts` with optional `state` (`draft`, `published` or `unpublished`), `idea_id`, `page` and `per_page` (default 50, maximum 60) and returns a `posts` page. `total_count` stays on the wire outside `Page`, and `NextPageAsync`/`AutoPagingAsync` follow `pages.next` lazily with host confinement, loop protection and cancellation; list filters are preserved on followed links. Other filters are forwarded without local business validation so the API can reject them, and malformed paging, invalid `state` and malformed `idea_id` surface `UnprocessableEntityException` (422 `invalid_record`); an unknown positive `idea_id` returns an empty page. `Posts.FindAsync(id)` sends `GET /posts/{id}` and unwraps the `post` envelope, preserving the private post `id`, `idea_id`, `state`, integer `version`, `status`, `draft` and `live` objects (each with `title`, `body_html`, `board_id` and `assignee_id`), `votes` and unknown server fields, for both draft and published states. `Posts.CreateAsync(attributes)` sends the caller's flat attributes to `POST /posts` with no query parameters and unwraps the `post` envelope; it forwards `idea_id` without local business validation, and a duplicate current post for the idea returns a plain `ApiException` with status 409, code `not_valid` and message `Feedback changed or already exists` and never becomes an update. `Posts.UpdateAsync(id, attributes)` sends the complete flat draft (`title`, `body_html`, `board_id`, `assignee_id` and integer `version`) to `PATCH /posts/{id}` and unwraps the updated `post`; explicit `null` values for `board_id` and `assignee_id` are preserved in the JSON body, attribute dictionaries are copied without mutation, and a stale or mismatched version returns plain `ApiException` status 409 code `not_valid` message `Feedback changed or already exists`. `Posts.PreviewAsync(id, attributes)` posts `version` and `status` to `POST /posts/{id}/preview`, performs no write and unwraps the `preview` with the draft snapshot, `status`, `idea_status`, audience, warning fields and caller-owned `review`. `Posts.PublishAsync(id, attributes)` posts the same `version` and `status` plus the caller-reviewed `review` to `POST /posts/{id}/publish` and unwraps the published `post`, with `live` copied from the reviewed draft and the version incremented; a stale or mismatched review or version returns plain `ApiException` status 409 code `not_valid` message `Feedback changed or already exists` and never publishes. `Posts.UnpublishAsync(id, attributes)` sends only `version` to `POST /posts/{id}/unpublish` and unwraps the `post` in state `unpublished` with its version incremented. `Posts.StatusPreviewAsync(id, attributes)` requires `version` and `status` plus optional strict boolean `update_both` (explicit `false` is preserved, and `true` requires a live post with sync disabled) and unwraps the `preview` with `review`, `next_post`, `state`, `can_update_both` and related fields. `Posts.ChangeStatusAsync(id, attributes)` posts the same `version`, `status` and `update_both` with the caller-approved `review` to `POST /posts/{id}/change_status` and unwraps the updated `post`; a stale review or version returns 409 without refreshing the preview. The client never infers approval, review, status, `update_both` or version, never chains preview to publish or `change_status`, and adds no follow-up request. `FindAsync`, `UpdateAsync`, `PreviewAsync`, `PublishAsync`, `UnpublishAsync`, `StatusPreviewAsync` and `ChangeStatusAsync` validate `id` locally before I/O, and every path segment is percent-encoded once.

Every private post operation, including `ListAsync` and `FindAsync`, requires OAuth scope `publish_feedback` or a full workspace API key. Read-only API keys get `PermissionException` (403) even on GET, with message `Feedback access denied`; writes stopped by the read-only guard use message `This API key is read only`. OAuth tokens without `publish_feedback` also return `PermissionException` (403), and missing or invalid credentials return `AuthenticationException` (401). Missing, hidden or unavailable posts and Feedback portals return `NotFoundException` (404) with message `Couldn't find Post`, and other validation failures return `UnprocessableEntityException` (422 `invalid_record`). HTTP 200 error bodies lacking the marker raise `UnprocessableEntityException` retaining status 200. `ListAsync` and `FindAsync` follow GET retry rules, while `CreateAsync`, `UpdateAsync`, `PreviewAsync`, `PublishAsync`, `UnpublishAsync`, `StatusPreviewAsync` and `ChangeStatusAsync` retry 429 and pre-connection failures only and are never retried after an uncertain delivery, read timeout, reset or 5xx; cancellation is propagated without retry. Credentials never appear in client or resource string forms or error diagnostics.

## Assets

```csharp
// Upload a file by path; the result has url, content_type and size
JsonElement? asset = await client.Assets.UploadAsync("cover.png");

// Or pass a readable stream and content type
await using FileStream file = File.OpenRead("cover.png");
JsonElement? uploadedStream = await client.Assets.UploadAsync(file, contentType: "image/png");
```

`UploadAsync(file, filename, contentType)` accepts a path string, a readable `Stream`, and optional `filename` and `contentType`. A path is read once in binary mode and the path is inferred as the default filename; a caller stream is read once to the end and left open (not closed or rewound) by the SDK, using the basename of a `FileStream.Name` when available or `upload` otherwise. The default content type is `application/octet-stream`. Multipart part headers sanitise filenames by removing CR/LF and replacing `"` with `%22` and `\` with `%5C`; CR/LF is removed from the content type. The request sends one in-memory multipart part named `file` with a random `GistAPI-<32 hex>` boundary, exact byte `Content-Length`, and no JSON fields. The API accepts JPEG, PNG, GIF and WebP files up to 5 MB and sniffs content; an oversized file returns HTTP 413 as plain `ApiException`. Uploads are POSTs and are not retried after a 503 or read timeout (429 and proven pre-connection failures still follow the retry rules using identical multipart bytes). Assets are API key only.

## News

```csharp
// News centers
Page newsCenters = await client.NewsCenters.ListAsync();
JsonElement? newsCenter = await client.NewsCenters.FindAsync(1);

// News items in a news center
Page newsItems = await client.NewsItems.ListAsync(1, new Dictionary<string, object?> { ["status"] = "live" });
JsonElement? newsItem = await client.NewsItems.FindAsync(1, 4);
// cover_image_url can be an Assets.UploadAsync url.
JsonElement? createdNewsItem = await client.NewsItems.CreateAsync(1, new Dictionary<string, object?>
{
    ["author_id"] = 9,
    ["status"] = "draft",
    ["translations"] = new Dictionary<string, object?>
    {
        ["en"] = new Dictionary<string, object?> { ["title"] = "New reports", ["content"] = "<p>…</p>" },
    },
});
JsonElement? updatedNewsItem = await client.NewsItems.UpdateAsync(1, 4, new Dictionary<string, object?>
{
    ["translations"] = new Dictionary<string, object?>
    {
        ["en"] = new Dictionary<string, object?> { ["title"] = "Updated reports" },
    },
});
JsonElement? deletedNewsItem = await client.NewsItems.DeleteAsync(1, 4);

// Preview shipping ordered ideas in a news center by its slug ID without publishing.
// Inspect the ordered changes without printing the review token.
JsonElement? shippingPreview = await client.NewsItems.ShippingPreviewAsync(3, new Dictionary<string, object?>
{
    ["idea_ids"] = new[] { 42, 57 },
    ["ship_posts_on_publish"] = false,
});
foreach (JsonElement change in shippingPreview!.Value.GetProperty("changes").EnumerateArray())
{
    Console.WriteLine(change.GetProperty("topic_id"));
}
```

News centers are not paginated. News item status transitions are server-validated (`draft`, `live`, `paused`); deletes return the whole `{"message": ...}` body. News operations are API key only.

`NewsItems.ShippingPreviewAsync(newsCenterId, attributes)` posts the news center slug ID and the caller's flat attributes to `POST /news_centers/{news_center_id}/news_items/shipping_preview` with no query parameters and no news item ID, and unwraps the `preview` with `review`, ordered `changes` (each with `topic_id`, `idea`, `next_idea`, `post`, `next_post`, `state`, `live_title`, `can_update_both`, `notification`, `stops_release`, `shared_release` and unknown server fields). `idea_ids` is an ordered array of 1–20 distinct positive IDs sent unchanged; `ship_posts_on_publish` is optional, explicit `false` is preserved and omission stays omitted. The client performs no business validation of IDs, duplicates, counts, booleans or visibility, so malformed input returns `UnprocessableEntityException` (422 `invalid_record`, message `Invalid News shipping parameters`). `shipping_review` is rejected locally with `ArgumentException` before I/O without mutating the caller's dictionary and is never sent; the API also rejects other extra keys. The preview performs no write, creates or publishes no news item and makes no follow-up request; the POST retries 429 and pre-connection failures only and is never retried after an uncertain delivery, read timeout, reset or 5xx. It requires a full workspace API key with publish access: OAuth tokens get 401 `AuthenticationException`, read-only keys get 403 `PermissionException` with message `This API key is read only`, and missing, hidden or foreign resources get 404 `NotFoundException`. The SDK never logs credentials or review tokens.

## Ecommerce

```csharp
// client.Ecommerce groups the ecommerce resources. Stores are identified by the
// store_id the API returns; customers, products, variants, categories and orders
// by the ids you send when you create them. Only stores can be listed, and only
// carts can be deleted.
JsonElement? store = await client.Ecommerce.Stores.CreateAsync(new Dictionary<string, object?>
{
    ["name"] = "Acme Store",
    ["domain"] = "https://shop.acme.com",
    ["currency_code"] = "USD",
});
string storeId = store?.GetProperty("store_id").GetString() ?? throw new InvalidOperationException("Missing store_id");
Page stores = await client.Ecommerce.Stores.ListAsync();
JsonElement? foundStore = await client.Ecommerce.Stores.FindAsync(storeId);
JsonElement? updatedStore = await client.Ecommerce.Stores.UpdateAsync(storeId, new Dictionary<string, object?> { ["name"] = "Acme" });

JsonElement? customer = await client.Ecommerce.Customers.CreateAsync(storeId, new Dictionary<string, object?>
{
    ["customer_id"] = "c1",
    ["email_address"] = "ada@example.com",
    ["first_name"] = "Ada",
});
JsonElement? foundCustomer = await client.Ecommerce.Customers.FindAsync(storeId, "c1");
JsonElement? updatedCustomer = await client.Ecommerce.Customers.UpdateAsync(storeId, "c1", new Dictionary<string, object?> { ["last_name"] = "Lovelace" });

JsonElement? category = await client.Ecommerce.Categories.CreateAsync(storeId, new Dictionary<string, object?>
{
    ["category_id"] = "cat1",
    ["name"] = "Widgets",
});
JsonElement? foundCategory = await client.Ecommerce.Categories.FindAsync(storeId, "cat1");
JsonElement? updatedCategory = await client.Ecommerce.Categories.UpdateAsync(storeId, "cat1", new Dictionary<string, object?> { ["name"] = "Widgets and gadgets" });

JsonElement? product = await client.Ecommerce.Products.CreateAsync(storeId, new Dictionary<string, object?>
{
    ["product_id"] = "p1",
    ["title"] = "Widget",
    ["price"] = 1000,
});
JsonElement? foundProduct = await client.Ecommerce.Products.FindAsync(storeId, "p1");
JsonElement? updatedProduct = await client.Ecommerce.Products.UpdateAsync(storeId, "p1", new Dictionary<string, object?> { ["price"] = 1200 });

JsonElement? variant = await client.Ecommerce.Variants.CreateAsync(storeId, "p1", new Dictionary<string, object?>
{
    ["product_variant_id"] = "v1",
    ["title"] = "Large widget",
    ["price"] = 1200,
});
JsonElement? foundVariant = await client.Ecommerce.Variants.FindAsync(storeId, "p1", "v1");
JsonElement? updatedVariant = await client.Ecommerce.Variants.UpdateAsync(storeId, "p1", "v1", new Dictionary<string, object?> { ["price"] = 1300 });

var lineItems = new[]
{
    new Dictionary<string, object?>
    {
        ["product_id"] = "p1",
        ["product_variant_id"] = "v1",
        ["quantity"] = 1,
        ["price"] = 1200,
    },
};

// Create or replace the customer's active cart, then remove it.
JsonElement? cart = await client.Ecommerce.Carts.CreateAsync(storeId, "c1", new Dictionary<string, object?>
{
    ["currency_code"] = "USD",
    ["order_total"] = 1200,
    ["line_items"] = lineItems,
    ["checkout_url"] = "https://shop.acme.com/cart",
});
JsonElement? deletedCart = await client.Ecommerce.Carts.DeleteAsync(storeId, "c1");

// Orders need processed_at; updates must send line_items too.
JsonElement? order = await client.Ecommerce.Orders.CreateAsync(storeId, new Dictionary<string, object?>
{
    ["order_id"] = "o1",
    ["customer_id"] = "c1",
    ["currency_code"] = "USD",
    ["order_total"] = 1200,
    ["financial_status"] = "pending",
    ["processed_at"] = "2026-12-18T10:00:00",
    ["line_items"] = lineItems,
});
JsonElement? updatedOrder = await client.Ecommerce.Orders.UpdateAsync(storeId, "o1", new Dictionary<string, object?>
{
    ["financial_status"] = "paid",
    ["line_items"] = lineItems,
});
```

`client.Ecommerce` is a namespace with seven resource readers (`Stores`, `Customers`, `Orders`, `Products`, `Variants`, `Categories`, `Carts`). `Stores` is the only list method and its page has empty metadata; only carts can be deleted, at `DELETE /ecommerce/stores/:store_id/customers/:customer_id/cart`. Order updates must include `line_items` too. Ecommerce operations are API key only.

## Workspace

```csharp
JsonElement? tokenInfo = await client.TokenInfoAsync();
// => {"workspace_id": "abcd1234", "token_type": "api_key", "expires_in": 0}
if (tokenInfo is not JsonElement body
    || !body.TryGetProperty("workspace_id", out JsonElement workspaceId)
    || workspaceId.GetString() != "abcd1234")
{
    throw new InvalidOperationException("Unexpected Gist workspace");
}
```

The workspace comes from the authenticated token; there is no public workspace ID or secret parameter. Any valid token, including OAuth and read-only API keys, can call `TokenInfoAsync`. The expected marker is `workspace_id`; an empty 2xx body returns `null`, and a 200 body with `errors` but no `workspace_id` raises `UnprocessableEntityException` with status 200.

Workspace safety: credentials are scoped to one workspace, and the client takes no workspace ID or secret parameter. Treat API keys and OAuth tokens as workspace secrets: never print, log, commit or share them, and never include them in source, URLs or diagnostics. Do not use a production or shared owner workspace credential for experiments or live tests. Before any live write, call `TokenInfoAsync` and abort unless `workspace_id` equals the intended workspace. The manual smoke run refuses CI environments and missing credentials, requires `GIST_API_KEY`, calls `TokenInfoAsync` first and aborts before any write unless `workspace_id` is exactly the demo workspace `4uowcpnl`; never run it with another workspace's credential. Demo writes and uploads may remain, so use it only on the demo workspace.

## Pagination

List methods return a `Page`, which wraps the records from **one page**. A page holds a read-only snapshot of the records array and the pagination metadata from the response (`pages`, falling back to `page`, otherwise `{}`). Unpaginated endpoints (subscription types, teams, teammates, ticket types, ticket states, company properties, contact companies, pipelines, stages, news centers and ecommerce stores) still return a `Page` with empty `Pages` and `HasNextPage` false.

A page supports ordinary iteration without network I/O, `Records`, `Count`, indexing (`page[0]`), `Pages`, `HasNextPage`, `NextPageAsync` and lazy `AutoPagingAsync`. It implements `IReadOnlyList<JsonElement>`.

- Plain `foreach`, `Count`, indexing and reading `Pages`/`HasNextPage` never perform network I/O.
- `NextPageAsync` returns `null` when there is no non-empty string `next` link; otherwise it fetches exactly one page through the server-provided link and returns a new `Page`.
- `AutoPagingAsync` starts with the current page's records and lazily fetches later pages as iteration advances. It stops when there is no next link or a link repeats, and cancellation or early `break`/`return` does not prefetch.
- Links accept relative links and absolute `http`/`https` links. Invalid or unsupported links (for example `mailto:` or opaque schemes) raise `GistException` before any request. Only the link's path and query are used on the configured `BaseUrl`; the link's host, userinfo and scheme are ignored, so a token is never sent to a foreign host. The configured base path prefix is preserved exactly once. `NextPageAsync` and auto-paging use the same retry, error, marker and parsing rules as direct calls; list page fetches expect the records key, so an HTTP 200 `errors` body raises `UnprocessableEntityException`. POST search links are re-POSTed with the original body, never fetched with GET.

```csharp
Page page = await client.Contacts.ListAsync(new Dictionary<string, object?> { ["per_page"] = 2 });

foreach (JsonElement contact in page)
{
    Console.WriteLine(contact.GetProperty("email"));
}
Console.WriteLine(page.Count);
Console.WriteLine(page[0].GetProperty("email")); // indexing never fetches
if (page.HasNextPage)
{
    Page? nextPage = await page.NextPageAsync();
    if (nextPage is not null)
    {
        foreach (JsonElement contact in nextPage)
        {
            Console.WriteLine(contact.GetProperty("email"));
        }
    }
}

using var cancellation = new CancellationTokenSource();
await foreach (JsonElement contact in page.AutoPagingAsync(cancellation.Token))
{
    Console.WriteLine(contact.GetProperty("email"));
}
```

### Conversations cursor

`Conversations.ListAsync` accepts `starting_after` for cursor pagination. Send the same `order` and `order_by` with every request; cursors only work with `order_by` `"updated_at"` or `"created_at"`. When more rows exist, `pages` contains `starting_after` (alongside a `next` link):

```csharp
var query = new Dictionary<string, object?>
{
    ["order"] = "asc",
    ["order_by"] = "updated_at",
    ["updated_since"] = 1_700_000_000,
};
while (true)
{
    Page conversations = await client.Conversations.ListAsync(query);
    foreach (JsonElement conversation in conversations)
    {
        Console.WriteLine(conversation.GetProperty("id"));
    }

    if (!conversations.Pages.TryGetValue("starting_after", out JsonElement cursor)
        || cursor.ValueKind != JsonValueKind.String
        || string.IsNullOrEmpty(cursor.GetString()))
    {
        break;
    }

    query["starting_after"] = cursor.GetString();
}
```

`NextPageAsync` and `AutoPagingAsync` also work for conversations because they follow `pages["next"]`, which already carries the cursor and filters. Invalid or mismatched cursor queries return HTTP 400 `BadRequestException` with the server message. `Conversations.SearchAsync` preserves its POST body across pages; see [Search](#search).

## Errors

All SDK errors inherit from `GistException`. Invalid arguments raise `ArgumentException` before any HTTP request. Put both the call and the await inside the try block since validation can throw immediately or return a faulted task. Pass an empty dictionary when a method requires attributes and you have none.

| Class | HTTP status | Notes |
| --- | --- | --- |
| `GistException` | — | Base class for all SDK errors. |
| `ApiException` | any non-2xx | Base API error class; other statuses including 409, 413 and 3xx raise it directly. Exposes `Status`, `Headers` (lowercase keys), `Body`, `Errors` (only object entries from `errors`), `Code` and `Message`. |
| `BadRequestException` | 400 | |
| `AuthenticationException` | 401 | Invalid token, or an OAuth token on a resource it cannot access. |
| `PermissionException` | 403 | Also raised when a read-only API key attempts a write other than the allowlisted search POSTs `Conversations.SearchAsync`, `Tickets.SearchAsync` and `IdeaIssues.SearchAsync`. |
| `NotFoundException` | 404 | |
| `UnprocessableEntityException` | 422, or 200 with `errors` | Also raised when the API answers HTTP 200 with an `errors` body instead of the expected record or list key (`Status` stays 200). |
| `RateLimitException` | 429 | Adds nullable `Limit` (`long?`) and `ResetAt` (`DateTimeOffset?`) parsed from `X-RateLimit-Limit` and `X-RateLimit-Reset`; invalid or absent values yield `null`. |
| `ServerException` | 5xx | |
| `ConnectionException` | — | Timeouts, refused connections, DNS and TLS failures; the original exception is available as `InnerException` and its type and message are included in `Message`. |

Some API failures come back as HTTP 200 with a body such as `{"errors": ["Something went wrong. Please try again later."]}`. When a method expects a record or list key and gets that instead, it raises `UnprocessableEntityException` whose message is the first error message in the body, or `The API returned errors with HTTP 200` when the body has none. The presence of the expected key wins even if `errors` is also present. Whole-body methods without a marker (`Contacts.BatchStatusAsync`, `SubscriptionTypes.SubscribeAsync`, `SubscriptionTypes.UnsubscribeAsync`, `Forms.SubscribeAsync`, `Campaigns.SubscribeAsync`, `Campaigns.UnsubscribeAsync`) return such bodies unchanged. Whole-body marker operations (`TokenInfoAsync` expects `workspace_id`, `Contacts.BatchCreateAsync` expects `batch_id`, `Collections.UpdateContentsAsync` and `HelpCenter.UpdateContentsAsync` expect `success`, `ArticleRedirects.DeleteAsync` expects `deleted`, deletes of articles, collections and news items expect `message`, `IdeaIssues.ListAsync`, `IdeaIssues.SearchAsync`, `IdeaIssues.CreateAsync`, `IdeaIssues.UpdateAsync`, `IdeaIssues.RefreshAsync` and `IdeaIssues.UnlinkAsync` expect `issues`, and `IdeaIssues.StatusEventAsync` expects `accepted`) raise the same `UnprocessableEntityException`.

Error messages use the first structured error's `code` and `message`, then the first usable string when there are no structured errors, then top-level `message`, top-level `error`, and finally `HTTP <status>` (or `The API returned errors with HTTP <status>` for HTTP 200 error bodies). Non-JSON error bodies preserve the raw body and fallback status message. An empty 2xx response returns `null` before list wrapping (an empty page for list methods); invalid nonempty JSON in a 2xx response raises plain `ApiException` with message `Invalid JSON in response (HTTP <status>)` and is not retried. Non-object 2xx JSON is returned unchanged or wraps as an empty page, never as a field error.

Misuse raises `ArgumentException` for invalid values (a null or blank ID, a null parent ID such as `contact_id is required`, `FindByAsync` with zero or two identifiers, invalid client options) and `GistException` for malformed pagination links before any request.

```csharp
try
{
    await client.Contacts.FindAsync(42);
}
catch (NotFoundException error)
{
    Console.WriteLine($"Contact not found (HTTP {error.Status}): {error.Message}");
}
catch (RateLimitException error)
{
    Console.WriteLine($"Rate limited; limit={error.Limit} reset_at={error.ResetAt}");
}
catch (ApiException error)
{
    Console.WriteLine($"API error (HTTP {error.Status}): {error.Message} code={error.Code}");
}
catch (ConnectionException error)
{
    Console.WriteLine($"Could not reach Gist: {error.Message} (caused by {error.InnerException?.GetType().Name})");
}
```

## Retries

The client makes up to `MaxRetries` extra attempts (default `2`; `0` disables retries). All retry reasons in a call share one attempt budget, so a call makes at most `MaxRetries + 1` total attempts; after the last attempt the final error is raised (`ApiException` subclass or `ConnectionException`). Hidden transport retries are disabled for the owned client, and an injected client must not add retry handlers or policies.

- **429 on any method** waits until the `X-RateLimit-Reset` timestamp when it is in the future, capped at 10 seconds; without that header, or when the timestamp is invalid or in the past, it uses the exponential fallback (1 second, 2 seconds, 4, 8, then capped at 10 seconds).
- **Connection never established** (open/connect timeout, refused connection, DNS failure, host unreachable during connect) on any method retries with backoff `0.5 s × 2^attempt` plus up to 25% positive jitter, capped at 10 seconds.
- **GET only** retries failures after the connection is open (read timeouts, connection resets, malformed or truncated responses, post-connect TLS errors) and `502`, `503` or `504` responses, with the same `0.5 s` exponential backoff and cap.
- **TLS handshake or certificate verification failures while connecting** are never retried.
- **POST, PATCH and DELETE are never retried** after the request may have reached the server: read timeouts, resets, lost responses and `502`, `503` or `504` raise immediately (a POST that gets 503 makes exactly one request, including uploads). `500` and other `4xx` responses are never retried; neither are 2xx invalid JSON or 2xx error bodies, or 3xx responses.
- Caller cancellation is never retried, and cancellation during a retry delay propagates immediately. Multipart uploads that are safely retried reuse the identical prepared body bytes.

## Thread safety

One open `GistClient` can be shared across threads and concurrent independent tasks. Resource readers are built once and hold no mutable per-request state; each request gets its own `HttpRequestMessage` and per-request headers, and tokens and configuration are isolated per client instance. An injected `HttpClient` can be shared, but configure its handler and `Timeout` before the first request and do not mutate its properties or `DefaultRequestHeaders` afterward. The SDK never mutates supplied client headers. Dispose a client only after its requests and pages are finished; owned transport resources are disposed deterministically, while an injected `HttpClient` remains the caller's responsibility.

## Supported .NET versions

.NET 10 (LTS) only. The package targets `net10.0`; it has no runtime package dependencies and uses only the built-in `HttpClient`, `System.Text.Json` and async streams. There are no `netstandard2.0` or .NET 8 targets.

## Development

```sh
dotnet restore
dotnet format --verify-no-changes
dotnet build -c Release -warnaserror
dotnet test -c Release
dotnet run --project tools/Parity -c Release
dotnet pack src/Gist.Api -c Release -o artifacts
```

`dotnet test -c Release` runs both test projects: `tests/Gist.Api.Tests` (mocked `HttpMessageHandler` and offline loopback tests) and `tools/Parity/Tests`. Tests never call the live Gist API. The parity tool runs standalone against the versioned `tools/Parity/contract-inventory.json` (189 operations and 560 contract cases); when the shared contract checkout is available, pass its path to check for drift: `dotnet run --project tools/Parity -c Release -- ../docs/sdk/contract.md`. CI runs restore, format verification, Release build with warnings as errors, both test projects, standalone parity, pack and archive inspection, and a fresh local-package consumer build.

`tools/Smoke` is a manual live smoke entry point only. It writes across most resources (contacts, conversations, tags, companies, notes, pipelines, stages, deals, draft content, uploads and ecommerce records that the API cannot delete), so run it only against the demo workspace and never in CI:

```sh
dotnet run --project tools/Smoke
```

The smoke entry point refuses to run when CI environment variables are present, fails when `GIST_API_KEY` is missing, calls `TokenInfoAsync` first and aborts before any write unless `workspace_id` equals `4uowcpnl`. Load the demo credential into `GIST_API_KEY` through a secret manager before running the command. Keep the key out of shell history. The ecommerce customer alone uses a unique synthetic Mailinator address because the API validates its email domain. Mailinator inboxes are public. Use only synthetic data and never use another workspace's key. It requires zero failures and skips only `collections.update` (external-api issue #97) and data-dependent prerequisites matching the Ruby smoke expectations.

## Releasing

1. Update `Version` in `src/Gist.Api/Gist.Api.csproj` and add a matching dated section to `CHANGELOG.md`, for example `## 1.0.1 (2026-12-19)`. The changelog section must be dated as `## <version> (YYYY-MM-DD)`, non-empty, and unique; undated, `unreleased`, duplicate or missing sections fail the release guard. The 1.0.0 section is dated 2026-12-19.
2. Merge the change to the default branch (`main`).
3. Before tagging, run `dotnet run --project tools/Parity -c Release -- ../docs/sdk/contract.md` against the current Gist home contract. Adjust the path for your checkout. Require a clean comparison and all operation and case mappings. Standalone CI only has the bundled inventory.
4. The owner pushes a tag matching the package version (`vX.Y.Z`), for example `git tag v1.0.1 && git push origin v1.0.1`. Never create the public repository, configure the publisher, push, merge, tag or publish without separate owner authorization.

`.github/workflows/release.yml` runs on `v*` tags. Its guard job checks the tag commit is on `main`, checks `GITHUB_REF_NAME` equals `v` plus the `Version` in `src/Gist.Api/Gist.Api.csproj`, validates the package ID `Gist.Api`, requires exactly one matching dated `CHANGELOG.md` section and checks it has release notes. The verify job runs restore, `dotnet format --verify-no-changes`, `dotnet build -c Release -warnaserror`, `dotnet test -c Release` for both test projects, standalone parity, `dotnet pack src/Gist.Api -c Release -o artifacts`, archive inspection and a fresh local-package consumer build before uploading the verified package. The publish job downloads only that verified `.nupkg` and uses `NuGet/login@v1` with GitHub OIDC (`id-token: write` only on this job) to obtain a short-lived NuGet API key, then pushes to nuget.org; no persistent API key or publishing secret is stored. The workflow runs no live smoke or API writes.

One-time setup: on nuget.org add a trusted publishing policy for `Gist.Api` with Repository Owner `gistplatform`, Repository `gist-api-dotnet`, Workflow File `release.yml`, and no environment. In GitHub, set repository variable `NUGET_USER` to the NuGet.org profile username (not an email address); this is a non-secret variable and no NuGet API key secret is needed. After an authorized tag run publishes, verify `Gist.Api` `1.0.0` from NuGet in a fresh .NET 10 consumer project.

## License

MIT. See [LICENSE](LICENSE).
