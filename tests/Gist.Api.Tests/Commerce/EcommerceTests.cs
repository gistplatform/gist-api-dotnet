using System.Net;
using System.Text.Json;
using Gist.Api.Tests.TestSupport;

namespace Gist.Api.Tests.Commerce;

public sealed class EcommerceTests
{
    private static (GistClient Client, MockHttpHandler Handler, HttpClient HttpClient) Create()
        => TestClientFactory.Create();

    private static Dictionary<string, object?> Attrs(params (string Key, object? Value)[] pairs)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach ((string key, object? value) in pairs)
        {
            result[key] = value;
        }

        return result;
    }

    private static void AssertJson(string expected, JsonElement? actual)
    {
        Assert.True(actual.HasValue);
        Assert.Equal(expected, actual.Value.GetRawText());
    }

    private static async Task AssertArgumentError(Func<Task> action, string message, MockHttpHandler handler)
    {
        ArgumentException error = await Assert.ThrowsAsync<ArgumentException>(action);

        Assert.Equal(message, error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task NullStoreAttributesSendAnEmptyJsonObject()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, "{}");

        await client.Ecommerce.Stores.CreateAsync(null!);

        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal("{}", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.list")]
    [Trait("Case", "RES-148")]
    public async Task StoresListRequestsStoresAndReturnsPage()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_stores":[{"id":1,"name":"Shop"}],"pages":{}}""");

        Page page = await client.Ecommerce.Stores.ListAsync();

        int count = page.Count;
        Assert.Equal(1, count);
        Assert.Equal("""{"id":1,"name":"Shop"}""", Assert.Single(page.Records).GetRawText());
        Assert.Empty(page.Pages);
        Assert.False(page.HasNextPage);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores", request.Url);
        Assert.Null(request.Header("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.find")]
    [Trait("Case", "RES-149")]
    public async Task StoresFindFetchesStoreAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_store":{"id":1,"name":"Shop"}}""");

        JsonElement? store = await client.Ecommerce.Stores.FindAsync(1);

        AssertJson("""{"id":1,"name":"Shop"}""", store);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.find")]
    [Trait("Case", "RES-150")]
    public async Task StoresFindRejectsNullAndDotStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Stores.FindAsync(null),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Stores.FindAsync("."),
            "store_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.find")]
    [Trait("Case", "RES-151")]
    public async Task StoresFindPercentEncodesSlashesInStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_store":{"id":"s/1"}}""");

        JsonElement? store = await client.Ecommerce.Stores.FindAsync("s/1");

        AssertJson("""{"id":"s/1"}""", store);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/s%2F1", request.OriginalString);
        Assert.Equal("/ecommerce/stores/s%2F1", request.RequestUri.PathAndQuery);
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.create")]
    [Trait("Case", "RES-152")]
    public async Task StoresCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"ecommerce_store":{"id":1,"name":"Shop"}}""");

        JsonElement? store = await client.Ecommerce.Stores.CreateAsync(Attrs(("name", "Shop")));

        AssertJson("""{"id":1,"name":"Shop"}""", store);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores", request.Url);
        Assert.Equal("""{"name":"Shop"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.create")]
    [Trait("Case", "RES-153")]
    public async Task StoresCreateRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Ecommerce.Stores.CreateAsync(Attrs(("name", "Shop"))));

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.update")]
    [Trait("Case", "RES-154")]
    public async Task StoresUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_store":{"id":1,"name":"Renamed"}}""");

        JsonElement? store = await client.Ecommerce.Stores.UpdateAsync(1, Attrs(("name", "Renamed")));

        AssertJson("""{"id":1,"name":"Renamed"}""", store);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1", request.Url);
        Assert.Equal("""{"name":"Renamed"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.stores.update")]
    [Trait("Case", "RES-155")]
    public async Task StoresUpdateRejectsNullAndDotStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Stores.UpdateAsync(null, Attrs(("name", "x"))),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Stores.UpdateAsync(".", Attrs(("name", "x"))),
            "store_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.find")]
    [Trait("Case", "RES-156")]
    public async Task CustomersFindFetchesCustomerAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_customer":{"id":2,"email_address":"a@example.com"}}""");

        JsonElement? customer = await client.Ecommerce.Customers.FindAsync(1, 2);

        AssertJson("""{"id":2,"email_address":"a@example.com"}""", customer);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers/2", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.find")]
    [Trait("Case", "RES-157")]
    public async Task CustomersFindPercentEncodesDotAndAtSignInId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_customer":{"customer_id":"a.b@shop.com"}}""");

        JsonElement? customer = await client.Ecommerce.Customers.FindAsync(1, "a.b@shop.com");

        AssertJson("""{"customer_id":"a.b@shop.com"}""", customer);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://api.getgist.com/ecommerce/stores/1/customers/a%2Eb%40shop%2Ecom",
            request.OriginalString);
        Assert.Equal("/ecommerce/stores/1/customers/a%2Eb%40shop%2Ecom", request.RequestUri.PathAndQuery);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.find")]
    [Trait("Case", "RES-158")]
    public async Task CustomersFindRejectsNullAndDotStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Customers.FindAsync(null, 2),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Customers.FindAsync(".", 2),
            "store_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.find")]
    [Trait("Case", "RES-159")]
    public async Task CustomersFindRejectsNullAndDotId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Customers.FindAsync(1, null),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Customers.FindAsync(1, "."),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.find")]
    [Trait("Case", "RES-160")]
    public async Task CustomersFindPercentEncodesSlashesInStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_customer":{"id":2}}""");

        JsonElement? customer = await client.Ecommerce.Customers.FindAsync("s/1", 2);

        AssertJson("""{"id":2}""", customer);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/s%2F1/customers/2", request.OriginalString);
        Assert.Equal("/ecommerce/stores/s%2F1/customers/2", request.RequestUri.PathAndQuery);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.find")]
    [Trait("Case", "RES-161")]
    public async Task CustomersFindPercentEncodesSlashesInId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_customer":{"id":"c/2"}}""");

        JsonElement? customer = await client.Ecommerce.Customers.FindAsync(1, "c/2");

        AssertJson("""{"id":"c/2"}""", customer);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers/c%2F2", request.OriginalString);
        Assert.Equal("/ecommerce/stores/1/customers/c%2F2", request.RequestUri.PathAndQuery);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.create")]
    [Trait("Case", "RES-162")]
    public async Task CustomersCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.Created,
            """{"ecommerce_customer":{"id":2,"email_address":"a@example.com"}}""");

        JsonElement? customer = await client.Ecommerce.Customers.CreateAsync(
            1,
            Attrs(("email_address", "a@example.com")));

        AssertJson("""{"id":2,"email_address":"a@example.com"}""", customer);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers", request.Url);
        Assert.Equal("""{"email_address":"a@example.com"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.create")]
    [Trait("Case", "RES-163")]
    public async Task CustomersCreateRejectsNullAndDotStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Customers.CreateAsync(null, Attrs(("email_address", "a@example.com"))),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Customers.CreateAsync(".", Attrs(("email_address", "a@example.com"))),
            "store_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.create")]
    [Trait("Case", "RES-164")]
    public async Task CustomersCreateRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Ecommerce.Customers.CreateAsync(1, Attrs(("email_address", "a@example.com"))));

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.update")]
    [Trait("Case", "RES-165")]
    public async Task CustomersUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_customer":{"id":2,"email_address":"b@example.com"}}""");

        JsonElement? customer = await client.Ecommerce.Customers.UpdateAsync(
            1,
            2,
            Attrs(("email_address", "b@example.com")));

        AssertJson("""{"id":2,"email_address":"b@example.com"}""", customer);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers/2", request.Url);
        Assert.Equal("""{"email_address":"b@example.com"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.customers.update")]
    [Trait("Case", "RES-166")]
    public async Task CustomersUpdateRejectsNullAndDotStoreIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        Dictionary<string, object?> attributes = Attrs(("email_address", "b@example.com"));

        await AssertArgumentError(
            () => client.Ecommerce.Customers.UpdateAsync(null, 2, attributes),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Customers.UpdateAsync(".", 2, attributes),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Customers.UpdateAsync(1, null, attributes),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Customers.UpdateAsync(1, ".", attributes),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.orders.create")]
    [Trait("Case", "RES-167")]
    public async Task OrdersCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.Created,
            """{"ecommerce_order":{"id":10,"number":"1001"}}""");

        JsonElement? order = await client.Ecommerce.Orders.CreateAsync(1, Attrs(("number", "1001")));

        AssertJson("""{"id":10,"number":"1001"}""", order);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/orders", request.Url);
        Assert.Equal("""{"number":"1001"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.orders.create")]
    [Trait("Case", "RES-168")]
    public async Task OrdersCreateRejectsNullAndDotStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Orders.CreateAsync(null, Attrs(("number", "1001"))),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Orders.CreateAsync(".", Attrs(("number", "1001"))),
            "store_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.orders.create")]
    [Trait("Case", "RES-169")]
    public async Task OrdersCreateRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Ecommerce.Orders.CreateAsync(1, Attrs(("number", "1001"))));

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/orders", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.orders.update")]
    [Trait("Case", "RES-170")]
    public async Task OrdersUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_order":{"id":10,"status":"shipped"}}""");

        JsonElement? order = await client.Ecommerce.Orders.UpdateAsync(1, 10, Attrs(("status", "shipped")));

        AssertJson("""{"id":10,"status":"shipped"}""", order);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/orders/10", request.Url);
        Assert.Equal("""{"status":"shipped"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.orders.update")]
    [Trait("Case", "RES-171")]
    public async Task OrdersUpdateRejectsNullAndDotStoreIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        Dictionary<string, object?> attributes = Attrs(("status", "shipped"));

        await AssertArgumentError(
            () => client.Ecommerce.Orders.UpdateAsync(null, 10, attributes),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Orders.UpdateAsync(".", 10, attributes),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Orders.UpdateAsync(1, null, attributes),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Orders.UpdateAsync(1, ".", attributes),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.orders.update")]
    [Trait("Case", "RES-172")]
    public async Task OrdersUpdatePercentEncodesSlashesInStoreIdAndId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_order":{"id":"o/2","status":"shipped"}}""");

        JsonElement? order = await client.Ecommerce.Orders.UpdateAsync("s/1", "o/2", Attrs(("status", "shipped")));

        AssertJson("""{"id":"o/2","status":"shipped"}""", order);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/s%2F1/orders/o%2F2", request.OriginalString);
        Assert.Equal("/ecommerce/stores/s%2F1/orders/o%2F2", request.RequestUri.PathAndQuery);
        Assert.Equal("""{"status":"shipped"}""", request.BodyText);
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.find")]
    [Trait("Case", "RES-173")]
    public async Task ProductsFindFetchesProductAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_product":{"id":3,"title":"Widget"}}""");

        JsonElement? product = await client.Ecommerce.Products.FindAsync(1, 3);

        AssertJson("""{"id":3,"title":"Widget"}""", product);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products/3", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.find")]
    [Trait("Case", "RES-174")]
    public async Task ProductsFindRejectsNullAndDotStoreIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Products.FindAsync(null, 3),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Products.FindAsync(".", 3),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Products.FindAsync(1, null),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Products.FindAsync(1, "."),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.find")]
    [Trait("Case", "RES-175")]
    public async Task ProductsFindPercentEncodesSlashesInStoreIdAndId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_product":{"id":"p/2"}}""");

        JsonElement? product = await client.Ecommerce.Products.FindAsync("s/1", "p/2");

        AssertJson("""{"id":"p/2"}""", product);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/s%2F1/products/p%2F2", request.OriginalString);
        Assert.Equal("/ecommerce/stores/s%2F1/products/p%2F2", request.RequestUri.PathAndQuery);
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.create")]
    [Trait("Case", "RES-176")]
    public async Task ProductsCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.Created,
            """{"ecommerce_product":{"id":3,"title":"Widget"}}""");

        JsonElement? product = await client.Ecommerce.Products.CreateAsync(1, Attrs(("title", "Widget")));

        AssertJson("""{"id":3,"title":"Widget"}""", product);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products", request.Url);
        Assert.Equal("""{"title":"Widget"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.create")]
    [Trait("Case", "RES-177")]
    public async Task ProductsCreateRejectsNullAndDotStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Products.CreateAsync(null, Attrs(("title", "Widget"))),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Products.CreateAsync(".", Attrs(("title", "Widget"))),
            "store_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.create")]
    [Trait("Case", "RES-178")]
    public async Task ProductsCreateRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Ecommerce.Products.CreateAsync(1, Attrs(("title", "Widget"))));

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.update")]
    [Trait("Case", "RES-179")]
    public async Task ProductsUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_product":{"id":3,"title":"Gadget"}}""");

        JsonElement? product = await client.Ecommerce.Products.UpdateAsync(1, 3, Attrs(("title", "Gadget")));

        AssertJson("""{"id":3,"title":"Gadget"}""", product);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products/3", request.Url);
        Assert.Equal("""{"title":"Gadget"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.products.update")]
    [Trait("Case", "RES-180")]
    public async Task ProductsUpdateRejectsNullAndDotStoreIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        Dictionary<string, object?> attributes = Attrs(("title", "Gadget"));

        await AssertArgumentError(
            () => client.Ecommerce.Products.UpdateAsync(null, 3, attributes),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Products.UpdateAsync(".", 3, attributes),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Products.UpdateAsync(1, null, attributes),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Products.UpdateAsync(1, ".", attributes),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.find")]
    [Trait("Case", "RES-181")]
    public async Task VariantsFindFetchesVariantAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_product_variant":{"id":3,"sku":"SKU-1"}}""");

        JsonElement? variant = await client.Ecommerce.Variants.FindAsync(1, 2, 3);

        AssertJson("""{"id":3,"sku":"SKU-1"}""", variant);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products/2/variants/3", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.find")]
    [Trait("Case", "RES-182")]
    public async Task VariantsFindRejectsNullAndDotStoreIdProductIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Variants.FindAsync(null, 2, 3),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.FindAsync(".", 2, 3),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.FindAsync(1, null, 3),
            "product_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.FindAsync(1, ".", 3),
            "product_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.FindAsync(1, 2, null),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.FindAsync(1, 2, "."),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.find")]
    [Trait("Case", "RES-183")]
    public async Task VariantsFindPercentEncodesSlashesInAllThreeIds()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_product_variant":{"id":"v/3"}}""");

        JsonElement? variant = await client.Ecommerce.Variants.FindAsync("s/1", "p/2", "v/3");

        AssertJson("""{"id":"v/3"}""", variant);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://api.getgist.com/ecommerce/stores/s%2F1/products/p%2F2/variants/v%2F3",
            request.OriginalString);
        Assert.Equal("/ecommerce/stores/s%2F1/products/p%2F2/variants/v%2F3", request.RequestUri.PathAndQuery);
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.create")]
    [Trait("Case", "RES-184")]
    public async Task VariantsCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.Created,
            """{"ecommerce_product_variant":{"id":3,"sku":"SKU-1"}}""");

        JsonElement? variant = await client.Ecommerce.Variants.CreateAsync(1, 2, Attrs(("sku", "SKU-1")));

        AssertJson("""{"id":3,"sku":"SKU-1"}""", variant);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products/2/variants", request.Url);
        Assert.Equal("""{"sku":"SKU-1"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.create")]
    [Trait("Case", "RES-185")]
    public async Task VariantsCreateRejectsNullAndDotStoreIdOrProductId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Variants.CreateAsync(null, 2, Attrs(("sku", "SKU-1"))),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.CreateAsync(".", 2, Attrs(("sku", "SKU-1"))),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.CreateAsync(1, null, Attrs(("sku", "SKU-1"))),
            "product_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.CreateAsync(1, ".", Attrs(("sku", "SKU-1"))),
            "product_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.create")]
    [Trait("Case", "RES-186")]
    public async Task VariantsCreateRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Ecommerce.Variants.CreateAsync(1, 2, Attrs(("sku", "SKU-1"))));

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products/2/variants", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.update")]
    [Trait("Case", "RES-187")]
    public async Task VariantsUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_product_variant":{"id":3,"price":"19.99"}}""");

        JsonElement? variant = await client.Ecommerce.Variants.UpdateAsync(
            1,
            2,
            3,
            Attrs(("price", "19.99")));

        AssertJson("""{"id":3,"price":"19.99"}""", variant);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/products/2/variants/3", request.Url);
        Assert.Equal("""{"price":"19.99"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.variants.update")]
    [Trait("Case", "RES-188")]
    public async Task VariantsUpdateRejectsNullAndDotStoreIdProductIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        Dictionary<string, object?> attributes = Attrs(("price", "19.99"));

        await AssertArgumentError(
            () => client.Ecommerce.Variants.UpdateAsync(null, 2, 3, attributes),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.UpdateAsync(".", 2, 3, attributes),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.UpdateAsync(1, null, 3, attributes),
            "product_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.UpdateAsync(1, ".", 3, attributes),
            "product_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.UpdateAsync(1, 2, null, attributes),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Variants.UpdateAsync(1, 2, ".", attributes),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.find")]
    [Trait("Case", "RES-189")]
    public async Task CategoriesFindFetchesCategoryAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_category":{"id":2,"name":"Sale"}}""");

        JsonElement? category = await client.Ecommerce.Categories.FindAsync(1, 2);

        AssertJson("""{"id":2,"name":"Sale"}""", category);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/categories/2", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.find")]
    [Trait("Case", "RES-190")]
    public async Task CategoriesFindRejectsNullAndDotStoreIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Categories.FindAsync(null, 2),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Categories.FindAsync(".", 2),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Categories.FindAsync(1, null),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Categories.FindAsync(1, "."),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.find")]
    [Trait("Case", "RES-191")]
    public async Task CategoriesFindPercentEncodesSlashesInId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"ecommerce_category":{"id":"c/2"}}""");

        JsonElement? category = await client.Ecommerce.Categories.FindAsync(1, "c/2");

        AssertJson("""{"id":"c/2"}""", category);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/categories/c%2F2", request.OriginalString);
        Assert.Equal("/ecommerce/stores/1/categories/c%2F2", request.RequestUri.PathAndQuery);
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.create")]
    [Trait("Case", "RES-192")]
    public async Task CategoriesCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.Created,
            """{"ecommerce_category":{"id":2,"name":"Sale"}}""");

        JsonElement? category = await client.Ecommerce.Categories.CreateAsync(1, Attrs(("name", "Sale")));

        AssertJson("""{"id":2,"name":"Sale"}""", category);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/categories", request.Url);
        Assert.Equal("""{"name":"Sale"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.create")]
    [Trait("Case", "RES-193")]
    public async Task CategoriesCreateRejectsNullAndDotStoreId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Categories.CreateAsync(null, Attrs(("name", "Sale"))),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Categories.CreateAsync(".", Attrs(("name", "Sale"))),
            "store_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.create")]
    [Trait("Case", "RES-194")]
    public async Task CategoriesCreateRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Ecommerce.Categories.CreateAsync(1, Attrs(("name", "Sale"))));

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/categories", request.Url);
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.update")]
    [Trait("Case", "RES-195")]
    public async Task CategoriesUpdatePatchesAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_category":{"id":2,"name":"Clearance"}}""");

        JsonElement? category = await client.Ecommerce.Categories.UpdateAsync(1, 2, Attrs(("name", "Clearance")));

        AssertJson("""{"id":2,"name":"Clearance"}""", category);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Patch, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/categories/2", request.Url);
        Assert.Equal("""{"name":"Clearance"}""", request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.categories.update")]
    [Trait("Case", "RES-196")]
    public async Task CategoriesUpdateRejectsNullAndDotStoreIdOrId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        Dictionary<string, object?> attributes = Attrs(("name", "Clearance"));

        await AssertArgumentError(
            () => client.Ecommerce.Categories.UpdateAsync(null, 2, attributes),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Categories.UpdateAsync(".", 2, attributes),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Categories.UpdateAsync(1, null, attributes),
            "id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Categories.UpdateAsync(1, ".", attributes),
            "id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.carts.create")]
    [Trait("Case", "RES-197")]
    public async Task CartsCreatePostsAttributesAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.Created,
            """{"ecommerce_cart":{"customer_id":2,"line_items":[{"sku":"SKU-1","quantity":1}]}}""");
        Dictionary<string, object?> attributes = Attrs(
            ("line_items", new[] { Attrs(("sku", "SKU-1"), ("quantity", 1)) }));

        JsonElement? cart = await client.Ecommerce.Carts.CreateAsync(1, 2, attributes);

        AssertJson("""{"customer_id":2,"line_items":[{"sku":"SKU-1","quantity":1}]}""", cart);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers/2/cart", request.Url);
        Assert.Equal(
            """{"line_items":[{"sku":"SKU-1","quantity":1}]}""",
            request.BodyText);
        Assert.Equal("application/json", request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.carts.create")]
    [Trait("Case", "RES-198")]
    public async Task CartsCreateRejectsNullAndDotStoreIdOrCustomerId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        Dictionary<string, object?> emptyLineItems = Attrs(("line_items", Array.Empty<object?>()));

        await AssertArgumentError(
            () => client.Ecommerce.Carts.CreateAsync(null, 2, emptyLineItems),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Carts.CreateAsync(".", 2, emptyLineItems),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Carts.CreateAsync(1, null, emptyLineItems),
            "customer_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Carts.CreateAsync(1, ".", emptyLineItems),
            "customer_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.carts.create")]
    [Trait("Case", "RES-199")]
    public async Task CartsCreatePercentEncodesSlashesInStoreIdAndCustomerId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.Created, """{"ecommerce_cart":{"customer_id":"c/2"}}""");

        JsonElement? cart = await client.Ecommerce.Carts.CreateAsync(
            "s/1",
            "c/2",
            Attrs(("line_items", Array.Empty<object?>())));

        AssertJson("""{"customer_id":"c/2"}""", cart);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/s%2F1/customers/c%2F2/cart", request.OriginalString);
        Assert.Equal("/ecommerce/stores/s%2F1/customers/c%2F2/cart", request.RequestUri.PathAndQuery);
        Assert.Equal("""{"line_items":[]}""", request.BodyText);
    }

    [Fact]
    [Trait("Operation", "ecommerce.carts.delete")]
    [Trait("Case", "RES-200")]
    public async Task CartsDeleteDeletesCustomerCartAndUnwrapsEnvelope()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(
            HttpStatusCode.OK,
            """{"ecommerce_cart":{"customer_id":2,"deleted":true}}""");

        JsonElement? cart = await client.Ecommerce.Carts.DeleteAsync(1, 2);

        AssertJson("""{"customer_id":2,"deleted":true}""", cart);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers/2/cart", request.Url);
        Assert.Empty(request.Body);
        Assert.Null(request.Header("Content-Type"));
        Assert.Null(request.ContentHeader("Content-Type"));
    }

    [Fact]
    [Trait("Operation", "ecommerce.carts.delete")]
    [Trait("Case", "RES-201")]
    public async Task CartsDeleteRejectsNullAndDotStoreIdOrCustomerId()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;

        await AssertArgumentError(
            () => client.Ecommerce.Carts.DeleteAsync(null, 2),
            "store_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Carts.DeleteAsync(".", 2),
            "store_id is invalid",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Carts.DeleteAsync(1, null),
            "customer_id is required",
            handler);
        await AssertArgumentError(
            () => client.Ecommerce.Carts.DeleteAsync(1, "."),
            "customer_id is invalid",
            handler);
    }

    [Fact]
    [Trait("Operation", "ecommerce.carts.delete")]
    [Trait("Case", "RES-202")]
    public async Task CartsDeleteRaisesOnHttp200ErrorsBody()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        handler.EnqueueResponse(HttpStatusCode.OK, """{"errors":["x"]}""");

        UnprocessableEntityException error = await Assert.ThrowsAsync<UnprocessableEntityException>(
            () => client.Ecommerce.Carts.DeleteAsync(1, 2));

        Assert.Equal(200, error.Status);
        Assert.Equal("x", error.Message);
        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("https://api.getgist.com/ecommerce/stores/1/customers/2/cart", request.Url);
    }

    [Fact]
    [Trait("Case", "CORE-022")]
    public void EcommerceNamespaceExposesSevenStableResourcesWithoutCredentials()
    {
        var (client, handler, httpClient) = Create();
        using var _ = client;
        using var __ = httpClient;
        EcommerceResource ecommerce = client.Ecommerce;

        Assert.Same(ecommerce, client.Ecommerce);
        Assert.IsType<StoresResource>(ecommerce.Stores);
        Assert.IsType<CustomersResource>(ecommerce.Customers);
        Assert.IsType<OrdersResource>(ecommerce.Orders);
        Assert.IsType<ProductsResource>(ecommerce.Products);
        Assert.IsType<VariantsResource>(ecommerce.Variants);
        Assert.IsType<CategoriesResource>(ecommerce.Categories);
        Assert.IsType<CartsResource>(ecommerce.Carts);
        Assert.Same(ecommerce.Stores, ecommerce.Stores);
        Assert.Same(ecommerce.Customers, ecommerce.Customers);
        Assert.Same(ecommerce.Orders, ecommerce.Orders);
        Assert.Same(ecommerce.Products, ecommerce.Products);
        Assert.Same(ecommerce.Variants, ecommerce.Variants);
        Assert.Same(ecommerce.Categories, ecommerce.Categories);
        Assert.Same(ecommerce.Carts, ecommerce.Carts);
        string representation = ecommerce.ToString();
        Assert.Contains("Ecommerce", representation, StringComparison.Ordinal);
        Assert.DoesNotContain("tok", representation, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", representation, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }
}
