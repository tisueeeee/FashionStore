using System.ComponentModel.DataAnnotations;
using FashionStore.Models.Enums;

namespace FashionStore.Models.ViewModels;

/// <summary>What the buyer posts when asking for a refund.</summary>
public class RefundFormViewModel
{
    public int VendorOrderId { get; set; }

    [Required, StringLength(1000, MinimumLength = 20, ErrorMessage = "Please explain what is wrong (20 to 1000 characters).")]
    public string Reason { get; set; } = "";

    public List<IFormFile> Photos { get; set; } = new();
}

/// <summary>What the "request a refund" page shows.</summary>
public class RefundNewViewModel
{
    public int VendorOrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public string BrandName { get; set; } = "";
    public decimal Amount { get; set; }
    public List<string> ItemLines { get; set; } = new();
    public string Reason { get; set; } = "";
    public int WindowDays { get; set; }
    public int MaxPhotos { get; set; }
}

public class RefundRowViewModel
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public string BrandName { get; set; } = "";
    public decimal Amount { get; set; }
    public RefundRequestStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public int PhotoCount { get; set; }
}

public class RefundListViewModel
{
    public List<RefundRowViewModel> Items { get; set; } = new();
    /// <summary>"waiting" (needs an answer) or "all".</summary>
    public string Tab { get; set; } = "waiting";
    public int WaitingCount { get; set; }
}
