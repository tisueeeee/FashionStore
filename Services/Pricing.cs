using FashionStore.Models.Entities;
using FashionStore.Models.Enums;

namespace FashionStore.Services;

/// <summary>One shop's part of the cart, before discounts.</summary>
public class GroupInput
{
    public int VendorId { get; set; }
    public string BrandName { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal ShippingFee { get; set; }
}

public class PricedGroup
{
    public int VendorId { get; set; }
    public string BrandName { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal ShippingFee { get; set; }

    public int? VendorPromotionId { get; set; }
    public string? VendorPromoCode { get; set; }
    /// <summary>Discount from the shop's own code. The shop pays for it.</summary>
    public decimal VendorDiscount { get; set; }
    /// <summary>This shop's share of the platform (admin) discount. The platform pays for it, not the shop.</summary>
    public decimal PlatformShare { get; set; }

    public decimal Total => Subtotal + ShippingFee - VendorDiscount - PlatformShare;
}

public class PricingResult
{
    public List<PricedGroup> Groups { get; } = new();
    public Promotion? PlatformPromo { get; set; }
    public decimal PlatformDiscount { get; set; }

    /// <summary>Codes that were accepted, in the order they were typed.</summary>
    public List<string> AcceptedCodes { get; } = new();
    public List<(string Code, string Message)> Rejections { get; } = new();

    public decimal Subtotal => Groups.Sum(g => g.Subtotal);
    public decimal ShippingTotal => Groups.Sum(g => g.ShippingFee);
    public decimal VendorDiscountTotal => Groups.Sum(g => g.VendorDiscount);
    public decimal DiscountTotal => VendorDiscountTotal + PlatformDiscount;
    public decimal GrandTotal => Subtotal + ShippingTotal - DiscountTotal;
}

/// <summary>
/// How a cart becomes a price. The rules, in plain words:
///  1. Vendor code (created by a shop): works only on THAT shop's items, one code per shop.
///     Its minimum spend is checked against that shop's items. The shop pays for the discount.
///  2. Platform code (created by an admin): works on the whole cart, one code per order.
///     It is calculated on what is left after vendor codes, and shared between the shops in proportion
///     to what each shop's items cost. The PLATFORM pays for it - shops still receive their full price.
///  3. Discounts never apply to shipping and can never take an item total below zero.
///  4. Percentage code: value is a % (10 = 10% off), optionally capped by MaxDiscountAmount.
///     Fixed code: value is money (20 = RM20 off), never more than the amount it is applied to.
/// </summary>
public static class Pricing
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal Discount(Promotion promo, decimal baseAmount)
    {
        decimal off;
        if (promo.DiscountType == DiscountType.Percentage)
        {
            off = Round(baseAmount * promo.DiscountValue / 100m);
            if (promo.MaxDiscountAmount.HasValue) off = Math.Min(off, promo.MaxDiscountAmount.Value);
        }
        else
        {
            off = promo.DiscountValue;
        }
        return Round(Math.Max(0m, Math.Min(off, baseAmount)));
    }

    /// <summary>Returns the reason a code cannot be used right now, or null if it can.</summary>
    public static string? WhyNotUsable(Promotion p, DateTime nowUtc, decimal spend, string? shopName)
    {
        if (!p.IsActive) return $"Code {p.Code} is not active.";
        if (nowUtc < p.StartsAt) return $"Code {p.Code} has not started yet.";
        if (nowUtc > p.EndsAt) return $"Code {p.Code} has expired.";
        if (p.UsageLimit.HasValue && p.UsedCount >= p.UsageLimit.Value) return $"Code {p.Code} has been fully redeemed.";
        if (p.MinOrderAmount is > 0 && spend < p.MinOrderAmount.Value)
            return $"Code {p.Code} needs a minimum spend of {Money.Format(p.MinOrderAmount.Value)}"
                   + (shopName != null ? $" at {shopName}." : ".");
        return null;
    }

    public static PricingResult Calculate(IReadOnlyList<GroupInput> groups, IReadOnlyList<(string Code, Promotion? Promo)> codes, DateTime nowUtc)
    {
        var result = new PricingResult();
        foreach (var g in groups)
            result.Groups.Add(new PricedGroup { VendorId = g.VendorId, BrandName = g.BrandName, Subtotal = g.Subtotal, ShippingFee = g.ShippingFee });

        var itemsTotal = result.Subtotal;

        // 1. vendor codes first
        foreach (var (code, promo) in codes.Where(c => c.Promo == null || c.Promo.Scope == PromotionScope.Vendor))
        {
            if (promo == null) { result.Rejections.Add((code, $"Code {code} was not found.")); continue; }

            var group = result.Groups.FirstOrDefault(x => x.VendorId == promo.VendorId);
            if (group == null) { result.Rejections.Add((code, $"Code {code} is not valid for the shops in your cart.")); continue; }
            if (group.VendorPromotionId != null) { result.Rejections.Add((code, $"{group.BrandName} already has a code applied (one code per shop).")); continue; }

            var why = WhyNotUsable(promo, nowUtc, group.Subtotal, group.BrandName);
            if (why != null) { result.Rejections.Add((code, why)); continue; }

            var off = Discount(promo, group.Subtotal);
            if (off <= 0) { result.Rejections.Add((code, $"Code {code} gives no discount on this order.")); continue; }

            group.VendorPromotionId = promo.Id;
            group.VendorPromoCode = promo.Code;
            group.VendorDiscount = off;
            result.AcceptedCodes.Add(promo.Code);
        }

        // 2. platform code (whole cart)
        foreach (var (code, promo) in codes.Where(c => c.Promo is { Scope: PromotionScope.Platform }))
        {
            if (result.PlatformPromo != null) { result.Rejections.Add((code, "Only one site-wide code can be used per order.")); continue; }

            var why = WhyNotUsable(promo!, nowUtc, itemsTotal, null);
            if (why != null) { result.Rejections.Add((code, why)); continue; }

            var remaining = result.Groups.Sum(g => g.Subtotal - g.VendorDiscount);
            var off = Discount(promo!, remaining);
            if (off <= 0) { result.Rejections.Add((code, $"Code {code} gives no discount on this order.")); continue; }

            result.PlatformPromo = promo;
            result.PlatformDiscount = off;
            result.AcceptedCodes.Add(promo!.Code);

            // share it between the shops in proportion to what their items cost (last shop takes the rounding rest)
            var left = off;
            for (var i = 0; i < result.Groups.Count; i++)
            {
                var g = result.Groups[i];
                var weight = g.Subtotal - g.VendorDiscount;
                var share = i == result.Groups.Count - 1 ? left : Round(off * weight / remaining);
                share = Math.Min(share, left);
                g.PlatformShare = share;
                left -= share;
            }
        }

        return result;
    }
}
