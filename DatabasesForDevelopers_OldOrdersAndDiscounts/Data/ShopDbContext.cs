using Microsoft.EntityFrameworkCore;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;
using DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Data;

public class ShopDbContext(
    DbContextOptions<ShopDbContext> options
) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Discount> Discounts => Set<Discount>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    public DbSet<ProductPricing> ProductPricing
        => Set<ProductPricing>();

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

            entity.Property(d => d.RequiresStudent)
                .HasDefaultValue(false);

            entity.Property(d => d.WeekendOnly)
                .HasDefaultValue(false);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(o => o.Id);

            entity.Property(o => o.CustomerName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(o => o.TotalPrice)
                .HasPrecision(18, 2);

            entity.Property(o => o.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            entity.HasOne(o => o.Customer)
                .WithMany(c => c.Orders)
                .HasForeignKey(o => o.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(o => o.CustomerId);

            entity.HasIndex(o => o.CreatedAt);

            entity.ToTable("Orders", table =>
            {
                table.HasCheckConstraint(
                    "CK_Order_TotalPrice",
                    "\"TotalPrice\" >= 0"
                );
            });
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.HasKey(i => i.Id);

            entity.Property(i => i.ProductName)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(i => i.BaseUnitPrice)
                .HasPrecision(12, 2);

            entity.Property(i => i.FinalUnitPrice)
                .HasPrecision(12, 2);

            entity.Property(i => i.DiscountPercentage)
                .HasPrecision(5, 2);

            entity.HasOne(i => i.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(i => i.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(i => i.Product)
                .WithMany()
                .HasForeignKey(i => i.ProductId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable("OrderItems", table =>
            {
                table.HasCheckConstraint(
                    "CK_OrderItem_Quantity",
                    "\"Quantity\" > 0"
                );

                table.HasCheckConstraint(
                    "CK_OrderItem_BasePrice",
                    "\"BaseUnitPrice\" >= 0"
                );

                table.HasCheckConstraint(
                    "CK_OrderItem_FinalPrice",
                    "\"FinalUnitPrice\" >= 0"
                );

                table.HasCheckConstraint(
                    "CK_OrderItem_Discount",
                    "\"DiscountPercentage\" >= 0 AND " +
                    "\"DiscountPercentage\" <= 100"
                );

                table.HasCheckConstraint(
                    "CK_OrderItem_PricingVersion",
                    "\"PricingVersion\" > 0"
                );

                table.HasCheckConstraint(
                    "CK_OrderItem_PriceCalculation",
                    """
            "FinalUnitPrice" = ROUND(
                "BaseUnitPrice" *
                (1 - "DiscountPercentage" / 100),
                2
            )
            """
                );
            });
        });

        modelBuilder.Entity<ProductPricing>(entity =>
        {
            entity.HasNoKey();
            entity.ToView("ProductPricing");
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(c => c.IsStudent)
                .HasDefaultValue(false);
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(c => c.Id);

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(200);

            entity.Property(c => c.IsStudent)
                .HasDefaultValue(false);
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
        DateTime endsAt,
        bool requiresStudent = false,
        bool weekendOnly = false)
    {
        return Database.SqlQuery<int>($"""
        SELECT create_discount(
            {productId},
            {percentage},
            {startsAt},
            {endsAt},
            {requiresStudent},
            {weekendOnly}
        ) AS "Value"
        """)
            .SingleAsync();
    }

    public Task<ProductPricing?> GetCustomerPricingAsync(
    int productId,
    int customerId)
    {
        return (
            from customer in Customers
            from pricing in ProductPricing

            where customer.Id == customerId
                && pricing.ProductId == productId
                && pricing.ForStudent == customer.IsStudent

            select pricing

        ).SingleOrDefaultAsync();
    }

    public Task<ProductPricing?> GetProductPricingAsync(
    int productId,
    bool forStudent = false)
    {
        return ProductPricing
            .SingleOrDefaultAsync(p =>
                p.ProductId == productId &&
                p.ForStudent == forStudent);
    }

    public Task<int?> UpdateDiscountAsync(
    int productId,
    int discountId,
    decimal percentage,
    DateTime startsAt,
    DateTime endsAt,
    bool requiresStudent,
    bool weekendOnly,
    bool isActive)
    {
        return Database.SqlQuery<int?>($"""
        SELECT update_discount(
            {productId},
            {discountId},
            {percentage},
            {startsAt},
            {endsAt},
            {requiresStudent},
            {weekendOnly},
            {isActive}
        ) AS "Value"
        """)
            .SingleAsync();
    }

    public Task<int?> DeleteDiscountAsync(
    int productId,
    int discountId)
    {
        return Database.SqlQuery<int?>($"""
        SELECT delete_discount(
            {productId},
            {discountId}
        ) AS "Value"
        """)
            .SingleAsync();
    }
    public Task<int> CreateOrderAsync(
    int customerId,
    IEnumerable<CreateOrderItemRequest> items)
    {
        var orderItems = items.ToArray();

        var productIds = orderItems
            .Select(i => i.ProductId)
            .ToArray();

        var quantities = orderItems
            .Select(i => i.Quantity)
            .ToArray();

        return Database.SqlQuery<int>($"""
        SELECT create_order(
            {customerId},
            {productIds},
            {quantities}
        ) AS "Value"
        """)
            .SingleAsync();
    }

    public Task<Order?> GetOrderAsync(int orderId)
    {
        return Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.Id == orderId);
    }
}