using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FashionStore.Models.Enums;

namespace FashionStore.Models.Entities;

public class Vendor
{
    public int Id { get; set; }
    public int UserId { get; set; }
    [Required, MaxLength(100)] public string BrandName { get; set; } = "";
    [MaxLength(150)] public string? BusinessRegistrationName { get; set; }
    [MaxLength(50)] public string? SsmNumber { get; set; }
    [MaxLength(255)] public string? SsmDocumentPath { get; set; }
    [MaxLength(2000)] public string? Description { get; set; }
    [MaxLength(255)] public string? LogoPath { get; set; }
    [MaxLength(180)] public string? ContactEmail { get; set; }
    public VendorStatus Status { get; set; } = VendorStatus.Pending;
    [MaxLength(1000)] public string? AdminNotes { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public int? ReviewedByAdminId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;
    public ApplicationUser? ReviewedByAdmin { get; set; }
    public ICollection<Product> Products { get; set; } = new List<Product>();
    public ICollection<Promotion> Promotions { get; set; } = new List<Promotion>();
    public ICollection<VendorOrder> VendorOrders { get; set; } = new List<VendorOrder>();
}

public class Category
{
    public int Id { get; set; }
    [Required, MaxLength(80)] public string Name { get; set; } = "";
    [Required, MaxLength(20), Column(TypeName = "varchar(20)")] public string CategoryCode { get; set; } = "";
    public int SortOrder { get; set; }
    [Column(TypeName = "datetime2")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Column(TypeName = "datetime2")] public DateTime? UpdatedAt { get; set; }
    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class Product
{
    public int Id { get; set; }
    public int VendorId { get; set; }
    public int CategoryId { get; set; }
    [Required, MaxLength(200)] public string Name { get; set; } = "";
    public string? Description { get; set; }
    [MaxLength(255)] public string? ImagePath { get; set; }
    [Column(TypeName = "decimal(10,2)")] public decimal Price { get; set; }
    public int StockQty { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Column(TypeName = "datetime2")] public DateTime? UpdatedAt { get; set; }

    public Vendor Vendor { get; set; } = null!;
    public Category Category { get; set; } = null!;
    public ICollection<ProductSku> Skus { get; set; } = new List<ProductSku>();
    public ICollection<Review> Reviews { get; set; } = new List<Review>();
}

/// <summary>One purchasable variant (size + colour). Stock and price live here.
/// Vendors edit StockQuantity themselves; it is decremented automatically after successful payment.</summary>
public class ProductSku
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    [Required, MaxLength(50)] public string SkuCode { get; set; } = "";
    [Required, MaxLength(20)] public string Size { get; set; } = "Free";
    [Required, MaxLength(40)] public string Color { get; set; } = "";
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    /// <summary>Active temporary reservations held for customers during Stripe checkout.</summary>
    public int ReservedQuantity { get; set; } = 0;

    /// <summary>Actual unreserved stock available for new customers to buy.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public int AvailableStock => Math.Max(0, StockQuantity - ReservedQuantity);

    public bool IsActive { get; set; } = true;

    /// <summary>Optimistic concurrency token - prevents two buyers taking the last item.</summary>
    [Timestamp] public byte[] RowVersion { get; set; } = [];

    public Product Product { get; set; } = null!;
}

public class Review
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int UserId { get; set; }
    public int Rating { get; set; }               // 1-5 (also enforced by a DB check constraint)
    [MaxLength(2000)] public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Product Product { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
    public ICollection<ReviewPhoto> Photos { get; set; } = new List<ReviewPhoto>();
}

/// <summary>Product photo uploaded by a customer as part of a review.</summary>
public class ReviewPhoto
{
    public int Id { get; set; }
    public int ReviewId { get; set; }
    [Required, MaxLength(255)] public string ImagePath { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Review Review { get; set; } = null!;
}
