using System.Text.Json;
using StackExchange.Redis;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;
using Microsoft.EntityFrameworkCore;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Services;

public class ShoppingCartService
{
    private readonly ShopDbContext _context;
    private readonly IDatabase _redis;

    private static readonly TimeSpan CartExpiration =
        TimeSpan.FromDays(1);

    public ShoppingCartService(
        ShopDbContext context,
        IConnectionMultiplexer redis)
    {
        _context = context;
        _redis = redis.GetDatabase();
    }

    // Get product pricing from Cache or database
    public async Task<ProductPricing?> GetPricingAsync(
        int productId,
        int customerId)
    {
        var customer = await _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId);

        if (customer == null)
            return null;

        string key = $"pricing:{productId}:{customer.IsStudent}";

        // Check Redis first
        RedisValue cached = await _redis.StringGetAsync(key);

        if (cached.HasValue)
        {
            return JsonSerializer.Deserialize<ProductPricing>(
                cached.ToString());
        }

        // Cache miss, get from database
        var pricing = await _context.GetCustomerPricingAsync(
            productId,
            customerId);

        if (pricing == null)
            return null;

        var expiration = pricing.ValidUntil - DateTime.UtcNow;

        if (expiration > TimeSpan.Zero)
        {
            string json = JsonSerializer.Serialize(pricing);

            await _redis.StringSetAsync(
                key,
                json,
                expiration);
        }

        return pricing;
    }

    // Add a product to cart
    public async Task<bool> AddToCartAsync(
        int customerId,
        int productId,
        int quantity)
    {
        if (quantity <= 0)
            return false;

        // Verify
        var pricing = await GetPricingAsync(
            productId,
            customerId);

        if (pricing == null)
            return false;

        string cartKey = $"cart:{customerId}";

        // Increment existing quantity or add new product
        await _redis.HashIncrementAsync(
            cartKey,
            productId.ToString(),
            quantity);

        // Refresh cart expiration
        await _redis.KeyExpireAsync(
            cartKey,
            CartExpiration);

        return true;
    }

    // Get all products in a cart
    public async Task<Dictionary<int, int>> GetCartAsync(
        int customerId)
    {
        string cartKey = $"cart:{customerId}";

        var entries = await _redis.HashGetAllAsync(cartKey);

        var cart = new Dictionary<int, int>();

        foreach (var entry in entries)
        {
            cart[int.Parse(entry.Name.ToString())] =
                (int)entry.Value;
        }

        return cart;
    }

    // Change the quantity of a product
    public async Task<bool> UpdateQuantityAsync(
        int customerId,
        int productId,
        int quantity)
    {
        if (quantity <= 0)
            return false;

        string cartKey = $"cart:{customerId}";

        bool exists = await _redis.HashExistsAsync(
            cartKey,
            productId.ToString());

        if (!exists)
            return false;

        await _redis.HashSetAsync(
            cartKey,
            productId.ToString(),
            quantity);

        await _redis.KeyExpireAsync(
            cartKey,
            CartExpiration);

        return true;
    }

    // Remove a product from the cart
    public async Task<bool> RemoveFromCartAsync(
        int customerId,
        int productId)
    {
        string cartKey = $"cart:{customerId}";

        return await _redis.HashDeleteAsync(
            cartKey,
            productId.ToString());
    }

    // Empty the entire shopping cart
    public async Task ClearCartAsync(int customerId)
    {
        await _redis.KeyDeleteAsync($"cart:{customerId}");
    }

    // Retrieve cart with current prices
    public async Task<List<CartItem>> GetCartDetailsAsync(
        int customerId)
    {
        var cart = await GetCartAsync(customerId);

        var result = new List<CartItem>();

        foreach (var item in cart)
        {
            var pricing = await GetPricingAsync(
                item.Key,
                customerId);

            if (pricing == null)
                continue;

            result.Add(new CartItem
            {
                ProductId = pricing.ProductId,
                Name = pricing.Name,
                Quantity = item.Value,
                BasePrice = pricing.BasePrice,
                DiscountPercentage = pricing.DiscountPercentage,
                EffectivePrice = pricing.EffectivePrice,
                LineTotal = pricing.EffectivePrice * item.Value,
                PricingVersion = pricing.PricingVersion
            });
        }

        return result;
    }
}

public class CartItem
{
    public int ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal BasePrice { get; set; }
    public decimal DiscountPercentage { get; set; }
    public decimal EffectivePrice { get; set; }
    public decimal LineTotal { get; set; }
    public int PricingVersion { get; set; }
}
