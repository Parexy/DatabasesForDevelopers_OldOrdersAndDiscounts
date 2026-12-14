namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Redis;

public enum PricingCacheStrategy
{
    TtlOnly,
    Invalidation,
    VersionCheck
}