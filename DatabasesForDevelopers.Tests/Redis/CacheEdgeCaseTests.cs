using System.Diagnostics;
using DatabasesForDevelopers.Tests.Fixtures;
using DatabasesForDevelopers.Tests.PostgreSQL;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Redis;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Services;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StackExchange.Redis;
using Xunit;

namespace DatabasesForDevelopers.Tests.Redis;

[Collection("Cache consistency")]
public class CacheEdgeCaseTests(
    PostgresFixture postgres,
    RedisFixture redis,
    ITestOutputHelper output)
{
    private IDatabase Redis => redis.Connection.GetDatabase();

    private DiscountService CreateService(
        ShopDbContext db,
        PricingCacheStrategy strategy)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PricingCache:Strategy"] = strategy.ToString()
            })
            .Build();

        return new DiscountService(db, redis.Connection, configuration);
    }

    [Fact]
    public async Task TtlOnlyEventuallyRefreshesStalePrice()
    {
        await using var db = postgres.CreateContext();
        var productId = await TestData.ProductAsync(db, 100m);
        var customerId = await TestData.CustomerAsync(db, false);
        const PricingCacheStrategy strategy = PricingCacheStrategy.TtlOnly;
        var service = CreateService(db, strategy);
        var cache = new PricingCache(Redis, strategy);
        var key = RedisKeys.Pricing(productId, false, strategy);

        var original = (await db.GetProductPricingAsync(productId))!;
        Assert.True(await cache.WriteAsync(original));
        Assert.Equal<int?>(2, await service.UpdateProductPriceAsync(productId, 150m));

        // The delayed refresh starts a new TTL on an old price.
        var elapsed = Stopwatch.StartNew();
        Assert.True(await cache.WriteAsync(original));
        var ttl = await Redis.KeyTimeToLiveAsync(key);
        Assert.NotNull(ttl);
        Assert.True(ttl.Value > TimeSpan.Zero);
        Assert.True(ttl.Value <= PricingCache.CacheExpiration);

        var stale = (await service.GetCustomerPricingAsync(productId, customerId))!;
        Assert.Equal(100m, stale.EffectivePrice);
        Assert.Equal(1, stale.PricingVersion);
        output.WriteLine($"Before expiry: price={stale.EffectivePrice}, version={stale.PricingVersion}, TTL={ttl.Value.TotalSeconds:F2}s");

        // Let the actual application TTL expire without deleting the key.
        await WaitForExpiryAsync(key, PricingCache.CacheExpiration + TimeSpan.FromSeconds(10));
        Assert.Null(await cache.ReadAsync(productId, false));

        var fresh = (await service.GetCustomerPricingAsync(productId, customerId))!;
        Assert.Equal(150m, fresh.EffectivePrice);
        Assert.Equal(2, fresh.PricingVersion);
        Assert.Equal(150m, (await cache.ReadAsync(productId, false))!.EffectivePrice);
        output.WriteLine($"After expiry ({elapsed.Elapsed.TotalSeconds:F2}s): price={fresh.EffectivePrice}, version={fresh.PricingVersion}");
    }

    [Fact]
    public async Task ExpiredPricingSnapshotIsRejected()
    {
        await using var db = postgres.CreateContext();
        var productId = await TestData.ProductAsync(db, 100m);
        const PricingCacheStrategy strategy = PricingCacheStrategy.VersionCheck;
        var cache = new PricingCache(Redis, strategy);

        var now = DateTime.UtcNow;
        var startsAt = now.AddMinutes(-2);
        var endsAt = now.AddMinutes(-1);
        Assert.Equal(2, await db.CreateDiscountAsync(productId, 25m, startsAt, endsAt));

        // Read a historical snapshot from when the discount was active.
        var expired = await TestData.PriceAtAsync(db, productId, false, endsAt.AddSeconds(-5));
        Assert.Equal(75m, expired.EffectivePrice);
        Assert.True(expired.ValidUntil <= DateTime.UtcNow);

        var current = (await db.GetProductPricingAsync(productId))!;
        Assert.Equal(100m, current.EffectivePrice);
        Assert.Equal(current.PricingVersion, expired.PricingVersion);
        Assert.True(await cache.WriteAsync(current));
        Assert.False(await cache.WriteAsync(expired));
        Assert.Equal(100m, (await cache.ReadAsync(productId, false))!.EffectivePrice);

        output.WriteLine($"Expired snapshot price={expired.EffectivePrice}, current price={current.EffectivePrice}, same version={current.PricingVersion}; expired write rejected.");
    }

    [Fact]
    public async Task VersionMarkerSurvivesPriceExpiration()
    {
        await using var db = postgres.CreateContext();
        var productId = await TestData.ProductAsync(db, 100m);
        const PricingCacheStrategy strategy = PricingCacheStrategy.VersionCheck;
        var service = CreateService(db, strategy);
        var cache = new PricingCache(Redis, strategy);
        var key = RedisKeys.Pricing(productId, false, strategy);
        var versionKey = RedisKeys.PricingVersion(productId, strategy);

        var old = (await db.GetProductPricingAsync(productId))!;
        Assert.True(await cache.WriteAsync(old));
        Assert.Equal<int?>(2, await service.UpdateProductPriceAsync(productId, 150m));

        var current = (await db.GetProductPricingAsync(productId))!;
        // Shorten only this snapshot's deadline to keep this test quick.
        current.ValidUntil = DateTime.UtcNow.AddSeconds(2);
        Assert.True(await cache.WriteAsync(current));
        Assert.True(await Redis.KeyExistsAsync(key));

        await WaitForExpiryAsync(key, TimeSpan.FromSeconds(10));
        Assert.Equal(2, (int)await Redis.StringGetAsync(versionKey));
        Assert.Null(await Redis.KeyTimeToLiveAsync(versionKey));

        // Prove rejection is caused by the version, not by an expired old snapshot.
        Assert.True(old.ValidUntil > DateTime.UtcNow);
        Assert.False(await cache.WriteAsync(old));
        Assert.False(await Redis.KeyExistsAsync(key));
        output.WriteLine("Price key expired; version marker 2 remains without TTL; version 1 rejected.");
    }

    [Theory]
    [InlineData(PricingCacheStrategy.Invalidation)]
    [InlineData(PricingCacheStrategy.VersionCheck)]
    public async Task PriceUpdateInvalidatesBothCustomerCategories(PricingCacheStrategy strategy)
    {
        await using var db = postgres.CreateContext();
        var productId = await TestData.ProductAsync(db, 100m);
        var now = DateTime.UtcNow;
        Assert.Equal(2, await db.CreateDiscountAsync(productId, 25m, now.AddMinutes(-1), now.AddHours(1), requiresStudent: true));

        var cache = new PricingCache(Redis, strategy);
        var service = CreateService(db, strategy);
        var regular = (await db.GetProductPricingAsync(productId, false))!;
        var student = (await db.GetProductPricingAsync(productId, true))!;
        Assert.Equal(100m, regular.EffectivePrice);
        Assert.Equal(75m, student.EffectivePrice);
        Assert.True(await cache.WriteAsync(regular));
        Assert.True(await cache.WriteAsync(student));
        Assert.Equal(100m, (await cache.ReadAsync(productId, false))!.EffectivePrice);
        Assert.Equal(75m, (await cache.ReadAsync(productId, true))!.EffectivePrice);

        Assert.Equal<int?>(3, await service.UpdateProductPriceAsync(productId, 200m));
        Assert.False(await Redis.KeyExistsAsync(RedisKeys.Pricing(productId, false, strategy)));
        Assert.False(await Redis.KeyExistsAsync(RedisKeys.Pricing(productId, true, strategy)));

        if (strategy == PricingCacheStrategy.VersionCheck)
        {
            Assert.Equal(3, (int)await Redis.StringGetAsync(RedisKeys.PricingVersion(productId, strategy)));
        }

        output.WriteLine($"{strategy}: regular and student cache entries invalidated after price update to version 3.");
    }

    [Fact]
    public async Task OutdatedInvalidationPreservesNewerCacheEntry()
    {
        await using var db = postgres.CreateContext();
        var productId = await TestData.ProductAsync(db, 100m);
        const PricingCacheStrategy strategy = PricingCacheStrategy.VersionCheck;
        var cache = new PricingCache(Redis, strategy);
        var service = CreateService(db, strategy);

        Assert.Equal<int?>(2, await service.UpdateProductPriceAsync(productId, 150m));
        Assert.Equal<int?>(3, await service.UpdateProductPriceAsync(productId, 200m));
        Assert.True(await cache.WriteAsync((await db.GetProductPricingAsync(productId))!));

        // Simulate older and duplicate invalidation messages arriving late.
        await cache.InvalidateAsync(productId, 2);
        await cache.InvalidateAsync(productId, 3);

        var cached = (await cache.ReadAsync(productId, false))!;
        Assert.Equal(200m, cached.EffectivePrice);
        Assert.Equal(3, cached.PricingVersion);
        Assert.Equal(3, (int)await Redis.StringGetAsync(RedisKeys.PricingVersion(productId, strategy)));
        output.WriteLine("Late version 2 and duplicate version 3 invalidations preserved the version 3 cache entry.");
    }

    [Fact]
    public async Task ConcurrentCacheWritesRetainHighestVersion()
    {
        await using var db = postgres.CreateContext();
        var productId = await TestData.ProductAsync(db, 100m);
        const PricingCacheStrategy strategy = PricingCacheStrategy.VersionCheck;
        var firstCache = new PricingCache(Redis, strategy);
        var secondCache = new PricingCache(Redis, strategy);
        Assert.True(await firstCache.WriteAsync((await db.GetProductPricingAsync(productId))!));

        // Create two real PostgreSQL snapshots without sending invalidations,
        // to isolate the behaviour of concurrent Redis writers.
        Assert.Equal<int?>(2, await db.UpdateProductPriceAsync(productId, 150m));
        var older = (await db.GetProductPricingAsync(productId))!;
        Assert.Equal<int?>(3, await db.UpdateProductPriceAsync(productId, 200m));
        var newer = (await db.GetProductPricingAsync(productId))!;

        var results = await Task.WhenAll(
            firstCache.WriteAsync(older),
            secondCache.WriteAsync(newer));

        Assert.True(results[1]);
        var cached = (await secondCache.ReadAsync(productId, false))!;
        Assert.Equal(200m, cached.EffectivePrice);
        Assert.Equal(3, cached.PricingVersion);
        Assert.Equal(3, (int)await Redis.StringGetAsync(RedisKeys.PricingVersion(productId, strategy)));
        Assert.False(await firstCache.WriteAsync(older));
        output.WriteLine($"Concurrent writes: version 2 accepted={results[0]}, version 3 accepted={results[1]}, final version={cached.PricingVersion}, price={cached.EffectivePrice}");
    }

    [Fact]
    public async Task FailedDatabaseUpdateDoesNotChangeRedis()
    {
        await using var db = postgres.CreateContext();
        var productId = await TestData.ProductAsync(db, 100m);
        const PricingCacheStrategy strategy = PricingCacheStrategy.VersionCheck;
        var cache = new PricingCache(Redis, strategy);
        var service = CreateService(db, strategy);
        var key = RedisKeys.Pricing(productId, false, strategy);
        var versionKey = RedisKeys.PricingVersion(productId, strategy);
        Assert.True(await cache.WriteAsync((await db.GetProductPricingAsync(productId))!));
        var before = await Redis.StringGetAsync(key);
        Assert.Equal(1, (int)await Redis.StringGetAsync(versionKey));

        var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await service.UpdateProductPriceAsync(productId, -100m);
        });
        Assert.Equal("23514", exception.SqlState);

        Assert.Equal(1, await TestData.VersionAsync(db, productId));
        Assert.Equal(100m, (await db.GetProductPricingAsync(productId))!.EffectivePrice);
        Assert.Equal(1, (int)await Redis.StringGetAsync(versionKey));
        Assert.Equal(before, await Redis.StringGetAsync(key));
        output.WriteLine($"PostgreSQL rejected invalid price (SQLSTATE {exception.SqlState}); Redis payload and version 1 remained unchanged.");
    }

    private async Task WaitForExpiryAsync(RedisKey key, TimeSpan timeout)
    {
        var elapsed = Stopwatch.StartNew();
        while (await Redis.KeyExistsAsync(key))
        {
            Assert.True(elapsed.Elapsed < timeout, $"Redis key {key} did not expire within {timeout}.");
            await Task.Delay(100);
        }
    }
}
