using System.Collections;
using System.Text.Json;

namespace Gist.Api;

public sealed class TagsResource
{
    private readonly GistClient _client;

    internal TagsResource(GistClient client)
    {
        _client = client;
    }

    public Task<Page> ListAsync(
        IReadOnlyDictionary<string, object?>? query = null,
        CancellationToken cancellationToken = default)
        => _client.GetPageAsync("/tags", query, "tags", cancellationToken);

    public async Task<JsonElement?> CreateAsync(string? name, CancellationToken cancellationToken = default)
    {
        string validatedName = RequireName(name);
        var body = new Dictionary<string, object?> { ["name"] = validatedName };
        return await _client.PostAsync(
            "/tags",
            body,
            envelope: "tag",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> UpdateAsync(
        object id,
        string? name,
        CancellationToken cancellationToken = default)
    {
        _ = GistClient.RequireId(id);
        string validatedName = RequireName(name);
        var body = new Dictionary<string, object?> { ["id"] = id, ["name"] = validatedName };
        return await _client.PostAsync(
            "/tags",
            body,
            envelope: "tag",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> TagContactsAsync(
        string? name,
        object? contacts,
        object? id = null,
        CancellationToken cancellationToken = default)
    {
        string validatedName = RequireName(name);
        List<object?> validatedContacts = ValidateContacts(contacts);
        var body = new Dictionary<string, object?> { ["name"] = validatedName, ["contacts"] = validatedContacts };
        if (id is not null)
        {
            body["id"] = id;
        }

        return await _client.PostAsync(
            "/tags",
            body,
            envelope: "tag",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> UntagContactsAsync(
        string? name,
        object? contacts,
        object? id = null,
        CancellationToken cancellationToken = default)
    {
        string validatedName = RequireName(name);
        List<object?> validatedContacts = ValidateContacts(contacts);
        var untagging = new List<Dictionary<string, object?>>(validatedContacts.Count);
        foreach (object? contact in validatedContacts)
        {
            untagging.Add(CopyContactWithUntagTrue(contact!));
        }

        var body = new Dictionary<string, object?> { ["name"] = validatedName, ["contacts"] = untagging };
        if (id is not null)
        {
            body["id"] = id;
        }

        return await _client.PostAsync(
            "/tags",
            body,
            envelope: "tag",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task<JsonElement?> DeleteAsync(object id, CancellationToken cancellationToken = default)
    {
        string validatedId = GistClient.RequireId(id);
        return await _client.DeleteAsync(
            GistClient.BuildPath("tags", validatedId),
            envelope: "tag",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static string RequireName(string? name)
    {
        if (name is null || string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("name is required");
        }

        return name;
    }

    private static List<object?> ValidateContacts(object? contacts)
    {
        var items = new List<object?>();
        if (contacts is JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Array)
            {
                throw new ArgumentException("contacts must be a non-empty array");
            }

            foreach (JsonElement item in element.EnumerateArray())
            {
                items.Add(item.Clone());
            }
        }
        else if (contacts is IEnumerable enumerable and not string and not IDictionary)
        {
            foreach (object? item in enumerable)
            {
                items.Add(item);
            }
        }
        else
        {
            throw new ArgumentException("contacts must be a non-empty array");
        }

        if (items.Count == 0)
        {
            throw new ArgumentException("contacts must be a non-empty array");
        }

        foreach (object? item in items)
        {
            if (!IsMap(item))
            {
                throw new ArgumentException("each contact must be a map");
            }
        }

        return items;
    }

    private static bool IsMap(object? value)
        => value is IReadOnlyDictionary<string, object?>
            || value is IDictionary
            || value is JsonElement { ValueKind: JsonValueKind.Object };

    private static Dictionary<string, object?> CopyContactWithUntagTrue(object contact)
    {
        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (contact is IEnumerable<KeyValuePair<string, object?>> pairs)
        {
            foreach (KeyValuePair<string, object?> pair in pairs)
            {
                copy[pair.Key] = pair.Value;
            }
        }
        else if (contact is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                copy[entry.Key.ToString() ?? string.Empty] = entry.Value;
            }
        }
        else if (contact is JsonElement element && element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                copy[property.Name] = property.Value.Clone();
            }
        }

        copy["untag"] = true;
        return copy;
    }
}
