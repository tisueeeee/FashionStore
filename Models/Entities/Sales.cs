using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FashionStore.Models.Enums;

namespace FashionStore.Models.Entities;

// ───────── Cart (persisted in DB; survives logout / device change) ─────────
public class Cart
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;
    public ICollection<CartItem> Items { get; set; } = new List<CartItem>();
}

public class CartItem
{
    public int Id { get; set; }
    public int CartId { get; set; }
    public int SkuId { get; set; }
    public int Quantity { get; set; }

    public Cart Cart { get; set; } = null!;
    public ProductSku Sku { get; set; } = null!;
}

// ───────── Order: one checkout = one Order, split into one VendorOrder per shop ─────────
public class Order
{
    public int Id { get; set; }
    [Required, MaxLength(30)] public string OrderNumber { get; set; } = "";
    public int BuyerId { get; set; }

    [Required, MaxLength(150)] public string ShippingName { get; set; } = "";
    [Required, MaxLength(30)] public string ShippingPhone { get; set; } = "";
    [Required, MaxLength(500)] public string ShippingAddress { get; set; } = "";
    [MaxLength(1000)] public string? Note { get; set; }

    public decimal Subtotal { get; set; }
    public decimal ShippingTotal { get; set; }
    public decimal DiscountTotal { get; set; }       // vendor discounts + platform discount
    public decimal GrandTotal { get; set; }          // what the buyer actually pays

    public int? PlatformPromotionId { get; set; }
    public decimal PlatformDiscount { get; set; }    // paid by the platform, not by vendors

    public OrderStatus Status { get; set; } = OrderStatus.PendingPayment;
    public PaymentPlanType PaymentPlan { get; set; } = PaymentPlanType.Full;
    public int InstallmentMonths { get; set; } = 1;
    /// <summary>Timestamp until which inventory is temporarily held exclusively for this order.</summary>
    public DateTime? ReservationExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }

    public ApplicationUser Buyer { get; set; } = null!;
    public Promotion? PlatformPromotion { get; set; }
    public InstallmentPlan? InstallmentPlan { get; set; }
    public ICollection<VendorOrder> VendorOrders { get; set; } = new List<VendorOrder>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}

/// <summary>The part of an order that belongs to one vendor; vendors update its shipping status.</summary>
public class VendorOrder
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int VendorId { get; set; }

    public decimal Subtotal { get; set; }
    public decimal ShippingFee { get; set; }

    public int? VendorPromotionId { get; set; }
    public decimal VendorDiscount { get; set; }          // funded by the vendor (their own promo)
    public decimal PlatformDiscountShare { get; set; }   // funded by the platform (admin promo, allocated pro-rata)

    public FulfillmentStatus Status { get; set; } = FulfillmentStatus.Pending;
    [MaxLength(100)] public string? TrackingNumber { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Amount the buyer pays for this vendor's part.</summary>
    [NotMapped] public decimal Total => Subtotal + ShippingFee - VendorDiscount - PlatformDiscountShare;
    /// <summary>Amount the vendor receives: platform-funded discounts do NOT reduce it.</summary>
    [NotMapped] public decimal VendorPayout => Subtotal + ShippingFee - VendorDiscount;

    public Order Order { get; set; } = null!;
    public Vendor Vendor { get; set; } = null!;
    public Promotion? VendorPromotion { get; set; }
    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public RefundRequest? RefundRequest { get; set; }
}

/// <summary>Snapshot of what was bought (name/price copied so later edits don't change history).</summary>
public class OrderItem
{
    public int Id { get; set; }
    public int VendorOrderId { get; set; }
    public int ProductId { get; set; }
    public int SkuId { get; set; }
    [Required, MaxLength(200)] public string ProductName { get; set; } = "";
    [Required, MaxLength(20)] public string Size { get; set; } = "";
    [Required, MaxLength(40)] public string Color { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }

    [NotMapped] public decimal LineTotal => UnitPrice * Quantity;

    public VendorOrder VendorOrder { get; set; } = null!;
    public Product Product { get; set; } = null!;
    public ProductSku Sku { get; set; } = null!;
}

public class Payment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int? InstallmentId { get; set; }
    [Required, MaxLength(20)] public string Provider { get; set; } = "Stripe";
    [MaxLength(255)] public string? StripeCheckoutSessionId { get; set; }
    [MaxLength(255)] public string? StripePaymentIntentId { get; set; }
    public decimal Amount { get; set; }
    public decimal RefundedAmount { get; set; }
    [Required, MaxLength(3)] public string Currency { get; set; } = "myr";
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    [MaxLength(4)] public string? CardLast4 { get; set; }
    [MaxLength(500)] public string? ReceiptUrl { get; set; }      // Stripe-hosted receipt
    [MaxLength(40)] public string? ReceiptNumber { get; set; }    // our own e-receipt number
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }

    public Order Order { get; set; } = null!;
    public Installment? Installment { get; set; }
}

/// <summary>Zero-interest installment schedule attached to an Order when the buyer chooses split payments.</summary>
public class InstallmentPlan
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public decimal TotalAmount { get; set; }
    public int InstallmentCount { get; set; }
    public int PaidCount { get; set; }
    public decimal PaidAmount { get; set; }
    public InstallmentPlanStatus Status { get; set; } = InstallmentPlanStatus.Active;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }

    [NotMapped] public decimal RemainingAmount => Math.Max(0m, TotalAmount - PaidAmount);

    public Order Order { get; set; } = null!;
    public ICollection<Installment> Installments { get; set; } = new List<Installment>();
}

/// <summary>One scheduled installment payment belonging to an InstallmentPlan.</summary>
public class Installment
{
    public int Id { get; set; }
    public int InstallmentPlanId { get; set; }
    public int InstallmentNumber { get; set; }
    public decimal Amount { get; set; }
    public DateTime DueDate { get; set; }
    public InstallmentStatus Status { get; set; } = InstallmentStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }

    public InstallmentPlan InstallmentPlan { get; set; } = null!;
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}

/// <summary>Stripe retries webhooks; storing event ids makes processing idempotent (no double stock deduction).</summary>
public class ProcessedStripeEvent
{
    [Key, MaxLength(100)] public string EventId { get; set; } = "";
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Feeds the admin dashboard's "platform activities" list.</summary>
public class ActivityLog
{
    public long Id { get; set; }
    public int? UserId { get; set; }
    [Required, MaxLength(60)] public string Action { get; set; } = "";
    [MaxLength(60)] public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    [MaxLength(1000)] public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser? User { get; set; }
}
