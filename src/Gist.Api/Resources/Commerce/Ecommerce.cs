using System.Text.Json;

namespace Gist.Api;

public sealed partial class GistClient
{
    private EcommerceResource? _ecommerce;

    /// <summary>Gets the ecommerce namespace exposing its seven child resources.</summary>
    public EcommerceResource Ecommerce => LazyInitializer.EnsureInitialized(
        ref _ecommerce,
        () => new EcommerceResource(this));
}

/// <summary>Namespace object for the seven ecommerce resources; not itself an operation resource.</summary>
public sealed class EcommerceResource
{
    private readonly GistClient _client;
    private StoresResource? _stores;
    private CustomersResource? _customers;
    private OrdersResource? _orders;
    private ProductsResource? _products;
    private VariantsResource? _variants;
    private CategoriesResource? _categories;
    private CartsResource? _carts;

    internal EcommerceResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Gets the ecommerce stores resource.</summary>
    public StoresResource Stores => LazyInitializer.EnsureInitialized(ref _stores, () => new StoresResource(_client));

    /// <summary>Gets the ecommerce customers resource.</summary>
    public CustomersResource Customers => LazyInitializer.EnsureInitialized(ref _customers, () => new CustomersResource(_client));

    /// <summary>Gets the ecommerce orders resource.</summary>
    public OrdersResource Orders => LazyInitializer.EnsureInitialized(ref _orders, () => new OrdersResource(_client));

    /// <summary>Gets the ecommerce products resource.</summary>
    public ProductsResource Products => LazyInitializer.EnsureInitialized(ref _products, () => new ProductsResource(_client));

    /// <summary>Gets the ecommerce variants resource.</summary>
    public VariantsResource Variants => LazyInitializer.EnsureInitialized(ref _variants, () => new VariantsResource(_client));

    /// <summary>Gets the ecommerce categories resource.</summary>
    public CategoriesResource Categories => LazyInitializer.EnsureInitialized(ref _categories, () => new CategoriesResource(_client));

    /// <summary>Gets the ecommerce carts resource.</summary>
    public CartsResource Carts => LazyInitializer.EnsureInitialized(ref _carts, () => new CartsResource(_client));

    /// <inheritdoc />
    public override string ToString() => nameof(EcommerceResource);
}

/// <summary>The ecommerce.stores operations.</summary>
public sealed class StoresResource
{
    private readonly GistClient _client;

    internal StoresResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Lists custom-platform ecommerce stores.</summary>
    public Task<Page> ListAsync(CancellationToken cancellationToken = default)
        => _client.GetPageAsync(
            GistClient.BuildPath("ecommerce", "stores"),
            query: null,
            recordsKey: "ecommerce_stores",
            cancellationToken: cancellationToken);

