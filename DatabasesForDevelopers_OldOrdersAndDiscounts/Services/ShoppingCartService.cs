using StackExchange.Redis;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Services;

public class ShoppingCartService
{
    private readonly DiscountService _discountService;
    private readonly IDatabase _redis;

    private static readonly TimeSpan CartExpiration =
        TimeSpan.FromDays(1);

    public ShoppingCartService(
        DiscountService discountService,
        IConnectionMultiplexer redis)
    {
        _discountService = discountService;
        _redis = redis.GetDatabase();
    }

    // Get pricing through DiscountService
    public Task<ProductPricing?> GetPricingAsync(
        int productId,
        int customerId)
    {
        return _discountService.GetCustomerPricingAsync(
            productId,
            customerId);
    }

    // Add a product to the shopping cart
    public async Task<bool> AddToCartAsync(
        int customerId,
        int productId,
        int quantity)
    {
        if (quantity <= 0)
            return false;

        // Check that the product has valid pricing for this customer
        var pricing = await GetPricingAsync(productId, customerId);

        if (pricing == null)
            return false;

        string cartKey = $"cart:{customerId}";

        // Increment the product quantity in Redis
        await _redis.HashIncrementAsync(
            cartKey,
            productId.ToString(),
            quantity);

        // Keep the cart for one day
        await _redis.KeyExpireAsync(
            cartKey,
            CartExpiration);

        return true;
    }

    // Get all product quantities from the shopping cart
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

    // Update the quantity of a product in the cart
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

    // Remove a product from the shopping cart
    public async Task<bool> RemoveFromCartAsync(
        int customerId,
        int productId)
    {
        string cartKey = $"cart:{customerId}";

        return await _redis.HashDeleteAsync(
            cartKey,
            productId.ToString());
    }

    // Remove the entire shopping cart
    public async Task ClearCartAsync(int customerId)
    {
        await _redis.KeyDeleteAsync($"cart:{customerId}");
    }

    // Get shopping cart products with their current prices and discounts
    public async Task<List<OrderItem>> GetCartDetailsAsync(
        int customerId)
    {
        var cart = await GetCartAsync(customerId);

        var result = new List<OrderItem>();

        foreach (var item in cart)
        {
            var pricing = await GetPricingAsync(
                item.Key,
                customerId);

            if (pricing == null)
                continue;

            result.Add(new OrderItem
            {
                ProductId = pricing.ProductId,
                ProductName = pricing.Name,
                Quantity = item.Value,

                BaseUnitPrice = pricing.BasePrice,
                DiscountPercentage = pricing.DiscountPercentage,
                FinalUnitPrice = pricing.EffectivePrice,
                PricingVersion = pricing.PricingVersion
            });
        }

        return result;
    }
}