namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

public class Product
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public decimal BasePrice { get; set; }

    public int PricingVersion { get; set; } = 1;

    public ICollection<Discount> Discounts { get; set; } = [];
}