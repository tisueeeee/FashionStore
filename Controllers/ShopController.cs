using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>Public shop: browse + filter (category, brand, size, colour, price), product page, reviews.</summary>
public class ShopController : Controller
{
    private const int PageSize = 12;
    private static readonly string[] SizeOrder = ["XXS", "XS", "S", "M", "L", "XL", "XXL", "XXXL"];

    private readonly AppDbContext _db;
    private readonly IActivityLogger _log;

    public ShopController(AppDbContext db, IActivityLogger log)
    {
        _db = db;
        _log = log;
    }

    private int? CurrentUserId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    // ───── list + filters ─────
    [HttpGet("shop")]
    public async Task<IActionResult> Index(string? category, string? brand, string? size, string? color,
        decimal? minPrice, decimal? maxPrice, string? q, string sort = "newest", int page = 1)
    {
        category = Clean(category); brand = Clean(brand); size = Clean(size); color = Clean(color); q = Clean(q);
        page = Math.Max(1, page);
        if (minPrice < 0) minPrice = null;
        if (maxPrice < 0) maxPrice = null;
        if (minPrice > maxPrice) (minPrice, maxPrice) = (maxPrice, minPrice);

        var query = ShopQueries.Visible(_db);
        if (category != null) query = query.Where(p => p.Category.CategoryCode == category || p.Category.Name == category);
        if (brand != null) query = query.Where(p => p.Vendor.BrandName == brand);
        if (q != null) query = query.Where(p => p.Name.Contains(q) || p.Vendor.BrandName.Contains(q));

        // Size, colour and price must all match the SAME variant (e.g. "size M in black under RM100").
        if (size != null || color != null || minPrice != null || maxPrice != null)
        {
            query = query.Where(p => p.Skus.Any(s => s.IsActive
                && (size == null || s.Size == size)
                && (color == null || s.Color == color)
                && (minPrice == null || s.Price >= minPrice)
                && (maxPrice == null || s.Price <= maxPrice)));
        }

        query = sort switch
        {
            "price_asc" => query.OrderBy(p => p.Skus.Where(s => s.IsActive).Min(s => (decimal?)s.Price)).ThenBy(p => p.Id),
            "price_desc" => query.OrderByDescending(p => p.Skus.Where(s => s.IsActive).Min(s => (decimal?)s.Price)).ThenBy(p => p.Id),
            _ => query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
        };
        if (sort != "price_asc" && sort != "price_desc") sort = "newest";

        var total = await query.CountAsync();
        var items = await query.Skip((page - 1) * PageSize).Take(PageSize).ToCards().ToListAsync();

        // Filter choices come from what is really on sale.
        var activeSkus = _db.ProductSkus.AsNoTracking().Where(s => s.IsActive && s.Product.IsActive
                                                                   && s.Product.Vendor.Status == VendorStatus.Active);
        var sizes = (await activeSkus.Select(s => s.Size).Distinct().ToListAsync())
            .OrderBy(s => { var i = Array.IndexOf(SizeOrder, s.ToUpperInvariant()); return i < 0 ? 100 : i; })
            .ThenBy(s => s).ToList();
        var colors = (await activeSkus.Select(s => s.Color).Distinct().ToListAsync()).OrderBy(c => c).ToList();
        var brands = await _db.Vendors.AsNoTracking()
            .Where(v => v.Status == VendorStatus.Active && v.Products.Any(p => p.IsActive && p.Skus.Any(s => s.IsActive)))
            .OrderBy(v => v.BrandName).Select(v => v.BrandName).ToListAsync();
        var categories = await _db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new ShopFilterOption { Value = c.CategoryCode, Label = c.Name }).ToListAsync();

