namespace FashionStore.Models.Enums;

public static class Roles
{
    public const string Buyer = "Buyer";    // every user has this
    public const string Vendor = "Vendor";  // buyer who opened a shop
    public const string Admin = "Admin";    // only another Admin can grant this
    public static readonly string[] All = [Buyer, Vendor, Admin];
}

public enum VendorStatus { Pending, Active, Suspended, Rejected }

/// <summary>Platform = created by admin, valid for all shops, cost borne by platform.
/// Vendor = created by a vendor, valid only for that vendor's products, cost borne by that vendor.</summary>
public enum PromotionScope { Platform, Vendor }

/// <summary>How a promotion reduces the price.
/// Percentage  : takes a % off. DiscountValue = 10 means "10% off". It grows with the order:
///               10% off RM 200 = RM 20, 10% off RM 500 = RM 50. A cap (MaxDiscountAmount) can limit it.
/// FixedAmount : takes a set amount off. DiscountValue = 20 means "RM 20 off", whatever the order total
///               (never more than the order itself). MaxDiscountAmount is not used.</summary>
public enum DiscountType { Percentage, FixedAmount }

public enum OrderStatus { PendingPayment, Paid, Cancelled, Refunded }

public enum FulfillmentStatus { Pending, Shipped, Delivered, Cancelled, Refunded }

/// <summary>Where a refund request is in its journey.
/// PendingVendor   : sent by the buyer, waiting for the shop to answer.
/// PendingAdmin    : the shop rejected it, so an admin decides (final).
/// Refunded        : money returned (accepted by the shop, or approved by the admin).
/// RejectedByAdmin : the admin turned it down (final).
/// Withdrawn       : the buyer cancelled the request.</summary>
public enum RefundRequestStatus { PendingVendor, PendingAdmin, Refunded, RejectedByAdmin, Withdrawn }

public enum PaymentStatus { Pending, Succeeded, Failed, Refunded }

public enum PaymentPlanType { Full, Installment }

public enum InstallmentPlanStatus { Active, Completed, Cancelled, Refunded }

public enum InstallmentStatus { Pending, Paid, Overdue, Cancelled, Refunded }

/// <summary>Types of security tokens used for MFA, account security, and session management.</summary>
public enum SecurityTokenType
{
    MfaEmailOtp,
    MfaSmsOtp,
    MfaAuthenticatorKey,
    MfaRecoveryCode,
    DeviceTrustToken,
    PasswordResetToken,
    SessionSecurityToken
}
