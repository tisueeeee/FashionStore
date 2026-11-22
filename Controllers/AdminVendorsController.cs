using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>Admin view of every shop, with suspend / re-activate.
/// A suspended shop disappears from the storefront and its owner cannot use the vendor tools.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/vendors")]
public class AdminVendorsController : Controller
{
    private const int PageSize = 20;
    private readonly AppDbContext _db;
    private readonly IActivityLogger _log;

    public AdminVendorsController(AppDbContext db, IActivityLogger log)
    {
        _db = db;
        _log = log;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1)
    {
        page = Math.Max(1, page);
        var query = _db.Vendors.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(v => v.BrandName.Contains(q) || v.User.FullName.Contains(q) || (v.User.Email != null && v.User.Email.Contains(q)));
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(v => v.BrandName).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(v => new AdminVendorRowViewModel
            {
                Id = v.Id,
                BrandName = v.BrandName,
                OwnerName = v.User.FullName,
                OwnerEmail = v.User.Email ?? "",
                ProductCount = v.Products.Count,
                PaidOrders = v.VendorOrders.Count(o => o.Order.Status == OrderStatus.Paid),
                Revenue = v.VendorOrders.Where(o => o.Order.Status == OrderStatus.Paid && o.Status != FulfillmentStatus.Cancelled && o.Status != FulfillmentStatus.Refunded)
                    .Sum(o => (decimal?)(o.Subtotal + o.ShippingFee - o.VendorDiscount)) ?? 0m,
                Status = v.Status,
                CreatedAt = v.CreatedAt
            }).ToListAsync();

        return View(new PagedViewModel<AdminVendorRowViewModel>
        {
            Items = items, Search = q, Page = page, Total = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize))
        });
    }

    [HttpPost("{id:int}/suspend")]
    public async Task<IActionResult> Suspend(int id) => await SetStatus(id, VendorStatus.Suspended);

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id) => await SetStatus(id, VendorStatus.Active);

    private async Task<IActionResult> SetStatus(int id, VendorStatus status)
    {
        var vendor = await _db.Vendors.FirstOrDefaultAsync(v => v.Id == id);
        if (vendor == null) return NotFound();

        vendor.Status = status;
        vendor.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _log.LogAsync(CurrentUserId, status == VendorStatus.Suspended ? "VendorSuspended" : "VendorActivated",
            nameof(Models.Entities.Vendor), vendor.Id, vendor.BrandName);
        TempData["Success"] = status == VendorStatus.Suspended
            ? $"{vendor.BrandName} is suspended: its products are hidden and the owner cannot use the vendor tools."
            : $"{vendor.BrandName} is active again.";
        return RedirectToAction(nameof(Index));
    }
}
