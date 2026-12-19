using System.Collections;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Gist.Api;

/// <summary>A single response page of list records and pagination metadata.</summary>
public sealed class Page : IReadOnlyList<JsonElement>
{
    private readonly GistTransport _transport;
    private readonly JsonElement[] _records;
    private readonly ReadOnlyCollection<JsonElement> _recordsView;
    private readonly IReadOnlyDictionary<string, JsonElement> _pages;
    private readonly string _recordsKey;
    private readonly HttpMethod _method;
    private readonly byte[]? _requestBody;

    internal Page(
        GistTransport transport,
        JsonElement? body,
        string recordsKey,
        HttpMethod method,
        byte[]? requestBody)
    {
        _transport = transport;
        _recordsKey = recordsKey;
        _method = method;
        _requestBody = requestBody;

        var records = new List<JsonElement>();
        var pages = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (body is JsonElement element && element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(recordsKey, out JsonElement rawRecords)
                && rawRecords.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement record in rawRecords.EnumerateArray())
                {
                    records.Add(record.Clone());
                }
            }

            JsonElement metadata = default;
            bool hasMetadata = false;
            if (element.TryGetProperty("pages", out JsonElement pagesElement)
                && pagesElement.ValueKind == JsonValueKind.Object)
            {
                metadata = pagesElement;
                hasMetadata = true;
            }
            else if (element.TryGetProperty("page", out JsonElement pageElement)
                && pageElement.ValueKind == JsonValueKind.Object)
            {
                metadata = pageElement;
                hasMetadata = true;
            }

            if (hasMetadata)
            {
                foreach (JsonProperty property in metadata.EnumerateObject())
                {
                    pages[property.Name] = property.Value.Clone();
                }
            }
        }

        _records = records.ToArray();
        _recordsView = Array.AsReadOnly(_records);
        _pages = new ReadOnlyDictionary<string, JsonElement>(pages);
    }

    /// <summary>Gets the immutable snapshot of records on this page.</summary>
    public IReadOnlyList<JsonElement> Records => _recordsView;

    /// <summary>Gets the number of records on this page.</summary>
    public int Count => _records.Length;

    /// <summary>Gets the pagination metadata map; <c>next</c> holds the next link when present.</summary>
    public IReadOnlyDictionary<string, JsonElement> Pages => _pages;

    /// <summary>Gets whether <see cref="Pages"/> contains a non-empty string <c>next</c> link.</summary>
    public bool HasNextPage => _pages.TryGetValue("next", out JsonElement next)
        && next.ValueKind == JsonValueKind.String
        && !next.ValueEquals(string.Empty);

    /// <summary>Gets the record at the specified index.</summary>
    public JsonElement this[int index] => _records[index];

    /// <summary>Fetches the next page through the server-provided link, or returns null when absent.</summary>
    public async Task<Page?> NextPageAsync(CancellationToken cancellationToken = default)
    {
        string? link = GetNextLink();
        if (link is null)
        {
            return null;
        }

        Page nextPage = await FetchNextPageAsync(link, cancellationToken).ConfigureAwait(false);
        return nextPage;
    }

    /// <summary>Yields records from this page and lazily follows subsequent page links.</summary>
    public async IAsyncEnumerable<JsonElement> AutoPagingAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Page page = this;
        var fetchedLinks = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            foreach (JsonElement record in page._records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return record;
            }

            string? link = page.GetNextLink();
            if (link is null || !fetchedLinks.Add(link))
            {
                yield break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            page = await page.FetchNextPageAsync(link, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Returns an enumerator over this page's records without performing I/O.</summary>
    public IEnumerator<JsonElement> GetEnumerator() => ((IEnumerable<JsonElement>)_recordsView).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public override string ToString() => $"Page(size={Count}, next_page={(HasNextPage ? "true" : "false")})";

    private async Task<Page> FetchNextPageAsync(string link, CancellationToken cancellationToken)
    {
        JsonElement? body = await _transport.FollowLinkAsync(
            link,
            _method,
            _requestBody,
            _recordsKey,
            cancellationToken).ConfigureAwait(false);
        return new Page(_transport, body, _recordsKey, _method, _requestBody);
    }

    private string? GetNextLink()
    {
        if (!_pages.TryGetValue("next", out JsonElement next) || next.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            string? link = next.GetString();
            return string.IsNullOrEmpty(link) ? null : link;
        }
        catch (InvalidOperationException)
        {
            throw new GistException("Invalid pagination link");
        }
    }
}
