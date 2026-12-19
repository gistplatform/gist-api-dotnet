using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Gist.Api.Smoke;

internal sealed class SmokeSkipException : Exception
{
    internal SmokeSkipException(string message)
        : base(message)
    {
    }
}

internal sealed class SmokeFailureException : Exception
{
    internal SmokeFailureException(string message)
        : base(message)
    {
    }
}

internal static class SmokeText
{
    internal static string ExceptionLabel(Exception exception)
    {
        if (exception is ApiException apiException)
        {
            return $"{apiException.GetType().Name} (HTTP {apiException.Status})";
        }

        return exception.GetType().Name;
    }

    internal static string Sanitize(string value)
    {
        char[] characters = value.ToCharArray();
        for (int i = 0; i < characters.Length; i++)
        {
            if (char.IsControl(characters[i]))
            {
                characters[i] = ' ';
            }
        }

        return new string(characters);
    }
}

internal sealed class Smoke
{
    private const string CollectionsUpdateSkipReason =
        "the API returns 500 until convertfox-external-api#97 is fixed";

    private static readonly byte[] PngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private readonly GistClient _client;
    private readonly string _runId;
    private readonly string _email;
    private readonly TextWriter _output;
    private readonly Func<TimeSpan, CancellationToken, Task> _sleep;
    private readonly Func<GistClient>? _badTokenClientFactory;
    private readonly Func<GistClient>? _unreachableClientFactory;
    private readonly CancellationToken _cancellationToken;
    private readonly List<(string Name, string Reason)> _skips = [];
    private int _passed;
    private int _failures;

    private object? _teammateId;
    private string? _teammateEmail;
    private object? _contactId;
    private object? _conversationId;
    private object? _messageId;
    private object? _smokeTagId;
    private object? _conversationTagId;
    private object? _companyId;

    internal Smoke(
        GistClient client,
        string? runId = null,
        TextWriter? output = null,
        Func<TimeSpan, CancellationToken, Task>? sleep = null,
        Func<GistClient>? badTokenClientFactory = null,
        Func<GistClient>? unreachableClientFactory = null,
        CancellationToken cancellationToken = default)
    {
        _client = client;
        _runId = string.IsNullOrWhiteSpace(runId) ? NewRunId() : runId;
        _email = $"{Name("contact")}@example.com";
        _output = output ?? Console.Out;
        _sleep = sleep ?? ((delay, token) => Task.Delay(delay, token));
        _badTokenClientFactory = badTokenClientFactory;
        _unreachableClientFactory = unreachableClientFactory;
        _cancellationToken = cancellationToken;
    }

    internal int FailureCount => _failures;

    internal string FormatSummary()
        => $"Summary: passed={_passed} failed={_failures} skipped={_skips.Count}";

    internal async Task RunAsync()
    {
        await CheckTeamsAsync().ConfigureAwait(false);
        await CheckResourcesAsync().ConfigureAwait(false);
        await CheckContactsAsync().ConfigureAwait(false);
        await CheckPaginationAsync().ConfigureAwait(false);
        await CheckEventAsync().ConfigureAwait(false);
        await CheckConversationsAsync().ConfigureAwait(false);
        await CheckMoreAsync().ConfigureAwait(false);
        await CheckTagsAsync().ConfigureAwait(false);
        await CheckContactDeleteAsync().ConfigureAwait(false);
        await CheckErrorsAsync().ConfigureAwait(false);
    }

