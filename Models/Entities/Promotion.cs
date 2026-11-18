using System.ComponentModel.DataAnnotations;
using FashionStore.Models.Enums;

namespace FashionStore.Models.Entities;

public class Promotion
{
    public int Id { get; set; }
    [Required, MaxLength(40)] public string Code { get; set; } = "";
    [MaxLength(300)] public string? Description { get; set; }

    public PromotionScope Scope { get; set; }
    /// <summary>Null when Scope = Platform; required when Scope = Vendor.</summary>
    public int? VendorId { get; set; }

    /// <summary>Percentage or FixedAmount - see <see cref="Enums.DiscountType"/>.</summary>
    public DiscountType DiscountType { get; set; }

    /// <summary>Percentage: 1-100 (10 = "10% off").  FixedAmount: money (20 = "RM 20 off").</summary>
    public decimal DiscountValue { get; set; }

    /// <summary>Minimum spend: the order's items subtotal must reach this for the code to work. Null = no minimum.</summary>
    public decimal? MinOrderAmount { get; set; }

    /// <summary>Only for Percentage codes: the most money one order can save (e.g. "10% off, up to RM 50"). Null = no cap.
    /// Always null for FixedAmount codes.</summary>
    public decimal? MaxDiscountAmount { get; set; }

    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }

    /// <summary>Number of coupons: how many times the code can be used in total, by all customers together
    /// (100 = the first 100 orders). Null = unlimited.</summary>
    public int? UsageLimit { get; set; }

    /// <summary>How many times the code has been used so far (goes up when an order is paid).</summary>
    public int UsedCount { get; set; }
    public bool IsActive { get; set; } = true;

    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Vendor? Vendor { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
}
