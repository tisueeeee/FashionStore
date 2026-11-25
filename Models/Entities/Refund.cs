using System.ComponentModel.DataAnnotations;
using FashionStore.Models.Enums;

namespace FashionStore.Models.Entities;

/// <summary>
/// A buyer's request to get the money back for ONE shop's part of an order (VendorOrder).
/// Flow: buyer asks (reason + photos) -> shop accepts (refund at once) or rejects -> an admin then decides.
/// The money itself is returned by PaymentService.RefundAmountAsync (Stripe).
/// </summary>
public class RefundRequest
{
    public int Id { get; set; }
    public int VendorOrderId { get; set; }          // unique: one request per shop order
    public int BuyerId { get; set; }

    [Required, MaxLength(1000)] public string Reason { get; set; } = "";
    /// <summary>What the buyer paid for that shop's part (items + shipping - discounts).</summary>
    public decimal Amount { get; set; }
    public RefundRequestStatus Status { get; set; } = RefundRequestStatus.PendingVendor;

    // the shop's answer (only filled when it REJECTS; accepting refunds straight away)
    [MaxLength(1000)] public string? VendorResponse { get; set; }
    public DateTime? VendorRespondedAt { get; set; }

    // the admin's final decision
    public int? DecidedByAdminId { get; set; }
    [MaxLength(1000)] public string? AdminNote { get; set; }
    public DateTime? AdminDecidedAt { get; set; }

    // result
    public bool RestockItems { get; set; }
    [MaxLength(255)] public string? StripeRefundId { get; set; }
    public DateTime? RefundedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public VendorOrder VendorOrder { get; set; } = null!;
    public ApplicationUser Buyer { get; set; } = null!;
    public ApplicationUser? DecidedByAdmin { get; set; }
    public ICollection<RefundPhoto> Photos { get; set; } = new List<RefundPhoto>();
}

/// <summary>Evidence photo attached to a refund request (1 to 5 per request).</summary>
public class RefundPhoto
{
    public int Id { get; set; }
    public int RefundRequestId { get; set; }
    [Required, MaxLength(255)] public string ImagePath { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public RefundRequest RefundRequest { get; set; } = null!;
}