    private async Task CheckTeamsAsync()
    {
        List<JsonElement>? teammates = await StepListAsync(
            "teammates.list",
            () => _client.Teammates.ListAsync(_cancellationToken)).ConfigureAwait(false);
        List<JsonElement>? teams = await StepListAsync(
            "teams.list",
            () => _client.Teams.ListAsync(_cancellationToken)).ConfigureAwait(false);
        _teammateId = await FindFirstAsync(
            "teammates",
            teammates,
            id => _client.Teammates.FindAsync(id, _cancellationToken)).ConfigureAwait(false);
        if (teammates is { Count: > 0 })
        {
            _teammateEmail = StringProperty(teammates[0], "email");
        }

        await FindFirstAsync(
            "teams",
            teams,
            id => _client.Teams.FindAsync(id, _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckResourcesAsync()
    {
        await ListAndFindAsync(
            "segments",
            () => _client.Segments.ListAsync(cancellationToken: _cancellationToken),
            id => _client.Segments.FindAsync(id, cancellationToken: _cancellationToken)).ConfigureAwait(false);
        await ListAndFindAsync(
            "forms",
            () => _client.Forms.ListAsync(cancellationToken: _cancellationToken),
            id => _client.Forms.FindAsync(id, _cancellationToken)).ConfigureAwait(false);
        await ListAndFindAsync(
            "campaigns",
            () => _client.Campaigns.ListAsync(cancellationToken: _cancellationToken),
            id => _client.Campaigns.FindAsync(id, _cancellationToken)).ConfigureAwait(false);
        await ListAndFindAsync(
            "subscription_types",
            () => _client.SubscriptionTypes.ListAsync(_cancellationToken),
            id => _client.SubscriptionTypes.FindAsync(id, _cancellationToken)).ConfigureAwait(false);
        await StepListAsync(
            "events.list",
            () => _client.Events.ListAsync(Attr(("event_type", "all")), _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckContactsAsync()
    {
        string contactName = $"Jane {Name("contact")}";
        string updatedName = $"Jane Updated {Name("contact")}";
        JsonElement? contact = await StepJsonAsync(
            "contacts.create",
            () => _client.Contacts.CreateAsync(
                Attr(("email", _email), ("name", contactName)),
                _cancellationToken)).ConfigureAwait(false);
        _contactId = ExtractId(contact);
        await StepJsonAsync("contacts.find", async () =>
        {
            object id = Need(_contactId, "contact was not created");
            JsonElement? found = await _client.Contacts.FindAsync(id, _cancellationToken).ConfigureAwait(false);
            if (!IdEquals(found, id))
            {
                throw new SmokeFailureException("find returned a different id");
            }

            return found;
        }).ConfigureAwait(false);
        await StepJsonAsync("contacts.find_by", async () =>
        {
            object id = Need(_contactId, "contact was not created");
            JsonElement? found = await _client.Contacts.FindByAsync(
                email: _email,
                cancellationToken: _cancellationToken).ConfigureAwait(false);
            if (!IdEquals(found, id))
            {
                throw new SmokeFailureException("find_by returned a different id");
            }

            return found;
        }).ConfigureAwait(false);
        await StepJsonAsync("contacts.create upsert", async () =>
        {
            object id = Need(_contactId, "contact was not created");
            JsonElement? updated = await _client.Contacts.CreateAsync(
                Attr(("id", id), ("email", _email), ("name", updatedName)),
                _cancellationToken).ConfigureAwait(false);
            if (!IdEquals(updated, id))
            {
                throw new SmokeFailureException("upsert returned a different id");
            }

            if (!string.Equals(StringProperty(updated, "name"), updatedName, StringComparison.Ordinal))
            {
                throw new SmokeFailureException("upsert did not return the new name");
            }

            JsonElement? found = await _client.Contacts.FindByAsync(
                email: _email,
                cancellationToken: _cancellationToken).ConfigureAwait(false);
            if (!IdEquals(found, id))
            {
                throw new SmokeFailureException("find_by after upsert returned a different id");
            }

            if (!string.Equals(StringProperty(found, "name"), updatedName, StringComparison.Ordinal))
            {
                throw new SmokeFailureException("find_by after upsert did not return the new name");
            }

            return updated;
        }).ConfigureAwait(false);
    }

    private async Task CheckPaginationAsync()
    {
        Page? page = await StepPageAsync(
            "contacts.list",
            () => _client.Contacts.ListAsync(Attr(("per_page", 2)), _cancellationToken)).ConfigureAwait(false);
        if (page is null)
        {
            RecordSkip("contacts.list next_page", "contacts.list failed");
            return;
        }

        if (!page.HasNextPage)
        {
            RecordSkip("contacts.list next_page", "there is no next page");
            return;
        }

        await StepActionAsync("contacts.list next_page", async () =>
        {
            Page? following = await page.NextPageAsync(_cancellationToken).ConfigureAwait(false);
            if (following is null)
            {
                throw new SmokeFailureException("next_page did not return a page");
            }

            if (following.Count == 0 || following[0].ValueKind == JsonValueKind.Null)
            {
                throw new SmokeFailureException("next page is empty");
            }

            if (page.Count == 0)
            {
                throw new SmokeFailureException("the current page is empty");
            }

            object? firstPageId = ExtractId(page[0]);
            object? nextPageId = ExtractId(following[0]);
            if (IdsEqual(nextPageId, firstPageId))
            {
                throw new SmokeFailureException("next page starts with the same contact id");
            }

            object? firstAutoPagingId = null;
            bool sawNextPage = false;
            int yielded = 0;
            await using (IAsyncEnumerator<JsonElement> enumerator =
                page.AutoPagingAsync(_cancellationToken).GetAsyncEnumerator(_cancellationToken))
            {
                while (await enumerator.MoveNextAsync().ConfigureAwait(false))
                {
                    object? recordId = ExtractId(enumerator.Current);
                    if (yielded == 0)
                    {
                        firstAutoPagingId = recordId;
                    }

                    yielded++;
                    if (yielded == page.Count + 1)
                    {
                        if (!IdsEqual(recordId, nextPageId))
                        {
                            throw new SmokeFailureException("auto paging did not continue on the next page");
                        }

                        sawNextPage = true;
                        break;
                    }
                }
            }

            if (yielded == 0 || !IdsEqual(firstAutoPagingId, firstPageId))
            {
                throw new SmokeFailureException("auto paging did not start on the current page");
            }

            if (!sawNextPage)
            {
                throw new SmokeFailureException("auto paging did not continue on the next page");
            }
        }).ConfigureAwait(false);
    }

    private async Task CheckEventAsync()
    {
        await StepJsonAsync("events.track", () =>
        {
            _ = Need(_contactId, "contact was not created");
            return _client.Events.TrackAsync(
                Attr(("event_name", $"gist_api smoke {Name("event")}"), ("email", _email)),
                _cancellationToken);
        }).ConfigureAwait(false);
    }

    private async Task CheckConversationsAsync()
    {
        JsonElement? conversation = await StepJsonAsync("conversations.create", () =>
        {
            _ = Need(_contactId, "contact was not created");
            return _client.Conversations.CreateAsync(
                Attr(("from", Attr(("email", _email))), ("body", "Smoke test")),
                _cancellationToken);
        }).ConfigureAwait(false);
        _conversationId = ExtractId(conversation);
        await CheckConversationActionsAsync().ConfigureAwait(false);
        await CheckConversationMessagesAsync().ConfigureAwait(false);
    }

    private async Task CheckConversationActionsAsync()
    {
        await StepJsonAsync("conversations.reply", () =>
        {
            object id = ConversationIdRequired();
            object teammateId = TeammateIdRequired();
            return _client.Conversations.ReplyAsync(
                id,
                Attr(
                    ("message_type", "reply"),
                    ("from", Attr(("type", "teammate"), ("teammate_id", teammateId))),
                    ("body", "Smoke reply")),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync("conversations.note", () =>
        {
            object teammateId = TeammateIdRequired();
            object id = ConversationIdRequired();
            return _client.Conversations.ReplyAsync(
                id,
                Attr(
                    ("message_type", "note"),
                    ("from", Attr(("type", "teammate"), ("teammate_id", teammateId))),
                    ("body", "Smoke note")),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync("conversations.assign", () =>
        {
            object id = ConversationIdRequired();
            object teammateId = TeammateIdRequired();
            return _client.Conversations.AssignAsync(
                id,
                Attr(("teammate_id", teammateId), ("assignee_id", teammateId), ("assignee_type", "teammate")),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync("conversations.unassign", () =>
        {
            object id = ConversationIdRequired();
            object teammateId = TeammateIdRequired();
            return _client.Conversations.UnassignAsync(
                id,
                Attr(("teammate_id", teammateId)),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync("conversations.update close", () =>
        {
            object id = ConversationIdRequired();
            object teammateId = TeammateIdRequired();
            return _client.Conversations.UpdateAsync(
                id,
                Attr(("state", "closed"), ("teammate_id", teammateId)),
                _cancellationToken);
        }).ConfigureAwait(false);
    }

    private async Task CheckConversationMessagesAsync()
    {
        await StepActionAsync("conversations.messages", async () =>
        {
            object id = ConversationIdRequired();
            Page page = await _client.Conversations.MessagesAsync(
                id,
                Attr(("with_notes", true)),
                _cancellationToken).ConfigureAwait(false);
            List<JsonElement> records = page.Records.ToList();
            if (records.Count < 3)
            {
                throw new SmokeFailureException($"expected at least 3 messages, got {records.Count}");
            }

            _messageId = ExtractId(records[0]);
        }).ConfigureAwait(false);
        await StepJsonAsync("conversations.tag", async () =>
        {
            object id = ConversationIdRequired();
            object messageId = MessageIdRequired();
            string tagName = Name("conversation-tag");
            JsonElement? conversation = await _client.Conversations.TagAsync(
                id,
                Attr(("message_id", messageId), ("tags", tagName)),
                _cancellationToken).ConfigureAwait(false);
            bool found = false;
            object? tagId = null;
            if (conversation is JsonElement body
                && body.ValueKind == JsonValueKind.Object
                && body.TryGetProperty("tags", out JsonElement tags)
                && tags.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement tag in tags.EnumerateArray())
                {
                    if (string.Equals(StringProperty(tag, "name"), tagName, StringComparison.Ordinal))
                    {
                        found = true;
                        tagId = ExtractId(tag);
                        break;
                    }
                }
            }

            if (!found)
            {
                throw new SmokeFailureException("tag is missing from the conversation");
            }

            _conversationTagId = tagId;
            return conversation;
        }).ConfigureAwait(false);
        await StepJsonAsync("conversations.untag", () =>
        {
            object tagId = Need(_conversationTagId, "the conversation was not tagged");
            object id = ConversationIdRequired();
            object messageId = MessageIdRequired();
            return _client.Conversations.UntagAsync(
                id,
                Attr(("message_id", messageId), ("tag_id", tagId)),
                _cancellationToken);
        }).ConfigureAwait(false);
    }

    private async Task CheckMoreAsync()
    {
        await CheckWorkspaceAsync().ConfigureAwait(false);
        await CheckCompaniesAsync().ConfigureAwait(false);
        await CheckNotesAsync().ConfigureAwait(false);
        await CheckDealsAsync().ConfigureAwait(false);
        await CheckAssetsAsync().ConfigureAwait(false);
        await CheckHelpCenterAsync().ConfigureAwait(false);
        await CheckNewsAsync().ConfigureAwait(false);
        await CheckEcommerceAsync().ConfigureAwait(false);
        await CheckSearchAsync().ConfigureAwait(false);
        await CheckLookupsAsync().ConfigureAwait(false);
    }

    private async Task CheckWorkspaceAsync()
    {
        await StepJsonAsync("token_info", async () =>
        {
            JsonElement? info = await _client.TokenInfoAsync(_cancellationToken).ConfigureAwait(false);
            if (!HasNonEmptyWorkspaceId(info))
            {
                throw new SmokeFailureException("token_info has no workspace_id");
            }

            return info;
        }).ConfigureAwait(false);
        await StepListAsync(
            "company_properties.list",
            () => _client.CompanyProperties.ListAsync(_cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckCompaniesAsync()
    {
        string externalId = Name("company");
        string companyName = $"Smoke Co {Name("company")}";
        string updatedName = $"Smoke Co 2 {Name("company")}";
        string domain = $"{Name("company")}.example.com";
        JsonElement? company = await StepJsonAsync(
            "companies.create",
            () => _client.Companies.CreateAsync(
                Attr(("external_id", externalId), ("name", companyName), ("domain", domain)),
                _cancellationToken)).ConfigureAwait(false);
        _companyId = ExtractId(company);
        await StepJsonAsync(
            "companies.find",
            () => _client.Companies.FindAsync(CompanyIdRequired(), _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync("companies.find_by", async () =>
        {
            JsonElement? found = await _client.Companies.FindByAsync(
                externalId: externalId,
                cancellationToken: _cancellationToken).ConfigureAwait(false);
            if (!IdEquals(found, CompanyIdRequired()))
            {
                throw new SmokeFailureException("find_by returned a different id");
            }

            return found;
        }).ConfigureAwait(false);
        await StepJsonAsync("companies.update", async () =>
        {
            object id = CompanyIdRequired();
            JsonElement? updated = await _client.Companies.UpdateAsync(
                id,
                Attr(("name", updatedName)),
                _cancellationToken).ConfigureAwait(false);
            if (!string.Equals(StringProperty(updated, "name"), updatedName, StringComparison.Ordinal))
            {
                throw new SmokeFailureException("update did not return the new name");
            }

            return updated;
        }).ConfigureAwait(false);
        await StepListAsync(
            "companies.list",
            () => _client.Companies.ListAsync(Attr(("per_page", 5)), _cancellationToken)).ConfigureAwait(false);
        await CheckContactCompaniesAsync().ConfigureAwait(false);
    }

    private async Task CheckContactCompaniesAsync()
    {
        await StepJsonAsync("contacts.add_company", () =>
        {
            object contactId = ContactIdRequired();
            object companyId = CompanyIdRequired();
            return _client.Contacts.AddCompanyAsync(
                contactId,
                Attr(("id", companyId)),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepActionAsync("contacts.companies", async () =>
        {
            object contactId = ContactIdRequired();
            Page page = await _client.Contacts.CompaniesAsync(contactId, _cancellationToken).ConfigureAwait(false);
            List<JsonElement> companies = page.Records.ToList();
            object companyId = CompanyIdRequired();
            if (!companies.Any(company => IdEquals(company, companyId)))
            {
                throw new SmokeFailureException("the contact's companies don't include the smoke company");
            }
        }).ConfigureAwait(false);
        await StepActionAsync("companies.contacts", async () =>
        {
            object companyId = CompanyIdRequired();
            Page page = await _client.Companies.ContactsAsync(companyId, cancellationToken: _cancellationToken).ConfigureAwait(false);
            List<JsonElement> contacts = page.Records.ToList();
            object contactId = ContactIdRequired();
            if (!contacts.Any(contact => IdEquals(contact, contactId)))
            {
                throw new SmokeFailureException("the company's contacts don't include the smoke contact");
            }
        }).ConfigureAwait(false);
        await StepJsonAsync("contacts.remove_company", () =>
        {
            object contactId = ContactIdRequired();
            object companyId = CompanyIdRequired();
            return _client.Contacts.RemoveCompanyAsync(contactId, companyId, _cancellationToken);
        }).ConfigureAwait(false);
    }

    private async Task CheckNotesAsync()
    {
        await CheckNotesOnAsync("contact_notes", _client.ContactNotes, ContactIdRequired).ConfigureAwait(false);
        await CheckNotesOnAsync("company_notes", _client.CompanyNotes, CompanyIdRequired).ConfigureAwait(false);
    }

    private async Task CheckNotesOnAsync(string name, NotesResource notes, Func<object> parentId)
    {
        JsonElement? note = await StepJsonAsync($"{name}.create", () =>
        {
            object parent = parentId();
            object teammateId = TeammateIdRequired();
            return notes.CreateAsync(
                parent,
                Attr(("content", "Smoke note"), ("author_id", teammateId)),
                _cancellationToken);
        }).ConfigureAwait(false);
        object? noteId = ExtractId(note);
        await StepJsonAsync($"{name}.find", () =>
        {
            object parent = parentId();
            object id = Need(noteId, "note was not created");
            return notes.FindAsync(parent, id, _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync($"{name}.update", () =>
        {
            object parent = parentId();
            object id = Need(noteId, "note was not created");
            return notes.UpdateAsync(parent, id, Attr(("content", "Smoke note 2")), _cancellationToken);
        }).ConfigureAwait(false);
        await StepListAsync($"{name}.list", () =>
        {
            object parent = parentId();
            return notes.ListAsync(parent, cancellationToken: _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync($"{name}.delete", () =>
        {
            object parent = parentId();
            object id = Need(noteId, "note was not created");
            return notes.DeleteAsync(parent, id, _cancellationToken);
        }).ConfigureAwait(false);
    }

    private async Task CheckDealsAsync()
    {
        string pipelineName = $"Smoke {Name("pipeline")}";
        JsonElement? pipeline = await StepJsonAsync("pipelines.create", () =>
            _client.Pipelines.CreateAsync(
                Attr(
                    ("name", pipelineName),
                    ("stages", new object?[] { Attr(("name", "Lead"), ("probability", 10)) })),
                _cancellationToken)).ConfigureAwait(false);
        object? pipelineId = ExtractId(pipeline);
        await StepJsonAsync(
            "pipelines.find",
            () => _client.Pipelines.FindAsync(Need(pipelineId, "pipeline was not created"), _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync("pipelines.update", () =>
        {
            object id = Need(pipelineId, "pipeline was not created");
            return _client.Pipelines.UpdateAsync(id, Attr(("name", $"{pipelineName} 2")), _cancellationToken);
        }).ConfigureAwait(false);
        await StepListAsync("pipelines.list", () => _client.Pipelines.ListAsync(_cancellationToken)).ConfigureAwait(false);
        object? stageId = await CheckStagesAsync(pipelineId).ConfigureAwait(false);
        await CheckDealRecordsAsync(pipelineId, stageId).ConfigureAwait(false);
        await StepJsonAsync("stages.delete", () =>
        {
            object pipelineIdValue = Need(pipelineId, "pipeline was not created");
            object stageIdValue = Need(stageId, "stage was not created");
            return _client.Stages.DeleteAsync(pipelineIdValue, stageIdValue, _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync(
            "pipelines.delete",
            () => _client.Pipelines.DeleteAsync(Need(pipelineId, "pipeline was not created"), _cancellationToken)).ConfigureAwait(false);
    }

    private async Task<object?> CheckStagesAsync(object? pipelineId)
    {
        JsonElement? stage = await StepJsonAsync("stages.create", () =>
        {
            object pipelineIdValue = Need(pipelineId, "pipeline was not created");
            return _client.Stages.CreateAsync(
                pipelineIdValue,
                Attr(("name", $"Demo {Name("stage")}"), ("probability", 50)),
                _cancellationToken);
        }).ConfigureAwait(false);
        object? stageId = ExtractId(stage);
        await StepJsonAsync("stages.find", () =>
        {
            object stageIdValue = Need(stageId, "stage was not created");
            return _client.Stages.FindAsync(pipelineId, stageIdValue, _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync("stages.update", () =>
        {
            object stageIdValue = Need(stageId, "stage was not created");
            return _client.Stages.UpdateAsync(
                pipelineId,
                stageIdValue,
                Attr(("name", $"Demo 2 {Name("stage")}")),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepListAsync(
            "stages.list",
            () => _client.Stages.ListAsync(Need(pipelineId, "pipeline was not created"), _cancellationToken)).ConfigureAwait(false);
        return stageId;
    }

    private async Task CheckDealRecordsAsync(object? pipelineId, object? stageId)
    {
        string externalId = Name("deal");
        JsonElement? deal = await StepJsonAsync("deals.create", () =>
        {
            _ = Need(pipelineId, "pipeline was not created");
            object stageIdValue = Need(stageId, "no stage");
            return _client.Deals.CreateAsync(
                Attr(
                    ("external_id", externalId),
                    ("name", $"Smoke deal {Name("deal")}"),
                    ("stage_id", stageIdValue)),
                _cancellationToken);
        }).ConfigureAwait(false);
        object? dealId = ExtractId(deal);
        await StepJsonAsync("deals.find_by", async () =>
        {
            JsonElement? found = await _client.Deals.FindByAsync(externalId, _cancellationToken).ConfigureAwait(false);
            if (!IdEquals(found, Need(dealId, "deal was not created")))
            {
                throw new SmokeFailureException("find_by returned a different id");
            }

            return found;
        }).ConfigureAwait(false);
        await StepJsonAsync(
            "deals.find",
            () => _client.Deals.FindAsync(Need(dealId, "deal was not created"), _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync("deals.update", () =>
        {
            object id = Need(dealId, "deal was not created");
            return _client.Deals.UpdateAsync(id, Attr(("name", $"Smoke deal 2 {Name("deal")}")), _cancellationToken);
        }).ConfigureAwait(false);
        await StepListAsync(
            "deals.list",
            () => _client.Deals.ListAsync(Attr(("pipeline_id", pipelineId)), _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "deals.delete",
            () => _client.Deals.DeleteAsync(Need(dealId, "deal was not created"), _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckAssetsAsync()
    {
        await StepJsonAsync("assets.upload", async () =>
        {
            using var stream = new MemoryStream(PngBytes, writable: false);
            JsonElement? asset = await _client.Assets.UploadAsync(
                stream,
                filename: "smoke.png",
                contentType: "image/png",
                cancellationToken: _cancellationToken).ConfigureAwait(false);
            string? url = StringProperty(asset, "url");
            if (url is null || !url.StartsWith("https://", StringComparison.Ordinal))
            {
                throw new SmokeFailureException("upload returned no https url");
            }

            return asset;
        }).ConfigureAwait(false);
    }

    private async Task CheckHelpCenterAsync()
    {
        JsonElement? collection = await StepJsonAsync("collections.create", () =>
            _client.Collections.CreateAsync(
                Attr((
                    "translations",
                    new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["en"] = Attr(("name", $"Smoke {Name("collection")}")),
                    })),
                _cancellationToken)).ConfigureAwait(false);
        object? collectionId = ExtractId(collection);
        await StepJsonAsync(
            "collections.find",
            () => _client.Collections.FindAsync(
                Need(collectionId, "collection was not created"),
                _cancellationToken)).ConfigureAwait(false);
        RecordSkip("collections.update", CollectionsUpdateSkipReason);
        await StepListAsync(
            "collections.list",
            () => _client.Collections.ListAsync(cancellationToken: _cancellationToken)).ConfigureAwait(false);
        await CheckArticlesAsync(collectionId).ConfigureAwait(false);
        await StepJsonAsync(
            "collections.delete",
            () => _client.Collections.DeleteAsync(
                Need(collectionId, "collection was not created"),
                _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckArticlesAsync(object? collectionId)
    {
        Dictionary<string, object?> Translation(string title) => new(StringComparer.Ordinal)
        {
            ["en"] = Attr(
                ("title", title),
                ("description", "Smoke"),
                ("html_text", "<p>Smoke test</p>"),
                ("status", "draft"),
                ("author_id", TeammateIdRequired())),
        };

        JsonElement? article = await StepJsonAsync("articles.create", () =>
        {
            object parentId = Need(collectionId, "collection was not created");
            return _client.Articles.CreateAsync(
                Attr(
                    ("parent_id", parentId),
                    ("translations", Translation($"Smoke article {Name("article")}"))),
                _cancellationToken);
        }).ConfigureAwait(false);
        object? articleId = ExtractId(article);
        await StepJsonAsync(
            "articles.find",
            () => _client.Articles.FindAsync(Need(articleId, "article was not created"), _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync("articles.update", () =>
        {
            object id = Need(articleId, "article was not created");
            return _client.Articles.UpdateAsync(
                id,
                Attr(("translations", Translation($"Smoke article {Name("article")} 2"))),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepListAsync(
            "articles.list",
            () => _client.Articles.ListAsync(cancellationToken: _cancellationToken)).ConfigureAwait(false);
        await StepListAsync(
            "articles.search",
            () => _client.Articles.SearchAsync(Attr(("search_text", "smoke")), _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync("articles.settings", () => _client.Articles.SettingsAsync(_cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "articles.delete",
            () => _client.Articles.DeleteAsync(Need(articleId, "article was not created"), _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckNewsAsync()
    {
        List<JsonElement>? centers = await StepListAsync(
            "news_centers.list",
            () => _client.NewsCenters.ListAsync(_cancellationToken)).ConfigureAwait(false);
        if (centers is null || centers.Count == 0)
        {
            RecordSkip("news_items", "there is no news center");
            return;
        }

        object? centerId = ExtractId(centers[0]);
        await StepJsonAsync(
            "news_centers.find",
            () => _client.NewsCenters.FindAsync(centerId, _cancellationToken)).ConfigureAwait(false);
        JsonElement? item = await StepJsonAsync("news_items.create", () =>
            _client.NewsItems.CreateAsync(
                centerId,
                Attr(
                    ("author_id", TeammateIdRequired()),
                    ("status", "draft"),
                    ("translations", new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["en"] = Attr(
                            ("title", $"Smoke {Name("news-item")}"),
                            ("content", "<p>Smoke</p>")),
                    })),
                _cancellationToken)).ConfigureAwait(false);
        object? itemId = ExtractId(item);
        await StepJsonAsync(
            "news_items.find",
            () => _client.NewsItems.FindAsync(
                centerId,
                Need(itemId, "news item was not created"),
                _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync("news_items.update", () =>
        {
            object id = Need(itemId, "news item was not created");
            return _client.NewsItems.UpdateAsync(
                centerId,
                id,
                Attr(("translations", new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["en"] = Attr(
                        ("title", $"Smoke {Name("news-item")} 2"),
                        ("content", "<p>Smoke</p>")),
                })),
                _cancellationToken);
        }).ConfigureAwait(false);
        await StepListAsync(
            "news_items.list",
            () => _client.NewsItems.ListAsync(centerId, cancellationToken: _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "news_items.delete",
            () => _client.NewsItems.DeleteAsync(
                centerId,
                Need(itemId, "news item was not created"),
                _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckEcommerceAsync()
    {
        string storeName = Name("store");
        object? storeId = await SmokeStoreIdAsync(storeName).ConfigureAwait(false);
        if (storeId is null)
        {
            RecordSkip("ecommerce", "no smoke store");
            return;
        }

        await StepJsonAsync(
            "ecommerce.stores.find",
            () => _client.Ecommerce.Stores.FindAsync(storeId, _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.stores.update",
            () => _client.Ecommerce.Stores.UpdateAsync(
                storeId,
                Attr(("name", storeName)),
                _cancellationToken)).ConfigureAwait(false);
        string customerId = await CheckEcommerceCustomerAsync(storeId).ConfigureAwait(false);
        string productId = await CheckEcommerceCatalogAsync(storeId).ConfigureAwait(false);
        await CheckEcommerceCartAndOrderAsync(storeId, customerId, productId).ConfigureAwait(false);
    }

    private async Task<object?> SmokeStoreIdAsync(string storeName)
    {
        List<JsonElement>? stores = await StepListAsync(
            "ecommerce.stores.list",
            () => _client.Ecommerce.Stores.ListAsync(_cancellationToken)).ConfigureAwait(false);
        if (stores is null)
        {
            return null;
        }

        foreach (JsonElement store in stores)
        {
            if (string.Equals(StringProperty(store, "name"), storeName, StringComparison.Ordinal))
            {
                return ExtractId(store, "store_id");
            }
        }

        JsonElement? created = await StepJsonAsync("ecommerce.stores.create", () =>
            _client.Ecommerce.Stores.CreateAsync(
                Attr(
                    ("name", storeName),
                    ("domain", $"https://{Name("store")}.example.com"),
                    ("currency_code", "USD")),
                _cancellationToken)).ConfigureAwait(false);
        return ExtractId(created, "store_id");
    }

    private async Task<string> CheckEcommerceCustomerAsync(object storeId)
    {
        string customerId = Name("customer");
        // Ecommerce validates mail delivery domains. Keep ordinary contacts on example.com.
        string email = $"{Name("customer")}@mailinator.com";
        await StepJsonAsync("ecommerce.customers.create", () =>
            _client.Ecommerce.Customers.CreateAsync(
                storeId,
                Attr(("customer_id", customerId), ("email_address", email), ("first_name", "Smoke")),
                _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.customers.find",
            () => _client.Ecommerce.Customers.FindAsync(storeId, customerId, _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.customers.update",
            () => _client.Ecommerce.Customers.UpdateAsync(
                storeId,
                customerId,
                Attr(("last_name", "Test")),
                _cancellationToken)).ConfigureAwait(false);
        return customerId;
    }

    private async Task<string> CheckEcommerceCatalogAsync(object storeId)
    {
        string categoryId = Name("category");
        await StepJsonAsync("ecommerce.categories.create", () =>
            _client.Ecommerce.Categories.CreateAsync(
                storeId,
                Attr(("category_id", categoryId), ("name", $"Smoke {Name("category")}")),
                _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.categories.find",
            () => _client.Ecommerce.Categories.FindAsync(storeId, categoryId, _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.categories.update",
            () => _client.Ecommerce.Categories.UpdateAsync(
                storeId,
                categoryId,
                Attr(("name", $"Smoke {Name("category")} 2")),
                _cancellationToken)).ConfigureAwait(false);
        string productId = Name("product");
        await StepJsonAsync("ecommerce.products.create", () =>
            _client.Ecommerce.Products.CreateAsync(
                storeId,
                Attr(
                    ("product_id", productId),
                    ("title", $"Smoke product {Name("product")}"),
                    ("price", 1000)),
                _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.products.find",
            () => _client.Ecommerce.Products.FindAsync(storeId, productId, _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.products.update",
            () => _client.Ecommerce.Products.UpdateAsync(
                storeId,
                productId,
                Attr(("title", $"Smoke product 2 {Name("product")}")),
                _cancellationToken)).ConfigureAwait(false);
        await CheckEcommerceVariantAsync(storeId, productId).ConfigureAwait(false);
        return productId;
    }

    private async Task CheckEcommerceVariantAsync(object storeId, string productId)
    {
        string variantId = Name("variant");
        await StepJsonAsync("ecommerce.variants.create", () =>
            _client.Ecommerce.Variants.CreateAsync(
                storeId,
                productId,
                Attr(
                    ("product_variant_id", variantId),
                    ("title", $"Smoke variant {Name("variant")}"),
                    ("price", 1000)),
                _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.variants.find",
            () => _client.Ecommerce.Variants.FindAsync(storeId, productId, variantId, _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.variants.update",
            () => _client.Ecommerce.Variants.UpdateAsync(
                storeId,
                productId,
                variantId,
                Attr(("title", $"Smoke variant 2 {Name("variant")}")),
                _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckEcommerceCartAndOrderAsync(object storeId, string customerId, string productId)
    {
        var lineItems = new object?[]
        {
            Attr(
                ("product_id", productId),
                ("product_variant_id", Name("variant")),
                ("quantity", 1),
                ("price", 1000)),
        };
        await StepJsonAsync("ecommerce.carts.create", () =>
            _client.Ecommerce.Carts.CreateAsync(
                storeId,
                customerId,
                Attr(
                    ("currency_code", "USD"),
                    ("order_total", 1000),
                    ("line_items", lineItems),
                    ("checkout_url", $"https://{Name("checkout")}.example.com/cart")),
                _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.carts.delete",
            () => _client.Ecommerce.Carts.DeleteAsync(storeId, customerId, _cancellationToken)).ConfigureAwait(false);
        string orderId = Name("order");
        string processedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        await StepJsonAsync("ecommerce.orders.create", () =>
            _client.Ecommerce.Orders.CreateAsync(
                storeId,
                Attr(
                    ("order_id", orderId),
                    ("customer_id", customerId),
                    ("currency_code", "USD"),
                    ("order_total", 1000),
                    ("financial_status", "pending"),
                    ("line_items", lineItems),
                    ("processed_at", processedAt)),
                _cancellationToken)).ConfigureAwait(false);
        await StepJsonAsync(
            "ecommerce.orders.update",
            () => _client.Ecommerce.Orders.UpdateAsync(
                storeId,
                orderId,
                Attr(("financial_status", "paid"), ("line_items", lineItems)),
                _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckSearchAsync()
    {
        var filterQuery = new object?[]
        {
            Attr(("criteria", new object?[]
            {
                Attr(
                    ("key", "state"),
                    ("operator", "IN"),
                    ("value", new[] { "open", "closed" })),
            })),
        };
        Page? first = await StepPageAsync(
            "conversations.search",
            () => _client.Conversations.SearchAsync(
                filterQuery,
                Attr(("per_page", 1)),
                _cancellationToken)).ConfigureAwait(false);
        if (first is null)
        {
            RecordSkip("conversations.search next_page", "search failed");
            return;
        }

        if (!first.HasNextPage)
        {
            RecordSkip("conversations.search next_page", "there is no next page");
            return;
        }

        await StepActionAsync("conversations.search next_page", async () =>
        {
            Page? following = await first.NextPageAsync(_cancellationToken).ConfigureAwait(false);
            if (following is null)
            {
                throw new SmokeFailureException("next_page did not return a page");
            }

            if (following.Count == 0 || following[0].ValueKind == JsonValueKind.Null)
            {
                throw new SmokeFailureException("next page is empty");
            }

            if (first.Count == 0)
            {
                throw new SmokeFailureException("the current page is empty");
            }

            if (IdEquals(following[0], ExtractId(first[0])))
            {
                throw new SmokeFailureException("next page starts with the same conversation");
            }
        }).ConfigureAwait(false);
    }

    private async Task CheckLookupsAsync()
    {
        await StepJsonAsync("teammates.find_by", async () =>
        {
            object? emailValue = Need(_teammateEmail, "no teammate email");
            string email = emailValue is string text ? text : emailValue.ToString() ?? string.Empty;
            JsonElement? found = await _client.Teammates.FindByAsync(email, _cancellationToken).ConfigureAwait(false);
            if (!IdEquals(found, TeammateIdRequired()))
            {
                throw new SmokeFailureException("find_by returned a different teammate");
            }

            return found;
        }).ConfigureAwait(false);
        List<JsonElement>? campaigns = await StepListAsync(
            "campaigns.list for unsubscribe",
            () => _client.Campaigns.ListAsync(cancellationToken: _cancellationToken)).ConfigureAwait(false);
        JsonElement? campaign = campaigns is { Count: > 0 } && campaigns[0].ValueKind != JsonValueKind.Null
            ? campaigns[0]
            : null;
        await StepJsonAsync("campaigns.subscribe", () =>
        {
            JsonElement record = CampaignRecord(campaign);
            object? id = ExtractId(record, "id");
            return _client.Campaigns.SubscribeAsync(id!, Attr(("email", _email)), _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync("campaigns.unsubscribe", () =>
        {
            JsonElement record = CampaignRecord(campaign);
            object? id = ExtractId(record, "id");
            return _client.Campaigns.UnsubscribeAsync(id!, Attr(("email", _email)), _cancellationToken);
        }).ConfigureAwait(false);
    }

    private async Task CheckTagsAsync()
    {
        string tagName = Name("tag");
        JsonElement? tag = await StepJsonAsync(
            "tags.create",
            () => _client.Tags.CreateAsync(tagName, _cancellationToken)).ConfigureAwait(false);
        _smokeTagId = ExtractId(tag);
        var contacts = new object?[] { Attr(("email", _email)) };
        await StepJsonAsync("tags.tag_contacts", () =>
        {
            _ = Need(_contactId, "contact was not created");
            _ = Need(_smokeTagId, "tag was not created");
            return _client.Tags.TagContactsAsync(tagName, contacts, cancellationToken: _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync("tags.untag_contacts", () =>
        {
            _ = Need(_contactId, "contact was not created");
            _ = Need(_smokeTagId, "tag was not created");
            return _client.Tags.UntagContactsAsync(tagName, contacts, cancellationToken: _cancellationToken);
        }).ConfigureAwait(false);
        await StepJsonAsync(
            "tags.delete",
            () => _client.Tags.DeleteAsync(Need(_smokeTagId, "tag was not created"), _cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckContactDeleteAsync()
    {
        JsonElement? deleted = await StepJsonAsync(
            "contacts.delete",
            () => _client.Contacts.DeleteAsync(Need(_contactId, "contact was not created"), _cancellationToken)).ConfigureAwait(false);
        if (deleted is null)
        {
            RecordSkip("contacts.find after delete", "contacts.delete did not succeed");
            return;
        }

        await ExpectErrorAsync<NotFoundException>("contacts.find after delete", async () =>
        {
            object? contactId = _contactId;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                await _client.Contacts.FindAsync(contactId!, _cancellationToken).ConfigureAwait(false);
                await _sleep(TimeSpan.FromSeconds(2), _cancellationToken).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);
    }

    private async Task CheckErrorsAsync()
    {
        await ExpectErrorAsync<AuthenticationException>("bad access token", async () =>
        {
            using GistClient badClient = _badTokenClientFactory is null
                ? new GistClient("bad")
                : _badTokenClientFactory();
            await badClient.Teammates.ListAsync(_cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
        await ExpectErrorAsync<ConnectionException>("unreachable base_url", async () =>
        {
            using GistClient unreachableClient = _unreachableClientFactory is null
                ? new GistClient("x", new GistClientOptions
                {
                    BaseUrl = "http://127.0.0.1:1",
                    MaxRetries = 0,
                    OpenTimeout = TimeSpan.FromSeconds(1),
                })
                : _unreachableClientFactory();
            await unreachableClient.Teammates.ListAsync(_cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    private async Task<object?> FindFirstAsync(
        string name,
        List<JsonElement>? records,
        Func<object, Task<JsonElement?>> find)
    {
        if (records is null)
        {
            RecordSkip($"{name}.find", $"{name}.list failed");
            return null;
        }

        if (records.Count == 0)
        {
            RecordSkip($"{name}.find", "the list is empty");
            return null;
        }

        object? id = ExtractId(records[0]);
        await StepJsonAsync($"{name}.find", () => find(id!)).ConfigureAwait(false);
        return id;
    }

    private async Task ListAndFindAsync(
        string name,
        Func<Task<Page>> list,
        Func<object, Task<JsonElement?>> find)
    {
        List<JsonElement>? records = await StepListAsync($"{name}.list", list).ConfigureAwait(false);
        await FindFirstAsync(name, records, find).ConfigureAwait(false);
    }

    private async Task<TException?> ExpectErrorAsync<TException>(string name, Func<Task> action)
        where TException : Exception
    {
        await StepActionAsync(name, async () =>
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (TException)
            {
                return;
            }

            throw new SmokeFailureException($"expected {typeof(TException).Name} to be raised");
        }).ConfigureAwait(false);
        return null;
    }

    private async Task StepActionAsync(string name, Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
            RecordPass(name);
        }
        catch (SmokeSkipException exception)
        {
            RecordSkip(name, exception.Message);
        }
        catch (Exception exception)
        {
            RecordFailure(name, exception);
        }
    }

    private async Task<JsonElement?> StepJsonAsync(string name, Func<Task<JsonElement?>> action)
    {
        try
        {
            JsonElement? result = await action().ConfigureAwait(false);
            RecordPass(name);
            return result;
        }
        catch (SmokeSkipException exception)
        {
            RecordSkip(name, exception.Message);
            return null;
        }
        catch (Exception exception)
        {
            RecordFailure(name, exception);
            return null;
        }
    }

    private async Task<Page?> StepPageAsync(string name, Func<Task<Page>> action)
    {
        try
        {
            Page result = await action().ConfigureAwait(false);
            RecordPass(name);
            return result;
        }
        catch (SmokeSkipException exception)
        {
            RecordSkip(name, exception.Message);
            return null;
        }
        catch (Exception exception)
        {
            RecordFailure(name, exception);
            return null;
        }
    }

    private async Task<List<JsonElement>?> StepListAsync(string name, Func<Task<Page>> action)
    {
        Page? page = await StepPageAsync(name, action).ConfigureAwait(false);
        return page?.Records.ToList();
    }

    private void RecordPass(string name)
    {
        _passed++;
        _output.WriteLine($"PASS {name}");
    }

    private void RecordSkip(string name, string reason)
    {
        _skips.Add((name, reason));
        _output.WriteLine($"SKIP {name}: {SmokeText.Sanitize(reason)}");
    }

    private void RecordFailure(string name, Exception exception)
    {
        _failures++;
        string reason = exception is SmokeFailureException
            ? SmokeText.Sanitize(exception.Message)
            : SmokeText.ExceptionLabel(exception);
        _output.WriteLine($"FAIL {name}: {SmokeText.Sanitize(reason)}");
    }

    private static object Need(object? value, string reason)
    {
        if (value is null)
        {
            throw new SmokeSkipException(reason);
        }

        return value;
    }

    private static JsonElement CampaignRecord(JsonElement? campaign)
    {
        if (campaign is JsonElement record && record.ValueKind != JsonValueKind.Null)
        {
            return record;
        }

        throw new SmokeSkipException("no campaign");
    }

    private object ContactIdRequired() => Need(_contactId, "contact was not created");

    private object CompanyIdRequired() => Need(_companyId, "company was not created");

    private object ConversationIdRequired() => Need(_conversationId, "conversation was not created");

    private object TeammateIdRequired() => Need(_teammateId, "no teammate is available");

    private object MessageIdRequired() => Need(_messageId, "no message is available");

    private string Name(string suffix) => $"gist-dotnet-{_runId}-{suffix}";

    private static string NewRunId()
    {
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string random = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        return $"{timestamp:x}{random}";
    }

    private static Dictionary<string, object?> Attr(params (string Key, object? Value)[] pairs)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach ((string key, object? value) in pairs)
        {
            result[key] = value;
        }

        return result;
    }

    private static object? ExtractId(JsonElement? element, string property = "id")
    {
        if (element is not JsonElement value || value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!value.TryGetProperty(property, out JsonElement id))
        {
            return null;
        }

        return id.ValueKind switch
        {
            JsonValueKind.String => id.GetString(),
            JsonValueKind.Number when id.TryGetInt64(out long number) => number,
            _ => null,
        };
    }

    private static bool IdEquals(JsonElement? element, object? expected, string property = "id")
    {
        object? actual = ExtractId(element, property);
        return IdsEqual(actual, expected);
    }

    private static bool IdsEqual(object? actual, object? expected)
    {
        if (actual is null || expected is null)
        {
            return actual is null && expected is null;
        }

        if (actual is string actualString && expected is string expectedString)
        {
            return string.Equals(actualString, expectedString, StringComparison.Ordinal);
        }

        if (actual is long actualNumber && expected is long expectedNumber)
        {
            return actualNumber == expectedNumber;
        }

        if (actual is long actualLong && expected is int expectedInt)
        {
            return actualLong == expectedInt;
        }

        if (actual is int actualInt && expected is long expectedLong)
        {
            return actualInt == expectedLong;
        }

        return false;
    }

    private static string? StringProperty(JsonElement? element, string property)
    {
        if (element is not JsonElement value
            || value.ValueKind != JsonValueKind.Object
            || !value.TryGetProperty(property, out JsonElement propertyValue)
            || propertyValue.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return propertyValue.GetString();
    }

    private static bool HasNonEmptyWorkspaceId(JsonElement? info)
    {
        if (info is not JsonElement value
            || value.ValueKind != JsonValueKind.Object
            || !value.TryGetProperty("workspace_id", out JsonElement workspace))
        {
            return false;
        }

        return workspace.ValueKind switch
        {
            JsonValueKind.String => !string.IsNullOrEmpty(workspace.GetString()),
            JsonValueKind.Null or JsonValueKind.Undefined => false,
            _ => true,
        };
    }
}
