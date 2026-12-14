using DatabasesForDevelopers.Tests.Fixtures;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DatabasesForDevelopers.Tests.PostgreSQL;

[Collection("PostgreSQL")]
public sealed class ConcurrencyTests(PostgresFixture fixture)
{
    [Fact]
    public async Task ConcurrentPriceUpdatesDoNotLoseVersionIncrements()
    {
        await using var first = fixture.CreateContext();
        await using var second = fixture.CreateContext();
        var product = await TestData.ProductAsync(first, 100m);
        var versions = await Task.WhenAll(
            first.UpdateProductPriceAsync(product, 150m),
            second.UpdateProductPriceAsync(product, 200m));
        Assert.Equal(new int?[] { 2, 3 }, versions.OrderBy(v => v).ToArray());
        Assert.Equal(3, await TestData.VersionAsync(first, product));
        var price = (await first.GetProductPricingAsync(product))!.EffectivePrice;
        Assert.Equal(versions[0] == 3 ? 150m : 200m, price);
    }

    [Fact]
    public async Task CheckoutWaitsForPriceUpdateThenUsesCommittedPrice()
    {
        await using var writer = fixture.CreateContext();
        await using var checkout = fixture.CreateContext();
        await using var observer = fixture.CreateContext();
        var product = await TestData.ProductAsync(writer, 100m);
        var customer = await TestData.CustomerAsync(writer, false);
        await checkout.Database.OpenConnectionAsync();
        var pid = await checkout.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync();
        await using var transaction = await writer.Database.BeginTransactionAsync();
        Assert.Equal<int?>(2, await writer.UpdateProductPriceAsync(product, 150m));

        var pending = TestData.CreateOrderAsync(checkout, customer, [product], [1]);
        try
        {
            // Observe an actual PostgreSQL lock wait instead of assuming a sleep is long enough.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                var blocked = await observer.Database.SqlQuery<bool>($"""
                    SELECT cardinality(pg_blocking_pids({pid})) > 0 AS "Value"
                    """).SingleAsync(timeout.Token);
                if (blocked) break;
                Assert.False(pending.IsCompleted, "Checkout completed before the price transaction committed.");
                await Task.Delay(50, timeout.Token);
            }
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            // Observe the pending command before disposing its connection.
            try { await pending; } catch { }
            throw;
        }

        var orderId = await pending;
        var item = await observer.OrderItems.AsNoTracking().SingleAsync(i => i.OrderId == orderId);
        Assert.Equal(150m, item.FinalUnitPrice);
        Assert.Equal(2, item.PricingVersion);
    }
}