        return View(new ShopIndexViewModel
        {
            Items = items, Categories = categories, Brands = brands, Sizes = sizes, Colors = colors,
            Category = category, Brand = brand, Size = size, Color = color,
            MinPrice = minPrice, MaxPrice = maxPrice, Q = q, Sort = sort,
            Page = page, Total = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize))
        });
    }

    // ───── product page ─────
    [HttpGet("shop/{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var p = await ShopQueries.Visible(_db).AsNoTracking().Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.Name, x.Description, x.ImagePath, x.CategoryId,
                CategoryName = x.Category.Name, CategoryCode = x.Category.CategoryCode,
                Brand = x.Vendor.BrandName, VendorUserId = x.Vendor.UserId
            }).FirstOrDefaultAsync();
        if (p == null) return NotFound();

        var uid = CurrentUserId;
        var skus = await _db.ProductSkus.AsNoTracking()
            .Where(s => s.ProductId == id && s.IsActive)
            .OrderBy(s => s.Color).ThenBy(s => s.Size)
            .Select(s => new SkuOptionViewModel { Id = s.Id, Size = s.Size, Color = s.Color, Price = s.Price, Stock = Math.Max(0, s.StockQuantity - s.ReservedQuantity) })
            .ToListAsync();

        var reviews = await _db.Reviews.AsNoTracking().Where(r => r.ProductId == id)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new ReviewItemViewModel { Reviewer = r.User.FullName, Rating = r.Rating, Comment = r.Comment, CreatedAt = r.CreatedAt })
            .ToListAsync();

        var vm = new ProductDetailsViewModel
        {
            Id = p.Id, Name = p.Name, Description = p.Description, ImagePath = p.ImagePath,
            CategoryName = p.CategoryName, CategoryCode = p.CategoryCode, Brand = p.Brand,
            IsOwnProduct = uid != null && p.VendorUserId == uid,
            Skus = skus,
            Reviews = reviews,
            AvgRating = reviews.Count > 0 ? Math.Round(reviews.Average(r => r.Rating), 1) : null,
            Related = await ShopQueries.Visible(_db).AsNoTracking()
                .Where(x => x.CategoryId == p.CategoryId && x.Id != id)
                .OrderByDescending(x => x.CreatedAt).Take(4).ToCards().ToListAsync()
        };

        // Who may write a review?
        if (uid == null) vm.ReviewState = ReviewState.LoginRequired;
        else if (vm.IsOwnProduct) vm.ReviewState = ReviewState.OwnProduct;
        else
        {
            var bought = _db.OrderItems.Where(i => i.ProductId == id
                && i.VendorOrder.Order.BuyerId == uid && i.VendorOrder.Order.Status == OrderStatus.Paid);
            if (await bought.AnyAsync(i => i.VendorOrder.Status == FulfillmentStatus.Delivered))
                vm.ReviewState = ReviewState.CanReview;
            else if (await bought.AnyAsync(i => i.VendorOrder.Status != FulfillmentStatus.Cancelled))
                vm.ReviewState = ReviewState.AwaitingDelivery;
            else
                vm.ReviewState = ReviewState.NotPurchased;

            var mine = await _db.Reviews.AsNoTracking().FirstOrDefaultAsync(r => r.ProductId == id && r.UserId == uid);
            if (mine != null)
            {
                vm.HasMyReview = true;
                vm.MyReview = new ReviewInputModel { Rating = mine.Rating, Comment = mine.Comment };
            }
        }
        return View(vm);
    }

    // ───── write / update a review (1-5 stars, only after a delivered purchase) ─────
    [Authorize]
    [HttpPost("shop/{id:int}/review")]
    public async Task<IActionResult> Review(int id, ReviewInputModel input)
    {
        var uid = CurrentUserId!.Value;
        var back = Url.Action(nameof(Details), new { id }) + "#reviews";

        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage ?? "Please check your review.";
            return Redirect(back);
        }
        if (!await ShopQueries.Visible(_db).AnyAsync(p => p.Id == id)) return NotFound();

        var delivered = await _db.OrderItems.AnyAsync(i => i.ProductId == id
            && i.VendorOrder.Order.BuyerId == uid
            && i.VendorOrder.Order.Status == OrderStatus.Paid
            && i.VendorOrder.Status == FulfillmentStatus.Delivered);
        if (!delivered)
        {
            TempData["Error"] = "You can review a product after your order for it has been delivered.";
            return Redirect(back);
        }

        var comment = string.IsNullOrWhiteSpace(input.Comment) ? null : input.Comment.Trim();
        var review = await _db.Reviews.FirstOrDefaultAsync(r => r.ProductId == id && r.UserId == uid);
        if (review == null)
            _db.Reviews.Add(new Review { ProductId = id, UserId = uid, Rating = input.Rating, Comment = comment });
        else
        {
            review.Rating = input.Rating;
            review.Comment = comment;
            review.CreatedAt = DateTime.UtcNow;
        }

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Your review could not be saved. Please try again.";
            return Redirect(back);
        }

        await _log.LogAsync(uid, review == null ? "ReviewCreated" : "ReviewUpdated", nameof(Product), id, $"{input.Rating} stars");
        TempData["Success"] = "Thank you for your review!";
        return Redirect(back);
    }
    // ───── delete my own review ─────
    [Authorize]
    [HttpPost("shop/{id:int}/review/delete")]
    public async Task<IActionResult> DeleteReview(int id)
    {
        var uid = CurrentUserId!.Value;
        var back = Url.Action(nameof(Details), new { id }) + "#reviews";

        var deleted = await _db.Reviews
            .Where(r => r.ProductId == id && r.UserId == uid)
            .ExecuteDeleteAsync();

        if (deleted == 0)
        {
            TempData["Error"] = "You have no review on this product.";
            return Redirect(back);
        }

        await _log.LogAsync(uid, "ReviewDeleted", nameof(Product), id, null);
        TempData["Success"] = "Your review was deleted.";
        return Redirect(back);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
