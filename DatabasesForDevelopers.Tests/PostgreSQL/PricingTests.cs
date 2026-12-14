using DatabasesForDevelopers.Tests.Fixtures;
using Xunit;

namespace DatabasesForDevelopers.Tests.PostgreSQL;

[Collection("PostgreSQL")]
public sealed class PricingTests(PostgresFixture fixture)
{
    [Theory]
    [InlineData(false, false, 10, 450)]
    [InlineData(true, false, 25, 375)]
    [InlineData(false, true, 20, 400)]
    [InlineData(true, true, 25, 375)]
    public async Task HighestEligibleDiscountWins(bool student, bool weekend, int discount, int price)
    {
        await using var db = fixture.CreateContext();
        var id = await TestData.ProductAsync(db);
        var start = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(10);
        await db.CreateDiscountAsync(id, 10m, start, end);
        await db.CreateDiscountAsync(id, 20m, start, end, weekendOnly: true);
        await db.CreateDiscountAsync(id, 25m, start, end, requiresStudent: true);

        var at = new DateTime(2026, 12, weekend ? 12 : 11, 12, 0, 0, DateTimeKind.Utc);
        var pricing = await TestData.PriceAtAsync(db, id, student, at);
        Assert.Equal((decimal)discount, pricing.DiscountPercentage);
        Assert.Equal((decimal)price, pricing.EffectivePrice);
        Assert.Equal(4, pricing.PricingVersion);
    }

    [Fact]
    public async Task DiscountStartAndExpiryChangePriceWithoutChangingVersion()
    {
        await using var db = fixture.CreateContext();
        var id = await TestData.ProductAsync(db);
        var start = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        var end = start.AddMinutes(1);
        await db.CreateDiscountAsync(id, 25m, start, end);

        var before = await TestData.PriceAtAsync(db, id, false, start.AddSeconds(-5));
        var active = await TestData.PriceAtAsync(db, id, false, end.AddSeconds(-5));
        var expired = await TestData.PriceAtAsync(db, id, false, end);
        Assert.Equal(500m, before.EffectivePrice);
        Assert.Equal(start, before.ValidUntil);
        Assert.Equal(375m, active.EffectivePrice);
        Assert.Equal(end, active.ValidUntil);
        Assert.Equal(500m, expired.EffectivePrice);
        Assert.Equal(2, before.PricingVersion);
        Assert.Equal(2, active.PricingVersion);
        Assert.Equal(2, expired.PricingVersion);
    }

    [Fact]
    public async Task WeekendBoundaryUsesDanishLocalTime()
    {
        await using var db = fixture.CreateContext();
        var id = await TestData.ProductAsync(db);
        var boundary = new DateTime(2026, 12, 11, 23, 0, 0, DateTimeKind.Utc);
        await db.CreateDiscountAsync(id, 20m, boundary.AddDays(-1), boundary.AddDays(3), weekendOnly: true);
        var before = await TestData.PriceAtAsync(db, id, false, boundary.AddSeconds(-5));
        var after = await TestData.PriceAtAsync(db, id, false, boundary);
        Assert.Equal(500m, before.EffectivePrice);
        Assert.Equal(boundary, before.ValidUntil);
        Assert.Equal(400m, after.EffectivePrice);
        Assert.Equal(before.PricingVersion, after.PricingVersion);
    }

    [Fact]
    public async Task CustomerEligibilityComesFromCustomersTable()
    {
        await using var db = fixture.CreateContext();
        var id = await TestData.ProductAsync(db);
        var student = await TestData.CustomerAsync(db);
        var regular = await TestData.CustomerAsync(db, false);
        var now = DateTime.UtcNow;
        await db.CreateDiscountAsync(id, 25m, now.AddDays(-1), now.AddDays(1), requiresStudent: true);
        Assert.Equal(375m, (await db.GetCustomerPricingAsync(id, student))!.EffectivePrice);
        Assert.Equal(500m, (await db.GetCustomerPricingAsync(id, regular))!.EffectivePrice);
    }
}
