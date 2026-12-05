using System.ComponentModel.DataAnnotations;
using FashionStore.Models.Enums;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace FashionStore.Models.ViewModels;

// ───── Dashboard ─────
public class LowStockItem
{
    public int SkuId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public int Stock { get; set; }
}

public class TopProductStat
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Revenue { get; set; }
}

public class VendorDashboardViewModel
{
    public string BrandName { get; set; } = "";
    public string? LogoPath { get; set; }
    public int ProductCount { get; set; }
    public int OutOfStockCount { get; set; }
    public int LowStockCount { get; set; }
    public int PendingShipmentCount { get; set; }
    public int RefundsToAnswer { get; set; }
    public int ShippedCount { get; set; }
    public int ActivePromotions { get; set; }
    public decimal Revenue { get; set; }
    public int LowStockThreshold { get; set; }
    public List<LowStockItem> LowStock { get; set; } = new();
    public List<DayStat> RevenueTrend { get; set; } = new();
    public List<TopProductStat> TopProducts { get; set; } = new();
}

// ───── Brand profile ─────
public class VendorProfileViewModel
{
    [Required, StringLength(100), Display(Name = "Brand / shop name")]
    public string BrandName { get; set; } = "";

    [StringLength(2000)]
    public string? Description { get; set; }

    [EmailAddress, StringLength(180), Display(Name = "Contact email")]
    public string? ContactEmail { get; set; }

    public string? LogoPath { get; set; }

    [Display(Name = "New logo")]
    public IFormFile? LogoFile { get; set; }

    [Display(Name = "Remove current logo")]
    public bool RemoveLogo { get; set; }
}

// ───── Products ─────
public class ProductRowViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public string? ImagePath { get; set; }
    public bool IsActive { get; set; }
    public int SkuCount { get; set; }
    public int TotalStock { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
}

public class ProductListViewModel
{
    public List<ProductRowViewModel> Items { get; set; } = new();
    public string? Search { get; set; }
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int Total { get; set; }
}

public class SkuInputModel
{
    public int? Id { get; set; }

    [StringLength(50), Display(Name = "SKU code")]
    public string? SkuCode { get; set; }

    [Required, StringLength(20)]
    public string Size { get; set; } = "";

    [Required, StringLength(40), Display(Name = "Colour")]
    public string Color { get; set; } = "";

    [Range(typeof(decimal), "0.01", "1000000", ErrorMessage = "Price must be greater than 0.")]
    public decimal Price { get; set; }

    [Range(0, 100000, ErrorMessage = "Stock must be between 0 and 100000.")]
    [Display(Name = "Stock")]
    public int StockQuantity { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Base64 of the row version loaded with the form; detects a sale that happened while editing.</summary>
    public string? RowVersion { get; set; }
}

public class ProductFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(200)]
    public string Name { get; set; } = "";

    [StringLength(8000)]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Please choose a category.")]
    [Display(Name = "Category")]
    public int CategoryId { get; set; }

    [Display(Name = "Visible in the shop")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Product image")]
    public IFormFile? ImageFile { get; set; }
    public string? CurrentImagePath { get; set; }

    [Display(Name = "Remove current image")]
    public bool RemoveImage { get; set; }

    public List<SkuInputModel> Skus { get; set; } = new();

    [ValidateNever]
    public List<SelectListItem> Categories { get; set; } = new();
}

public class InventoryRowViewModel
{
    public int SkuId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string SkuCode { get; set; } = "";
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public int Stock { get; set; }
    public bool IsActive { get; set; }
    public string RowVersion { get; set; } = "";
}

public class InventoryViewModel
{
    public List<InventoryRowViewModel> Rows { get; set; } = new();
    public bool LowOnly { get; set; }
    public int Threshold { get; set; }
    public string? Search { get; set; }
}

// ───── Promotions ─────
public class PromotionRowViewModel
{
    public Models.Entities.Promotion Promotion { get; set; } = null!;
    public string Status { get; set; } = "";
}

public class PromotionFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(40)]
    [RegularExpression(@"^[A-Za-z0-9_-]{3,40}$", ErrorMessage = "Use 3-40 letters, digits, - or _ (no spaces).")]
    [Display(Name = "Promo code")]
    public string Code { get; set; } = "";

    [StringLength(300)]
    public string? Description { get; set; }

    [Display(Name = "Discount type")]
    public DiscountType DiscountType { get; set; } = DiscountType.Percentage;

    [Range(typeof(decimal), "0.01", "1000000", ErrorMessage = "Discount must be greater than 0.")]
    [Display(Name = "Discount")]
    public decimal DiscountValue { get; set; }

    [Range(typeof(decimal), "0", "1000000")]
    [Display(Name = "Minimum spend (optional)")]
    public decimal? MinOrderAmount { get; set; }

    [Range(typeof(decimal), "0.01", "1000000")]
    [Display(Name = "Maximum discount (optional)")]
    public decimal? MaxDiscountAmount { get; set; }

    [Required(ErrorMessage = "Start date is required.")]
    [DataType(DataType.Date), DisplayFormat(DataFormatString = "{0:yyyy-MM-dd}", ApplyFormatInEditMode = true)]
    [Display(Name = "First valid day")]
    public DateTime StartDate { get; set; }

    [Required(ErrorMessage = "End date is required.")]
    [DataType(DataType.Date), DisplayFormat(DataFormatString = "{0:yyyy-MM-dd}", ApplyFormatInEditMode = true)]
    [Display(Name = "Last valid day")]
    public DateTime EndDate { get; set; }

    [Range(1, 1000000)]
    [Display(Name = "Number of coupons available (optional)")]
    public int? UsageLimit { get; set; }

    [Display(Name = "Turn this promotion on")]
    public bool IsActive { get; set; } = true;

    /// <summary>Once a code has been used, its code and discount are frozen.</summary>
    public bool IsLocked { get; set; }
}

// ───── Orders ─────
public class VendorOrderRowViewModel
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int ItemCount { get; set; }
    public decimal Payout { get; set; }
    public FulfillmentStatus Status { get; set; }
}

public class VendorOrderListViewModel
{
    public List<VendorOrderRowViewModel> Items { get; set; } = new();
    public FulfillmentStatus? Status { get; set; }
    public int Page { get; set; }
    public int TotalPages { get; set; }
}

// ───── Admin: categories ─────
public class CategoryRowViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string CategoryCode { get; set; } = "";
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int ProductCount { get; set; }
    public int VendorCount { get; set; }
}

public class CategoryFormViewModel
{
    public int? Id { get; set; }

    [Required, StringLength(80)]
    [Display(Name = "Category name")]
    public string Name { get; set; } = "";

    [Required, StringLength(20)]
    [RegularExpression(@"^[A-Za-z0-9_\-]+$", ErrorMessage = "Use letters, digits, dashes or underscores only (e.g. SHIRT).")]
    [Display(Name = "Category code")]
    public string CategoryCode { get; set; } = "";

    [Display(Name = "Sort order")]
    public int SortOrder { get; set; }
}
