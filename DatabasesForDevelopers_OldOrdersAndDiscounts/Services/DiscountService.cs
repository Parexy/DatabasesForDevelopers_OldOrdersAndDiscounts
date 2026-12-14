using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Redis;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Services;

public class DiscountService
{
    private readonly ShopDbContext _context;
    private readonly PricingCache _cache;

    public DiscountService(
        ShopDbContext context,
        IConnectionMultiplexer redis,
        IConfiguration configuration)
    {
        _context = context;

        var strategy = configuration.GetValue<PricingCacheStrategy>(
            "PricingCache:Strategy",
            PricingCacheStrategy.VersionCheck);

        _cache = new PricingCache(
            redis.GetDatabase(),
            strategy);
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

        // Check Redis first
        var cached = await _cache.ReadAsync(
            productId,
            customer.IsStudent);

        if (cached != null)
            return cached;

        // Get calculated pricing from the database method
        var pricing = await _context.GetProductPricingAsync(
            productId,
            customer.IsStudent);

        if (pricing == null)
            return null;

        // Cache the calculated pricing
        if (!await _cache.WriteAsync(pricing))
        {
            return await _context.GetProductPricingAsync(
                productId,
                customer.IsStudent);
        }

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
        int pricingVersion = await _context.CreateDiscountAsync(
            productId,
            percentage,
            startsAt,
            endsAt,
            requiresStudent,
            weekendOnly);

        // Invalidate cached pricing for both customer types
        await InvalidateProductPricingAsync(
            productId,
            pricingVersion);

        return pricingVersion;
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
        var version = await _context.UpdateProductPriceAsync(
            productId,
            newPrice);

        if (version.HasValue)
            await InvalidateProductPricingAsync(
                productId, version.Value);

        return version;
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
        var version = await _context.UpdateDiscountAsync(
            productId,
            discountId,
            percentage,
            startsAt,
            endsAt,
            requiresStudent,
            weekendOnly,
            isActive);

        if (version.HasValue)
            await InvalidateProductPricingAsync(
                productId, version.Value);

        return version;
    }

    public async Task<int?> DeleteDiscountAsync(
    int productId,
    int discountId)
    {
        var version = await _context.DeleteDiscountAsync(
            productId,
            discountId);

        if (version.HasValue)
            await InvalidateProductPricingAsync(
                productId, version.Value);

        return version;
    }

    public Task InvalidateProductPricingAsync(
        int productId,
        int pricingVersion)
    {
        return _cache.InvalidateAsync(
            productId,
            pricingVersion);
    }
}