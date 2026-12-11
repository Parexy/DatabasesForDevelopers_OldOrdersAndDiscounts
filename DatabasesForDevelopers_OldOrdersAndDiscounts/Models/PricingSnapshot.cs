namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

public record PricingSnapshot(
    int ProductId,
    decimal BasePrice,
    decimal DiscountPercentage,
    decimal EffectivePrice,
    int PricingVersion,
    DateTime CalculatedAt,
    DateTime ValidUntil
);