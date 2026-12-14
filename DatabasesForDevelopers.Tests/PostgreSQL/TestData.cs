using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;
using Microsoft.EntityFrameworkCore;

namespace DatabasesForDevelopers.Tests.PostgreSQL;

internal static class TestData
{
    public static async Task<int> ProductAsync(ShopDbContext db, decimal price = 500m)
    {
        var product = new Product { Name = "Test product " + Guid.NewGuid(), BasePrice = price };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    public static async Task<int> CustomerAsync(ShopDbContext db, bool student = true)
    {
        var customer = new Customer { Name = "Test customer " + Guid.NewGuid(), IsStudent = student };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    public static Task<int> VersionAsync(ShopDbContext db, int id) =>
        db.Products.Where(p => p.Id == id).Select(p => p.PricingVersion).SingleAsync();

    public static Task<ProductPricing> PriceAtAsync(ShopDbContext db, int id, bool student, DateTime at) =>
        db.ProductPricing.FromSqlInterpolated($"SELECT * FROM product_pricing_at({at})")
            .SingleAsync(p => p.ProductId == id && p.ForStudent == student);

    public static Task<int?> UpdateDiscountAsync(ShopDbContext db, int productId, int discountId,
        decimal percentage, DateTime starts, DateTime ends, bool student, bool weekend, bool active) =>
        db.Database.SqlQuery<int?>($"""
            SELECT update_discount({productId}, {discountId}, {percentage}, {starts}, {ends},
                {student}, {weekend}, {active}) AS "Value"
            """).SingleAsync();

    public static Task<int?> DeleteDiscountAsync(ShopDbContext db, int productId, int discountId) =>
        db.Database.SqlQuery<int?>($"""
            SELECT delete_discount({productId}, {discountId}) AS "Value"
            """).SingleAsync();

    public static Task<int> CreateOrderAsync(ShopDbContext db, int customerId, int[] products, int[] quantities) =>
        db.Database.SqlQuery<int>($"""
            SELECT create_order({customerId}, {products}, {quantities}) AS "Value"
            """).SingleAsync();
}
