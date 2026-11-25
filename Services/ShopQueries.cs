using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;

namespace FashionStore.Services;

public static class ShopQueries
{
    /// <summary>Products customers may see: switched on, from an active shop, with at least one active variant.</summary>
    public static IQueryable<Product> Visible(AppDbContext db) =>
        db.Products.Where(p => p.IsActive
                               && p.Vendor.Status == VendorStatus.Active
                               && p.Skus.Any(s => s.IsActive));

    public static IQueryable<ProductCardViewModel> ToCards(this IQueryable<Product> query) =>
        query.Select(p => new ProductCardViewModel
        {
            Id = p.Id,
            Name = p.Name,
            ImagePath = p.ImagePath,
            CategoryName = p.Category.Name,
            Brand = p.Vendor.BrandName,
            MinPrice = p.Skus.Where(s => s.IsActive).Min(s => (decimal?)s.Price),
            MaxPrice = p.Skus.Where(s => s.IsActive).Max(s => (decimal?)s.Price),
            InStock = p.Skus.Any(s => s.IsActive && (s.StockQuantity - s.ReservedQuantity) > 0),
            AvgRating = p.Reviews.Average(r => (double?)r.Rating),
            ReviewCount = p.Reviews.Count()
        });
}
