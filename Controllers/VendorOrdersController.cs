using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>A vendor sees only the paid orders that contain their own products, and moves
/// them Pending -> Shipped -> Delivered.</summary>
[Route("vendor/orders")]
public class VendorOrdersController : VendorAreaController
{
    private const int PageSize = 20;
    private readonly IActivityLogger _log;

    public VendorOrdersController(AppDbContext db, UserManager<ApplicationUser> users, IActivityLogger log)
        : base(db, users) => _log = log;

    [HttpGet("")]
    public async Task<IActionResult> Index(FulfillmentStatus? status, int page = 1)
    {
        page = Math.Max(1, page);
        var query = Db.VendorOrders.AsNoTracking()
            .Where(v => v.VendorId == Shop.Id && v.Order.Status == OrderStatus.Paid);
        if (status.HasValue) query = query.Where(v => v.Status == status.Value);

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(v => v.Order.CreatedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(v => new VendorOrderRowViewModel
            {
                Id = v.Id,
                OrderNumber = v.Order.OrderNumber,
                BuyerName = v.Order.ShippingName,
                CreatedAt = v.Order.CreatedAt,
                ItemCount = v.Items.Sum(i => i.Quantity),
                Payout = v.Subtotal + v.ShippingFee - v.VendorDiscount,
                Status = v.Status
            }).ToListAsync();

        return View(new VendorOrderListViewModel
        {
            Items = items, Status = status, Page = page,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize))
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var vo = await Db.VendorOrders.AsNoTracking()
            .Include(v => v.Order).Include(v => v.Items)
            .FirstOrDefaultAsync(v => v.Id == id && v.VendorId == Shop.Id && v.Order.Status == OrderStatus.Paid);
        if (vo == null) return NotFound();
        return View(vo);
    }

    [HttpPost("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, FulfillmentStatus newStatus, string? trackingNumber)
    {
        var vo = await Db.VendorOrders.Include(v => v.Order)
            .FirstOrDefaultAsync(v => v.Id == id && v.VendorId == Shop.Id && v.Order.Status == OrderStatus.Paid);
        if (vo == null) return NotFound();

        var allowed = (vo.Status, newStatus) is
            (FulfillmentStatus.Pending, FulfillmentStatus.Shipped) or
            (FulfillmentStatus.Shipped, FulfillmentStatus.Delivered);
        if (!allowed)
        {
            TempData["Error"] = $"An order that is {vo.Status} cannot be changed to {newStatus}.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var now = DateTime.UtcNow;
        if (newStatus == FulfillmentStatus.Shipped)
        {
            vo.ShippedAt = now;
            vo.TrackingNumber = string.IsNullOrWhiteSpace(trackingNumber)
                ? null
                : (trackingNumber.Trim().Length > 100 ? trackingNumber.Trim()[..100] : trackingNumber.Trim());
        }
        else
        {
            vo.DeliveredAt = now;
        }
        vo.Status = newStatus;
        vo.UpdatedAt = now;
        await Db.SaveChangesAsync();

        await _log.LogAsync(CurrentUserId, $"Order{newStatus}", nameof(VendorOrder), vo.Id, vo.Order.OrderNumber);
        TempData["Success"] = $"Order {vo.Order.OrderNumber} marked as {newStatus}.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
