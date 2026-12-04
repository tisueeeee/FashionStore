using System.ComponentModel.DataAnnotations;
using FashionStore.Models.Validation;
using FashionStore.Models.Enums;
using FashionStore.Services;

namespace FashionStore.Models.ViewModels;

public class CheckoutForm
{
    [Required, StringLength(150, MinimumLength = 2), Display(Name = "Full name")]
    public string ShippingName { get; set; } = "";

    [Required, StringLength(30), ContactNumber, Display(Name = "Phone")]
    public string ShippingPhone { get; set; } = "";

    [Required, StringLength(500), ShippingAddress, Display(Name = "Shipping address")]
    public string ShippingAddress { get; set; } = "";

    [StringLength(1000), Display(Name = "Note to seller (optional)")]
    public string? Note { get; set; }

    public PaymentPlanType PaymentPlan { get; set; } = PaymentPlanType.Full;
    public int InstallmentMonths { get; set; } = 3;
}

public class InstallmentOptionPreview
{
    public int Months { get; set; }
    public decimal FirstInstallmentAmount { get; set; }
    public decimal MonthlyAmount { get; set; }
    public List<InstallmentScheduleLine> Schedule { get; set; } = new();
}

public class InstallmentScheduleLine
{
    public int Number { get; set; }
    public decimal Amount { get; set; }
    public DateTime DueDateUtc { get; set; }
}

/// <summary>An address the buyer can pick again at checkout.</summary>
public class SavedAddress
{
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    /// <summary>Where it came from, e.g. "last used 12 Nov" or "your profile".</summary>
    public string Source { get; set; } = "";
}

public class CheckoutViewModel
{
    public List<SavedAddress> SavedAddresses { get; set; } = new();
    public CartViewModel Cart { get; set; } = new();
    public PricingResult Pricing { get; set; } = new();
    public CheckoutForm Form { get; set; } = new();
    public bool PaymentsConfigured { get; set; }
    public bool InstallmentsEnabled { get; set; }
    public decimal InstallmentMinAmount { get; set; }
    public List<InstallmentOptionPreview> InstallmentOptions { get; set; } = new();
}

public class OrderRowViewModel
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int ItemCount { get; set; }
    public decimal GrandTotal { get; set; }
    public OrderStatus Status { get; set; }
    public PaymentPlanType PaymentPlan { get; set; }
    public int? InstallmentsPaid { get; set; }
    public int? InstallmentCount { get; set; }
    public InstallmentPlanStatus? InstallmentPlanStatus { get; set; }
    public int ShopCount { get; set; }
    public int ShippedCount { get; set; }
    public int DeliveredCount { get; set; }
    public int RefundedCount { get; set; }
}

