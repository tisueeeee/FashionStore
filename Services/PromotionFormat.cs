using FashionStore.Models.Entities;
using FashionStore.Models.Enums;

namespace FashionStore.Services;

/// <summary>Turns a Promotion into plain English for lists and checkout, e.g. "10% off (up to RM 50.00)".</summary>
public static class PromotionFormat
{
    public static string Discount(Promotion p, string cur)
    {
        if (p.DiscountType == DiscountType.FixedAmount)
            return $"{cur} {p.DiscountValue:N2} off";

        var text = $"{p.DiscountValue:0.##}% off";
        if (p.MaxDiscountAmount.HasValue) text += $" (up to {cur} {p.MaxDiscountAmount.Value:N2})";
        return text;
    }

    public static string MinimumSpend(Promotion p, string cur) =>
        p.MinOrderAmount is > 0 ? $"Minimum spend {cur} {p.MinOrderAmount.Value:N2}" : "No minimum spend";

    public static string Coupons(Promotion p) =>
        p.UsageLimit.HasValue
            ? $"{Math.Max(0, p.UsageLimit.Value - p.UsedCount)} left of {p.UsageLimit.Value}"
            : "Unlimited";
}
