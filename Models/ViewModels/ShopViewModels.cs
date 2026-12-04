using System.ComponentModel.DataAnnotations;

namespace FashionStore.Models.ViewModels;

public class ShopFilterOption
{
    public string Value { get; set; } = "";
    public string Label { get; set; } = "";
}

public class ProductCardViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? ImagePath { get; set; }
    public string CategoryName { get; set; } = "";
    public string Brand { get; set; } = "";
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool InStock { get; set; }
    public double? AvgRating { get; set; }
    public int ReviewCount { get; set; }
}

public class ShopIndexViewModel
{
    public List<ProductCardViewModel> Items { get; set; } = new();
    public List<ShopFilterOption> Categories { get; set; } = new();
    public List<string> Brands { get; set; } = new();
    public List<string> Sizes { get; set; } = new();
    public List<string> Colors { get; set; } = new();

    public string? Category { get; set; }
    public string? Brand { get; set; }
    public string? Size { get; set; }
    public string? Color { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public string? Q { get; set; }
    public string Sort { get; set; } = "newest";

    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int Total { get; set; }

    public bool HasFilters => Category != null || Brand != null || Size != null || Color != null
                              || MinPrice != null || MaxPrice != null || !string.IsNullOrEmpty(Q);
}

public class SkuOptionViewModel
{
    public int Id { get; set; }
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public decimal Price { get; set; }
    public int Stock { get; set; }
}

public class ReviewItemViewModel
{
    public string Reviewer { get; set; } = "";
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public string? ImagePath { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<string> Photos { get; set; } = new();
}

public class ReviewInputModel
{
    [Range(1, 5, ErrorMessage = "Please choose 1 to 5 stars.")]
    public int Rating { get; set; }

    [StringLength(2000)]
    public string? Comment { get; set; }

<<<<<<< HEAD
    /// <summary>A photo of the product as received. Required when writing a new review; optional when
    /// updating one that already has a photo (the old photo is kept unless a new one is chosen).</summary>
    public IFormFile? Photo { get; set; }

    /// <summary>Set by the GET action when the reviewer already has a saved photo, so the view knows
    /// the upload is optional this time and can show a thumbnail of what is already on file.</summary>
    public string? ExistingImagePath { get; set; }
=======
    public List<IFormFile>? Photos { get; set; }
    public List<string> ExistingPhotos { get; set; } = new();
    public List<string> RemovePhotos { get; set; } = new();
>>>>>>> e6bc9aa (Add category search, review photos, and vendor review email notifications)
}

/// <summary>Why the review box looks the way it does.</summary>
public enum ReviewState { LoginRequired, OwnProduct, NotPurchased, AwaitingDelivery, CanReview }

public class ProductDetailsViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string? ImagePath { get; set; }
    public string CategoryName { get; set; } = "";
    public string CategoryCode { get; set; } = "";
    public string Brand { get; set; } = "";
    public bool IsOwnProduct { get; set; }
    public List<SkuOptionViewModel> Skus { get; set; } = new();
    public double? AvgRating { get; set; }
    public List<ReviewItemViewModel> Reviews { get; set; } = new();
    public ReviewState ReviewState { get; set; }
    public ReviewInputModel MyReview { get; set; } = new();
    public bool HasMyReview { get; set; }
    public List<ProductCardViewModel> Related { get; set; } = new();
}

// ───── Cart ─────
public class CartLineViewModel
{
    public int ItemId { get; set; }
    public int SkuId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public string? ImagePath { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public int Stock { get; set; }
    /// <summary>Set when the line cannot be bought as it is (sold out, not enough stock, no longer sold).</summary>
    public string? Problem { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public class CartGroupViewModel
{
    public int VendorId { get; set; }
    public string BrandName { get; set; } = "";
    public List<CartLineViewModel> Lines { get; set; } = new();
    public decimal ShippingFee { get; set; }
    public decimal Subtotal => Lines.Sum(l => l.LineTotal);
    public decimal Total => Subtotal + ShippingFee;
}

public class CartViewModel
{
    public List<CartGroupViewModel> Groups { get; set; } = new();
    public bool IsEmpty => Groups.Count == 0;
    public int ItemCount => Groups.Sum(g => g.Lines.Sum(l => l.Quantity));
    public decimal Subtotal => Groups.Sum(g => g.Subtotal);
    public decimal ShippingTotal => Groups.Sum(g => g.ShippingFee);
    public decimal GrandTotal => Subtotal + ShippingTotal;
    public bool HasProblems => Groups.Any(g => g.Lines.Any(l => l.Problem != null));
}

public class NavMenuViewModel
{
    public List<ShopFilterOption> Categories { get; set; } = new();
}

public class HomeViewModel
{
    public List<ProductCardViewModel> Featured { get; set; } = new();
}
