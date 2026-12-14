using DatabasesForDevelopers.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace DatabasesForDevelopers.Tests.PostgreSQL;

[Collection("PostgreSQL")]
public sealed class DiscountTests(PostgresFixture fixture)
{
    [Fact]
    public async Task UpdateAndDeleteDiscountIncrementVersion()
    {
        await using var db = fixture.CreateContext();
        var id = await TestData.ProductAsync(db);
        var now = DateTime.UtcNow;
        var start = now.AddDays(-1);
        var end = now.AddDays(1);
        Assert.Equal(2, await db.CreateDiscountAsync(id, 10m, start, end));
        Assert.Equal(3, await db.CreateDiscountAsync(id, 25m, start, end, requiresStudent: true));
        var discount = await db.Discounts.Where(d => d.ProductId == id && d.RequiresStudent)
            .Select(d => d.Id).SingleAsync();

        Assert.Equal<int?>(4, await TestData.UpdateDiscountAsync(db, id, discount, 30m, start, end, true, false, true));
        Assert.Equal(350m, (await TestData.PriceAtAsync(db, id, true, now)).EffectivePrice);
        Assert.Equal<int?>(5, await TestData.UpdateDiscountAsync(db, id, discount, 30m, start, end, true, false, false));
        Assert.Equal(450m, (await TestData.PriceAtAsync(db, id, true, now)).EffectivePrice);
        Assert.Equal<int?>(6, await TestData.DeleteDiscountAsync(db, id, discount));
        Assert.Equal(450m, (await TestData.PriceAtAsync(db, id, true, now)).EffectivePrice);
        Assert.Null(await TestData.DeleteDiscountAsync(db, id, discount));
        Assert.Equal(6, await TestData.VersionAsync(db, id));
    }

    [Fact]
    public async Task InvalidDiscountRollsBackVersionIncrement()
    {
        await using var db = fixture.CreateContext();
        var id = await TestData.ProductAsync(db);
        var now = DateTime.UtcNow;
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await db.CreateDiscountAsync(id, 150m, now, now.AddDays(1));
        });
        Assert.Equal("23514", ex.SqlState);
        Assert.Equal(1, await TestData.VersionAsync(db, id));
        Assert.False(await db.Discounts.AnyAsync(d => d.ProductId == id));
    }

    [Fact]
    public async Task InvalidBasePriceIsRejected()
    {
        await using var db = fixture.CreateContext();
        var id = await TestData.ProductAsync(db);
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await db.UpdateProductPriceAsync(id, -1m);
        });
        Assert.Equal("23514", ex.SqlState);
        Assert.Equal(1, await TestData.VersionAsync(db, id));
        Assert.Equal(500m, (await db.GetProductPricingAsync(id))!.EffectivePrice);
    }
}
