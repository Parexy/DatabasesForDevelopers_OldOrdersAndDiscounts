using DatabasesForDevelopers.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace DatabasesForDevelopers.Tests.PostgreSQL;

[Collection("PostgreSQL")]
public sealed class CheckoutTests(PostgresFixture fixture)
{
    [Fact]
    public async Task CheckoutStoresCorrectDiscountAndPreservesHistoricalPrices()
    {
        await using var db = fixture.CreateContext();
        var keyboard = await TestData.ProductAsync(db, 500m);
        var mouse = await TestData.ProductAsync(db, 300m);
        var customer = await TestData.CustomerAsync(db);
        var now = DateTime.UtcNow;
        await db.CreateDiscountAsync(keyboard, 10m, now.AddDays(-1), now.AddDays(1));
        await db.CreateDiscountAsync(keyboard, 20m, now.AddDays(-1), now.AddDays(1), weekendOnly: true);
        await db.CreateDiscountAsync(keyboard, 25m, now.AddDays(-1), now.AddDays(1), requiresStudent: true);

        var orderId = await TestData.CreateOrderAsync(db, customer, [keyboard, keyboard, mouse], [1, 1, 1]);
        Assert.Equal<int?>(5, await db.UpdateProductPriceAsync(keyboard, 800m));
        Assert.Equal(600m, (await db.GetCustomerPricingAsync(keyboard, customer))!.EffectivePrice);

        var order = await db.Orders.AsNoTracking().Include(o => o.Items).SingleAsync(o => o.Id == orderId);
        Assert.Equal(customer, order.CustomerId);
        Assert.True(order.WasStudent);
        Assert.Equal(1050m, order.TotalPrice);
        Assert.Equal(2, order.Items.Count);
        var item = Assert.Single(order.Items, i => i.ProductId == keyboard);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(500m, item.BaseUnitPrice);
        Assert.Equal(25m, item.DiscountPercentage);
        Assert.Equal(375m, item.FinalUnitPrice);
        Assert.Equal(4, item.PricingVersion);
    }

    [Fact]
    public async Task FailureAfterOrderInsertRollsBackEntireCheckout()
    {
        await using var db = fixture.CreateContext();
        var product = await TestData.ProductAsync(db);
        var customer = await TestData.CustomerAsync(db);
        var ordersBefore = await db.Orders.CountAsync();
        var itemsBefore = await db.OrderItems.CountAsync();

        // The individual quantities are valid, but merging duplicate items
        // overflows INTEGER after the order header has been inserted.
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await TestData.CreateOrderAsync(db, customer,
                [product, product], [int.MaxValue, 1]);
        });
        Assert.Equal("22003", ex.SqlState);
        Assert.Equal(ordersBefore, await db.Orders.CountAsync());
        Assert.Equal(itemsBefore, await db.OrderItems.CountAsync());
    }

    [Theory]
    [InlineData("negative-quantity")]
    [InlineData("missing-product")]
    [InlineData("empty-order")]
    [InlineData("mismatched-arrays")]
    [InlineData("missing-customer")]
    public async Task InvalidCheckoutLeavesNoPartialOrder(string scenario)
    {
        await using var db = fixture.CreateContext();
        var product = await TestData.ProductAsync(db);
        var customer = await TestData.CustomerAsync(db);
        var ordersBefore = await db.Orders.CountAsync();
        var itemsBefore = await db.OrderItems.CountAsync();
        int[] products = [product];
        int[] quantities = [1];
        var customerId = customer;
        switch (scenario)
        {
            case "negative-quantity": quantities = [-1]; break;
            case "missing-product": products = [product, int.MaxValue]; quantities = [1, 1]; break;
            case "empty-order": products = []; quantities = []; break;
            case "mismatched-arrays": quantities = [1, 2]; break;
            case "missing-customer": customerId = int.MaxValue; break;
        }
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await TestData.CreateOrderAsync(db, customerId, products, quantities);
        });
        // RAISE EXCEPTION from create_order, not a missing function or accidental SQL error.
        Assert.Equal("P0001", ex.SqlState);
        Assert.Equal(ordersBefore, await db.Orders.CountAsync());
        Assert.Equal(itemsBefore, await db.OrderItems.CountAsync());
    }
}
