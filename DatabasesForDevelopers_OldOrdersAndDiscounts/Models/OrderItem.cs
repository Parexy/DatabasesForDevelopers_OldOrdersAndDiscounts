namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }

    public int ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal BaseUnitPrice { get; set; }

    public decimal DiscountPercentage { get; set; }

    public decimal FinalUnitPrice { get; set; }

    public int PricingVersion { get; set; }

    public Order Order { get; set; } = null!;

    public Product Product { get; set; } = null!;
}