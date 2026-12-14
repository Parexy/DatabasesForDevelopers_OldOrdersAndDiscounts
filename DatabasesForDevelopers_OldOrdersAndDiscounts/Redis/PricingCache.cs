
using System.Text.Json;
using StackExchange.Redis;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Redis;

public class PricingCache(
    IDatabase redis,
    PricingCacheStrategy strategy)
{
    public static readonly TimeSpan CacheExpiration =
        TimeSpan.FromSeconds(30);

    private const int MaxRetries = 5;

    public async Task<ProductPricing?> ReadAsync(
        int productId,
        bool forStudent)
    {
        var key = RedisKeys.Pricing(
            productId,
            forStudent,
            strategy);

        var cached = await redis.StringGetAsync(key);

        if (!cached.HasValue)
            return null;

        var pricing = JsonSerializer
            .Deserialize<ProductPricing>(cached.ToString());

        if (strategy == PricingCacheStrategy.VersionCheck &&
            pricing != null &&
            pricing.ValidUntil <= DateTime.UtcNow)
        {
            return null;
        }

        return pricing;
    }

    public async Task<bool> WriteAsync(ProductPricing pricing)
    {
        var key = RedisKeys.Pricing(
            pricing.ProductId,
            pricing.ForStudent,
            strategy);

        var payload = JsonSerializer.Serialize(pricing);

        if (strategy != PricingCacheStrategy.VersionCheck)
        {
            return await redis.StringSetAsync(
                key,
                payload,
                CacheExpiration);
        }

        var versionKey = RedisKeys.PricingVersion(
            pricing.ProductId,
            strategy);

        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            if (pricing.ValidUntil <= DateTime.UtcNow)
                return false;

            var storedVersion =
                await redis.StringGetAsync(versionKey);

            int currentVersion = storedVersion.HasValue
                ? (int)storedVersion
                : 0;

            if (pricing.PricingVersion < currentVersion)
                return false;

            var transaction = redis.CreateTransaction();

            AddVersionCondition(
                transaction,
                versionKey,
                storedVersion);

            var operations = new List<Task>();

            if (pricing.PricingVersion > currentVersion)
            {
                operations.Add(transaction.KeyDeleteAsync(
                    RedisKeys.PricingKeys(
                        pricing.ProductId,
                        strategy)));

                operations.Add(transaction.StringSetAsync(
                    versionKey,
                    pricing.PricingVersion));
            }

            var write = transaction.StringSetAsync(
                key,
                payload,
                expiry: new Expiration(pricing.ValidUntil));

            operations.Add(write);

            if (await transaction.ExecuteAsync())
            {
                await Task.WhenAll(operations);

                return await write &&
                    pricing.ValidUntil > DateTime.UtcNow;
            }
        }

        return false;
    }

    public async Task InvalidateAsync(
        int productId,
        int pricingVersion)
    {
        if (strategy == PricingCacheStrategy.TtlOnly)
            return;

        var pricingKeys = RedisKeys.PricingKeys(
            productId,
            strategy);

        if (strategy == PricingCacheStrategy.Invalidation)
        {
            await redis.KeyDeleteAsync(pricingKeys);
            return;
        }

        var versionKey = RedisKeys.PricingVersion(
            productId,
            strategy);

        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            var storedVersion =
                await redis.StringGetAsync(versionKey);

            int currentVersion = storedVersion.HasValue
                ? (int)storedVersion
                : 0;

            if (pricingVersion <= currentVersion)
                return;

            var transaction = redis.CreateTransaction();

            AddVersionCondition(
                transaction,
                versionKey,
                storedVersion);

            var update = transaction.StringSetAsync(
                versionKey,
                pricingVersion);

            var delete = transaction.KeyDeleteAsync(
                pricingKeys);

            if (await transaction.ExecuteAsync())
            {
                await Task.WhenAll(update, delete);
                return;
            }
        }

        throw new InvalidOperationException(
            "Could not invalidate pricing after repeated conflicts.");
    }

    private static void AddVersionCondition(
        ITransaction transaction,
        RedisKey versionKey,
        RedisValue storedVersion)
    {
        transaction.AddCondition(
            storedVersion.HasValue
                ? Condition.StringEqual(
                    versionKey,
                    storedVersion)
                : Condition.KeyNotExists(versionKey));
    }
}
