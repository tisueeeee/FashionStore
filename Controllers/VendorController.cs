using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

[Route("vendor")]
public class VendorController : VendorAreaController
{
    private readonly IImageStorage _images;
    private readonly IActivityLogger _log;
    private readonly ILocalTime _time;

    public VendorController(AppDbContext db, UserManager<ApplicationUser> users, IImageStorage images, IActivityLogger log, ILocalTime time)
        : base(db, users)
    {
        _images = images;
        _log = log;
        _time = time;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var vid = Shop.Id;
        var now = DateTime.UtcNow;

        var activeSkus = Db.ProductSkus.AsNoTracking()
            .Where(s => s.Product.VendorId == vid && s.IsActive && s.Product.IsActive);
        var paidOrders = Db.VendorOrders.AsNoTracking()
            .Where(v => v.VendorId == vid && v.Order.Status == OrderStatus.Paid);

        var vm = new VendorDashboardViewModel
        {
            BrandName = Shop.BrandName,
            LogoPath = Shop.LogoPath,
            LowStockThreshold = LowStockThreshold,
            ProductCount = await Db.Products.CountAsync(p => p.VendorId == vid),
            RefundsToAnswer = await Db.RefundRequests.CountAsync(r => r.VendorOrder.VendorId == vid && r.Status == RefundRequestStatus.PendingVendor),
            OutOfStockCount = await activeSkus.CountAsync(s => s.StockQuantity == 0),
            LowStockCount = await activeSkus.CountAsync(s => s.StockQuantity > 0 && s.StockQuantity <= LowStockThreshold),
            PendingShipmentCount = await paidOrders.CountAsync(v => v.Status == FulfillmentStatus.Pending),
            ShippedCount = await paidOrders.CountAsync(v => v.Status == FulfillmentStatus.Shipped),
            ActivePromotions = await Db.Promotions.CountAsync(p => p.VendorId == vid && p.IsActive && p.EndsAt >= now),
            Revenue = await paidOrders.Where(v => v.Status != FulfillmentStatus.Cancelled && v.Status != FulfillmentStatus.Refunded)
                .SumAsync(v => (decimal?)(v.Subtotal + v.ShippingFee - v.VendorDiscount)) ?? 0m,
            LowStock = await activeSkus.Where(s => s.StockQuantity <= LowStockThreshold)
                .OrderBy(s => s.StockQuantity).ThenBy(s => s.Product.Name).Take(8)
                .Select(s => new LowStockItem
                {
                    SkuId = s.Id, ProductId = s.ProductId, ProductName = s.Product.Name,
                    Size = s.Size, Color = s.Color, Stock = s.StockQuantity
                }).ToListAsync()
        };

        // revenue per day, last 14 days (in the shop's local time) - same shape as the admin dashboard's chart
        var today = _time.Now.Date;
        var from = _time.ToUtc(today.AddDays(-13));
        var recent = await paidOrders.Where(v => v.Order.PaidAt >= from)
            .Select(v => new { v.Order.PaidAt, Amount = v.Subtotal + v.ShippingFee - v.VendorDiscount }).ToListAsync();
        var byDay = recent.GroupBy(v => _time.ToLocal(v.PaidAt!.Value).Date)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Sum: g.Sum(x => x.Amount)));
        for (var i = 13; i >= 0; i--)
        {
            var day = today.AddDays(-i);
            byDay.TryGetValue(day, out var stat);
            vm.RevenueTrend.Add(new DayStat { Label = day.ToString("dd/MM"), Orders = stat.Count, Amount = stat.Sum });
        }

        // best-selling products (by units sold), paid orders only
        vm.TopProducts = await Db.OrderItems.AsNoTracking()
            .Where(i => i.VendorOrder.VendorId == vid && i.VendorOrder.Order.Status == OrderStatus.Paid)
            .GroupBy(i => new { i.ProductId, i.ProductName })
            .Select(g => new TopProductStat
            {
                ProductId = g.Key.ProductId, ProductName = g.Key.ProductName,
                Quantity = g.Sum(x => x.Quantity), Revenue = g.Sum(x => x.UnitPrice * x.Quantity)
            })
            .OrderByDescending(p => p.Quantity).Take(6).ToListAsync();

        return View(vm);
    }

    [HttpGet("profile")]
    public IActionResult Profile() => View(new VendorProfileViewModel
    {
        BrandName = Shop.BrandName,
        Description = Shop.Description,
        ContactEmail = Shop.ContactEmail,
        LogoPath = Shop.LogoPath
    });

    [HttpPost("profile")]
    public async Task<IActionResult> Profile(VendorProfileViewModel model)
    {
        model.LogoPath = Shop.LogoPath;
        var name = (model.BrandName ?? "").Trim(); // blank fields arrive as null; the [Required] check below reports them

        if (await Db.Vendors.AnyAsync(v => v.BrandName == name && v.Id != Shop.Id))
            ModelState.AddModelError(nameof(model.BrandName), "That brand name is already taken.");
        if (!ModelState.IsValid) return View(model);

        string? newLogo = null;
        if (model.LogoFile is { Length: > 0 })
        {
            var (path, error) = await _images.SaveAsync(model.LogoFile, "logos");
            if (error != null)
            {
                ModelState.AddModelError(nameof(model.LogoFile), error);
                return View(model);
            }
            newLogo = path;
        }

        var oldLogo = Shop.LogoPath;
        Shop.BrandName = name;
        Shop.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        Shop.ContactEmail = string.IsNullOrWhiteSpace(model.ContactEmail) ? null : model.ContactEmail.Trim();
        if (newLogo != null) Shop.LogoPath = newLogo;
        else if (model.RemoveLogo) Shop.LogoPath = null;
        Shop.UpdatedAt = DateTime.UtcNow;

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            _images.Delete(newLogo);
            ModelState.AddModelError(nameof(model.BrandName), "That brand name is already taken.");
            return View(model);
        }

        if (Shop.LogoPath != oldLogo) _images.Delete(oldLogo);
        await _log.LogAsync(CurrentUserId, "VendorProfileUpdated", nameof(Vendor), Shop.Id, Shop.BrandName);

        TempData["Success"] = "Brand profile saved.";
        return RedirectToAction(nameof(Profile));
    }
}
