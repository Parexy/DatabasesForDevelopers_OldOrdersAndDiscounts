
using DatabasesForDevelopers.Tests.Fixtures;
using DatabasesForDevelopers.Tests.PostgreSQL;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Controllers;
using DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Redis;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace DatabasesForDevelopers.Tests.Redis;

[Collection("Cache consistency")]
public class CacheConsistencyTests(
    PostgresFixture postgres,
    RedisFixture redis,
    ITestOutputHelper output)
{
    [Theory]
    [InlineData(PricingCacheStrategy.TtlOnly)]
    [InlineData(PricingCacheStrategy.Invalidation)]
    [InlineData(PricingCacheStrategy.VersionCheck)]
    public async Task DelayedRefreshAndCheckout(
        PricingCacheStrategy strategy)
    {
        await using var db = postgres.CreateContext();

        var productId = await TestData.ProductAsync(
            db, 100m);

        var customerId = await TestData.CustomerAsync(
            db, false);

        var cache = new PricingCache(
            redis.Connection.GetDatabase(),
            strategy);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["PricingCache:Strategy"] =
                        strategy.ToString()
                })
            .Build();

        var discountService = new DiscountService(
            db,
            redis.Connection,
            configuration);

        // 1. Background refresh reads the original price.
        var oldPricing = (await db.GetProductPricingAsync(
            productId))!;

        Assert.Equal(100m, oldPricing.EffectivePrice);
        Assert.Equal(1, oldPricing.PricingVersion);

        await cache.WriteAsync(oldPricing);

        // 2. Update the price and apply the caching strategy.
        var version = await discountService
            .UpdateProductPriceAsync(productId, 150m);

        Assert.Equal<int?>(2, version);

        // 3. The delayed background refresh resumes.
        var accepted = await cache.WriteAsync(oldPricing);

        var cached = await cache.ReadAsync(
            productId, false);

        // 4. Verify the behaviour of each strategy.
        if (strategy == PricingCacheStrategy.VersionCheck)
        {
            Assert.False(accepted);
            Assert.Null(cached);
        }
        else
        {
            Assert.True(accepted);
            Assert.NotNull(cached);

            Assert.Equal(100m, cached.EffectivePrice);
            Assert.Equal(1, cached.PricingVersion);
        }

        // 5. Add the product to the shopping cart.
        var cartService = new ShoppingCartService(
            discountService,
            redis.Connection);

        Assert.True(await cartService.AddToCartAsync(
            customerId,
            productId,
            1));

        var cartItems = await cartService
            .GetCartDetailsAsync(customerId);

        var cartItem = Assert.Single(cartItems);

        var expectedCartPrice =
            strategy == PricingCacheStrategy.VersionCheck
                ? 150m
                : 100m;

        Assert.Equal(
            expectedCartPrice,
            cartItem.FinalUnitPrice);

        // 6. Execute actual checkout through the controller.
        var controller = new OrdersController(
            db,
            cartService);

        var result = await controller.CreateOrder(
            new CreateOrderRequest
            {
                CustomerId = customerId
            });

        var created = Assert.IsType<CreatedAtActionResult>(
            result);

        var order = Assert.IsType<CreateOrderResponse>(
            created.Value);

        // 7. Checkout must always use PostgreSQL.
        Assert.Equal(150m, order.TotalPrice);

        var orderItem = Assert.Single(order.Items);

        Assert.Equal(150m, orderItem.FinalUnitPrice);
        Assert.Equal(2, orderItem.PricingVersion);

        // Verify that checkout cleared the cart.
        Assert.Empty(await cartService.GetCartAsync(
            customerId));

        output.WriteLine($"Strategy: {strategy}");
        output.WriteLine($"Original price: {oldPricing.EffectivePrice}");
        output.WriteLine($"Updated pricing version: {version}");
        output.WriteLine($"Delayed write accepted: {accepted}");
        output.WriteLine($"Cached price after delayed write: {cached?.EffectivePrice.ToString() ?? "Empty"}");
        output.WriteLine($"Shopping cart price: {cartItem.FinalUnitPrice}");
        output.WriteLine($"Checkout price: {order.TotalPrice}");
        output.WriteLine($"Checkout pricing version: {orderItem.PricingVersion}");
    }
}
