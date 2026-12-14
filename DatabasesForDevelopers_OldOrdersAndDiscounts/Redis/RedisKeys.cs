using StackExchange.Redis;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Redis;

public static class RedisKeys
{
    private static string Prefix(
        int productId,
        PricingCacheStrategy strategy)
    {
        return $"pricing:{strategy}:{{{productId}}}";
    }

    public static RedisKey Pricing(
        int productId,
        bool forStudent,
        PricingCacheStrategy strategy)
    {
        var category = forStudent ? "student" : "regular";

        return $"{Prefix(productId, strategy)}:{category}";
    }

    public static RedisKey PricingVersion(
        int productId,
        PricingCacheStrategy strategy)
    {
        return $"{Prefix(productId, strategy)}:version";
    }

    public static RedisKey[] PricingKeys(
        int productId,
        PricingCacheStrategy strategy)
    {
        return
        [
            Pricing(productId, false, strategy),
            Pricing(productId, true, strategy)
        ];
    }

    public static RedisKey[] VersionedKeys(int productId)
    {
        const PricingCacheStrategy strategy =
            PricingCacheStrategy.VersionCheck;

        return
        [
            Pricing(productId, false, strategy),
            Pricing(productId, true, strategy),
            PricingVersion(productId, strategy)
        ];
    }
}