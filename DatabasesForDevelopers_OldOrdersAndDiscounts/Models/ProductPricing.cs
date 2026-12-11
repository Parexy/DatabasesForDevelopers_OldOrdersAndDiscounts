namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

public class ProductPricing
{
    public int ProductId { get; set; }

    public string Name { get; set; } = string.Empty;

    public decimal BasePrice { get; set; }

    public decimal DiscountPercentage { get; set; }

    public decimal EffectivePrice { get; set; }

    public int PricingVersion { get; set; }

    public DateTime CalculatedAt { get; set; }

    public DateTime? NextPricingChange { get; set; }

    public DateTime ValidUntil { get; set; }

    public bool ForStudent { get; set; }
}