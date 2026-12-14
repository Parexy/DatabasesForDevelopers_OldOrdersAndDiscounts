using System.Text.Json;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Services;

public class DiscountService
{
    private readonly ShopDbContext _context;
    private readonly IDatabase _redis;

    private static readonly TimeSpan CacheExpiration =
        TimeSpan.FromMinutes(5);

    public DiscountService(
        ShopDbContext context,
        IConnectionMultiplexer redis)
    {
        _context = context;
        _redis = redis.GetDatabase();
    }

    public async Task<ProductPricing?> GetCustomerPricingAsync(
        int productId,
        int customerId)
    {
        // Find the customer to determine their student status
        var customer = await _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId);

        if (customer == null)
            return null;

        // Different cache entry for students and non-students
        string cacheKey =
            $"pricing:{productId}:{customer.IsStudent}";

        // Check Redis first
        RedisValue cached = await _redis.StringGetAsync(cacheKey);

        if (cached.HasValue)
        {
            return JsonSerializer.Deserialize<ProductPricing>(
                cached.ToString());
        }

        // Get calculated pricing from the database method
        var pricing = await _context.GetCustomerPricingAsync(
            productId,
            customerId);

        if (pricing == null)
            return null;

        // Cache the calculated pricing
        await _redis.StringSetAsync(
            cacheKey,
            JsonSerializer.Serialize(pricing),
            CacheExpiration);

        return pricing;
    }

    public Task<List<Discount>> GetDiscountsAsync(int productId)
    {
        return _context.Discounts
            .AsNoTracking()
            .Where(d => d.ProductId == productId)
            .OrderBy(d => d.Id)
            .ToListAsync();
    }

    public Task<Discount?> GetDiscountAsync(
        int productId,
        int discountId)
    {
        return _context.Discounts
            .AsNoTracking()
            .FirstOrDefaultAsync(d =>
                d.ProductId == productId &&
                d.Id == discountId);
    }

    public async Task<int> CreateDiscountAsync(
        int productId,
        decimal percentage,
        DateTime startsAt,
        DateTime endsAt,
        bool requiresStudent = false,
        bool weekendOnly = false)
    {

        int discountId = await _context.CreateDiscountAsync(
            productId,
            percentage,
            startsAt,
            endsAt,
            requiresStudent,
            weekendOnly);

        // Invalidate cached pricing for both customer types
        await InvalidateProductPricingAsync(productId);

        return discountId;
    }

    public async Task<int?> UpdateDiscountAsync(
        int productId,
        int discountId,
        decimal percentage,
        DateTime startsAt,
        DateTime endsAt,
        bool requiresStudent,
        bool weekendOnly,
        bool isActive)
    {
        int? result = await _context.UpdateDiscountAsync(
            productId,
            discountId,
            percentage,
            startsAt,
            endsAt,
            requiresStudent,
            weekendOnly,
            isActive);

        if (result != null)
            await InvalidateProductPricingAsync(productId);

        return result;
    }

    public async Task<int?> DeleteDiscountAsync(
        int productId,
        int discountId)
    {
        int? result = await _context.DeleteDiscountAsync(
            productId,
            discountId);

        if (result != null)
            await InvalidateProductPricingAsync(productId);

        return result;
    }

    public async Task InvalidateProductPricingAsync(int productId)
    {
        await _redis.KeyDeleteAsync(
            $"pricing:{productId}:True");

        await _redis.KeyDeleteAsync(
            $"pricing:{productId}:False");
    }
}