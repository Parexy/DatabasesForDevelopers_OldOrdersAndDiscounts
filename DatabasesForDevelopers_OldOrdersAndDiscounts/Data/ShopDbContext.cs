using Microsoft.EntityFrameworkCore;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Data;

public class ShopDbContext(
    DbContextOptions<ShopDbContext> options
) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();

    public DbSet<Discount> Discounts => Set<Discount>();

    public DbSet<Order> Orders => Set<Order>();
    
    public DbSet<ProductPricing> ProductPricing => Set<ProductPricing>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);

            entity.Property(p => p.Name)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(p => p.BasePrice)
                .HasPrecision(12, 2);

            entity.Property(p => p.PricingVersion)
                .HasDefaultValue(1)
                .IsConcurrencyToken();

            entity.ToTable("Products", table =>
            {
                table.HasCheckConstraint(
                    "CK_Product_Price",
                    "\"BasePrice\" >= 0"
                );

                table.HasCheckConstraint(
                    "CK_Product_Version",
                    "\"PricingVersion\" > 0"
                );
            });
        });

        modelBuilder.Entity<Discount>(entity =>
        {
            entity.HasKey(d => d.Id);

            entity.Property(d => d.Percentage)
                .HasPrecision(5, 2);

            entity.Property(d => d.IsActive)
                .HasDefaultValue(true);

            entity.HasOne(d => d.Product)
                .WithMany(p => p.Discounts)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(d => d.ProductId);

            entity.ToTable("Discounts", table =>
            {
                table.HasCheckConstraint(
                    "CK_Discount_Percentage",
                    "\"Percentage\" > 0 AND \"Percentage\" <= 100"
                );

                table.HasCheckConstraint(
                    "CK_Discount_Period",
                    "\"EndsAt\" > \"StartsAt\""
                );
            });
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(o => o.Id);

            entity.Property(o => o.CustomerName)
                .IsRequired()
                .HasMaxLength(200);

        });
        modelBuilder.Entity<ProductPricing>(entity =>
        {
            entity.HasNoKey();
            entity.ToView("ProductPricing");
        });
    }

    public Task<int?> UpdateProductPriceAsync(
    int productId,
    decimal newPrice)
    {
        return Database.SqlQuery<int?>($"""
        SELECT update_product_price(
            {productId},
            {newPrice}
        ) AS "Value"
        """)
        .SingleAsync();
    }

    public Task<int> CreateDiscountAsync(
    int productId,
    decimal percentage,
    DateTime startsAt,
    DateTime endsAt)
    {
        return Database.SqlQuery<int>($"""
        SELECT create_discount(
            {productId},
            {percentage},
            {startsAt},
            {endsAt}
        ) AS "Value"
        """)
        .SingleAsync();
    }
}