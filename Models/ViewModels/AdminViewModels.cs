using FashionStore.Models.Entities;
using FashionStore.Models.Enums;

namespace FashionStore.Models.ViewModels;

public class DayStat
{
    public string Label { get; set; } = "";
    public int Orders { get; set; }
    public decimal Amount { get; set; }
}

public class ActivityRowViewModel
{
    public DateTime Time { get; set; }
    public string User { get; set; } = "";
    public string Action { get; set; } = "";
    public string? EntityType { get; set; }
    public int? EntityId { get; set; }
    public string? Details { get; set; }
}

public class AdminOrderRowViewModel
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public string BuyerEmail { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int ShopCount { get; set; }
    public int ItemCount { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal PlatformDiscount { get; set; }
    public OrderStatus Status { get; set; }
    public PaymentPlanType PaymentPlan { get; set; }
    public int? InstallmentsPaid { get; set; }
    public int? InstallmentCount { get; set; }
}

public class AdminDashboardViewModel
{
    // people
    public int TotalUsers { get; set; }
    public int NewUsers7Days { get; set; }
    public int DisabledUsers { get; set; }
    public int AdminCount { get; set; }
    public int VendorCount { get; set; }
    public int SuspendedVendors { get; set; }
    // catalogue
    public int ProductCount { get; set; }
    public int HiddenProducts { get; set; }
    // orders
    public int PaidOrders { get; set; }
    public int UnpaidOrders { get; set; }
    public int ToShip { get; set; }
    public decimal GrossSales { get; set; }
    public decimal PlatformDiscountSpent { get; set; }
    public int ActivePlatformPromotions { get; set; }
    public int RefundsToReview { get; set; }
    public decimal RefundedTotal { get; set; }

    public List<DayStat> Days { get; set; } = new();
    public List<AdminOrderRowViewModel> RecentOrders { get; set; } = new();
    public List<ActivityRowViewModel> RecentActivity { get; set; } = new();
}

public class AdminVendorRowViewModel
{
    public int Id { get; set; }
    public string BrandName { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string OwnerEmail { get; set; } = "";
    public string? BusinessRegistrationName { get; set; }
    public string? SsmNumber { get; set; }
    public string? SsmDocumentPath { get; set; }
    public string? AdminNotes { get; set; }
    public int ProductCount { get; set; }
    public int PaidOrders { get; set; }
    public decimal Revenue { get; set; }
    public VendorStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
}

public class AdminVendorListViewModel : PagedViewModel<AdminVendorRowViewModel>
{
    public string CurrentTab { get; set; } = "all";
    public int PendingCount { get; set; }
    public int ActiveCount { get; set; }
    public int SuspendedCount { get; set; }
    public int RejectedCount { get; set; }
    public int AllCount { get; set; }
}

public class AdminPromotionRowViewModel
{
    public Promotion Promotion { get; set; } = null!;
    public string Status { get; set; } = "";
    /// <summary>What this code has cost the platform so far (sum of discounts on paid orders).</summary>
    public decimal PlatformCost { get; set; }
}

public class PagedViewModel<T>
{
    public List<T> Items { get; set; } = new();
    public string? Search { get; set; }
    public string? Filter { get; set; }
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int Total { get; set; }
}