    /// <summary>Fetches a store by store_id.</summary>
    public async Task<JsonElement?> FindAsync(object? storeId, CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        return await _client.GetAsync(
            GistClient.BuildPath("ecommerce", "stores", store),
            envelope: "ecommerce_store",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates or updates a custom-platform store from its domain.</summary>
    public Task<JsonElement?> CreateAsync(
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
        => _client.PostAsync(
            GistClient.BuildPath("ecommerce", "stores"),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_store",
            cancellationToken: cancellationToken);

    /// <summary>Updates a store by store_id.</summary>
    public async Task<JsonElement?> UpdateAsync(
        object? storeId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        return await _client.PatchAsync(
            GistClient.BuildPath("ecommerce", "stores", store),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_store",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The ecommerce.customers operations.</summary>
public sealed class CustomersResource
{
    private readonly GistClient _client;

    internal CustomersResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Fetches a customer by store_id and id.</summary>
    public async Task<JsonElement?> FindAsync(
        object? storeId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string customer = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "customers", customer),
            envelope: "ecommerce_customer",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates or updates a customer in a store.</summary>
    public async Task<JsonElement?> CreateAsync(
        object? storeId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        return await _client.PostAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "customers"),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_customer",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Updates a customer by store_id and id.</summary>
    public async Task<JsonElement?> UpdateAsync(
        object? storeId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string customer = GistClient.RequireId(id);
        return await _client.PatchAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "customers", customer),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_customer",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The ecommerce.orders operations.</summary>
public sealed class OrdersResource
{
    private readonly GistClient _client;

    internal OrdersResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Creates an order in a store.</summary>
    public async Task<JsonElement?> CreateAsync(
        object? storeId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        return await _client.PostAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "orders"),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_order",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Updates an order by store_id and id (order_id).</summary>
    public async Task<JsonElement?> UpdateAsync(
        object? storeId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string order = GistClient.RequireId(id);
        return await _client.PatchAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "orders", order),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_order",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The ecommerce.products operations.</summary>
public sealed class ProductsResource
{
    private readonly GistClient _client;

    internal ProductsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Fetches a product by store_id and id.</summary>
    public async Task<JsonElement?> FindAsync(
        object? storeId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string product = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "products", product),
            envelope: "ecommerce_product",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a product in a store.</summary>
    public async Task<JsonElement?> CreateAsync(
        object? storeId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        return await _client.PostAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "products"),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_product",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Updates a product by store_id and id.</summary>
    public async Task<JsonElement?> UpdateAsync(
        object? storeId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string product = GistClient.RequireId(id);
        return await _client.PatchAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "products", product),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_product",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The ecommerce.variants operations.</summary>
public sealed class VariantsResource
{
    private readonly GistClient _client;

    internal VariantsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Fetches a variant by store_id, product_id and id.</summary>
    public async Task<JsonElement?> FindAsync(
        object? storeId,
        object? productId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string product = GistClient.RequireId(productId, "product_id");
        string variant = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "products", product, "variants", variant),
            envelope: "ecommerce_product_variant",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a variant under a store product.</summary>
    public async Task<JsonElement?> CreateAsync(
        object? storeId,
        object? productId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string product = GistClient.RequireId(productId, "product_id");
        return await _client.PostAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "products", product, "variants"),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_product_variant",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Updates a variant by store_id, product_id and id.</summary>
    public async Task<JsonElement?> UpdateAsync(
        object? storeId,
        object? productId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string product = GistClient.RequireId(productId, "product_id");
        string variant = GistClient.RequireId(id);
        return await _client.PatchAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "products", product, "variants", variant),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_product_variant",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The ecommerce.categories operations.</summary>
public sealed class CategoriesResource
{
    private readonly GistClient _client;

    internal CategoriesResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Fetches a category by store_id and id.</summary>
    public async Task<JsonElement?> FindAsync(
        object? storeId,
        object? id,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string category = GistClient.RequireId(id);
        return await _client.GetAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "categories", category),
            envelope: "ecommerce_category",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a category in a store.</summary>
    public async Task<JsonElement?> CreateAsync(
        object? storeId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        return await _client.PostAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "categories"),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_category",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Updates a category by store_id and id.</summary>
    public async Task<JsonElement?> UpdateAsync(
        object? storeId,
        object? id,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string category = GistClient.RequireId(id);
        return await _client.PatchAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "categories", category),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_category",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The ecommerce.carts operations.</summary>
public sealed class CartsResource
{
    private readonly GistClient _client;

    internal CartsResource(GistClient client)
    {
        _client = client;
    }

    /// <summary>Creates or replaces a customer's active cart.</summary>
    public async Task<JsonElement?> CreateAsync(
        object? storeId,
        object? customerId,
        IReadOnlyDictionary<string, object?> attributes,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string customer = GistClient.RequireId(customerId, "customer_id");
        return await _client.PostAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "customers", customer, "cart"),
            GistClient.CopyAttributes(attributes),
            envelope: "ecommerce_cart",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a customer's active cart.</summary>
    public async Task<JsonElement?> DeleteAsync(
        object? storeId,
        object? customerId,
        CancellationToken cancellationToken = default)
    {
        string store = GistClient.RequireId(storeId, "store_id");
        string customer = GistClient.RequireId(customerId, "customer_id");
        return await _client.DeleteAsync(
            GistClient.BuildPath("ecommerce", "stores", store, "customers", customer, "cart"),
            query: null,
            body: null,
            envelope: "ecommerce_cart",
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
