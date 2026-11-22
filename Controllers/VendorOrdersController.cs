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
    private readonly IOrderNotifier _notifier;
    private readonly IRefundWorkflow _refunds;

    public VendorOrdersController(AppDbContext db, UserManager<ApplicationUser> users, IActivityLogger log, IOrderNotifier notifier, IRefundWorkflow refunds)
        : base(db, users)
    {
        _log = log;
        _notifier = notifier;
        _refunds = refunds;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(FulfillmentStatus? status, int page = 1)
    {
        page = Math.Max(1, page);
        var query = Db.VendorOrders.AsNoTracking()
            // paid orders, plus parts that were refunded (a fully refunded order is no longer "Paid" but must stay visible)
            .Where(v => v.VendorId == Shop.Id && (v.Order.Status == OrderStatus.Paid || v.Status == FulfillmentStatus.Refunded));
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
            .Include(v => v.Order).Include(v => v.Items).Include(v => v.RefundRequest)
            .FirstOrDefaultAsync(v => v.Id == id && v.VendorId == Shop.Id && (v.Order.Status == OrderStatus.Paid || v.Status == FulfillmentStatus.Refunded));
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
        await _notifier.ShipmentAsync(vo.Id); // email the buyer
        TempData["Success"] = $"Order {vo.Order.OrderNumber} marked as {newStatus}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Delivery problem (lost / damaged / returned): cancel the shipment and refund the buyer in full.</summary>
    [HttpPost("{id:int}/undo-shipment")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UndoShipment(int id, string? reason, bool restock)
    {
        var error = await _refunds.UndoShipmentAsync(Shop.Id, id, reason ?? "", restock);
        if (error != null) TempData["Error"] = error;
        else TempData["Success"] = "Shipment cancelled and the customer has been refunded in full.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
