using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>The buyer's own orders: list, tracking, e-receipt, pay again / cancel an unpaid order.</summary>
[Authorize]
[Route("orders")]
public class OrdersController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _payments;

    public OrdersController(AppDbContext db, IPaymentService payments)
    {
        _db = db;
        _payments = payments;
    }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q)
    {
        var query = _db.Orders.AsNoTracking().Where(o => o.BuyerId == UserId);

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(o =>
                o.OrderNumber.Contains(q) ||
                o.VendorOrders.Any(v =>
                    v.Vendor.BrandName.Contains(q) ||
                    v.Items.Any(i => i.ProductName.Contains(q))));
        }
        ViewData["Search"] = q;

        var rows = await query
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new OrderRowViewModel
            {
                Id = o.Id,
                OrderNumber = o.OrderNumber,
                CreatedAt = o.CreatedAt,
                GrandTotal = o.GrandTotal,
                Status = o.Status,
                PaymentPlan = o.PaymentPlan,
                InstallmentsPaid = o.InstallmentPlan != null ? o.InstallmentPlan.PaidCount : (int?)null,
                InstallmentCount = o.InstallmentPlan != null ? o.InstallmentPlan.InstallmentCount : (int?)null,
                InstallmentPlanStatus = o.InstallmentPlan != null ? o.InstallmentPlan.Status : (InstallmentPlanStatus?)null,
                ItemCount = o.VendorOrders.SelectMany(v => v.Items).Sum(i => (int?)i.Quantity) ?? 0,
                ShopCount = o.VendorOrders.Count,
                ShippedCount = o.VendorOrders.Count(v => v.Status == FulfillmentStatus.Shipped),
                DeliveredCount = o.VendorOrders.Count(v => v.Status == FulfillmentStatus.Delivered),
                RefundedCount = o.VendorOrders.Count(v => v.Status == FulfillmentStatus.Refunded || v.Status == FulfillmentStatus.Cancelled)
            }).ToListAsync();

        // the buyer has now seen the current state of their orders, so the nav's red dot clears
        await _db.Users.Where(u => u.Id == UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.OrdersCheckedAt, DateTime.UtcNow));

        return View(rows);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var order = await LoadAsync(id);
        return order == null ? NotFound() : View(order);
    }

    [HttpGet("{id:int}/receipt")]
    public async Task<IActionResult> Receipt(int id)
    {
        var order = await LoadAsync(id);
        if (order == null) return NotFound();
        var wasPaid = order.Status == OrderStatus.Paid || (order.Status == OrderStatus.Refunded && order.PaidAt.HasValue);
        if (!wasPaid)
        {
            TempData["Error"] = "A receipt is only available for paid orders.";
            return RedirectToAction(nameof(Details), new { id });
        }
        return View(order);
    }

    [HttpPost("{id:int}/pay")]
    public async Task<IActionResult> Pay(int id)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == id && o.BuyerId == UserId);
        if (order == null) return NotFound();
        if (order.Status != OrderStatus.PendingPayment) return RedirectToAction(nameof(Details), new { id });

        var needed = await _db.OrderItems.Where(i => i.VendorOrder.OrderId == id)
            .GroupBy(i => new { i.SkuId, i.ProductName })
            .Select(g => new { g.Key.SkuId, g.Key.ProductName, Qty = g.Sum(i => i.Quantity) }).ToListAsync();

        // Check if reservation is still active or re-reserve
        var isExpired = order.ReservationExpiresAt == null || order.ReservationExpiresAt < DateTime.UtcNow;
        if (isExpired)
        {
            var reReserved = new List<(int SkuId, int Qty)>();
            var failed = false;
            foreach (var item in needed)
            {
                var skuId = item.SkuId;
                var qty = item.Qty;
                var rows = await _db.ProductSkus
                    .Where(s => s.Id == skuId && (s.StockQuantity - s.ReservedQuantity) >= qty)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity + qty));
                if (rows == 0) { failed = true; break; }
                reReserved.Add((skuId, qty));
            }

            if (failed)
            {
                foreach (var (sId, qty) in reReserved)
                {
                    var rId = sId;
                    var rQty = qty;
                    await _db.ProductSkus
                        .Where(s => s.Id == rId && s.ReservedQuantity >= rQty)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity - rQty));
                }
                TempData["Error"] = "One or more items in this order are no longer available in stock. Please cancel and place a new order.";
                return RedirectToAction(nameof(Details), new { id });
            }

            order.ReservationExpiresAt = DateTime.UtcNow.AddMinutes(15);
            await _db.SaveChangesAsync();
        }

        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var (url, error) = await _payments.CreateCheckoutSessionAsync(order,
            $"{baseUrl}/checkout/success?session_id={{CHECKOUT_SESSION_ID}}",
            $"{baseUrl}/orders/{id}", User.FindFirstValue(ClaimTypes.Email));
        if (url == null)
        {
            TempData["Error"] = error ?? "The payment page could not be opened.";
            return RedirectToAction(nameof(Details), new { id });
        }
        Response.Headers.Location = url;
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> CancelOrder(int id)
    {
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id && o.BuyerId == UserId);
        if (order == null) return NotFound();
        if (order.Status != OrderStatus.PendingPayment)
        {
            TempData["Error"] = "Only unpaid orders can be cancelled. For a paid order, use \"Request a refund\" once the shop has shipped it.";
            return RedirectToAction(nameof(Details), new { id });
        }
        await _payments.CancelPendingAsync(UserId, id);
        TempData["Success"] = "The unpaid order was cancelled.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:int}/installments/{installmentId:int}/pay")]
    public async Task<IActionResult> PayInstallment(int id, int installmentId)
    {
        var order = await _db.Orders
            .Include(o => o.InstallmentPlan).ThenInclude(p => p!.Installments)
            .FirstOrDefaultAsync(o => o.Id == id && o.BuyerId == UserId);
        if (order == null) return NotFound();

        if (order.Status != OrderStatus.Paid || order.InstallmentPlan == null || order.InstallmentPlan.Status != InstallmentPlanStatus.Active)
        {
            TempData["Error"] = "This order does not have an active installment plan.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var nextDue = order.InstallmentPlan.Installments
            .Where(i => i.Status == InstallmentStatus.Pending || i.Status == InstallmentStatus.Overdue)
            .OrderBy(i => i.InstallmentNumber)
            .FirstOrDefault();

        if (nextDue == null || nextDue.Id != installmentId)
        {
            TempData["Error"] = "Please pay the next due installment in order.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var (url, error) = await _payments.CreateInstallmentCheckoutSessionAsync(
            order,
            nextDue,
            order.InstallmentPlan.InstallmentCount,
            successUrl: $"{baseUrl}/checkout/success?session_id={{CHECKOUT_SESSION_ID}}",
            cancelUrl: $"{baseUrl}/orders/{id}/installments/{installmentId}/cancel",
            email: User.FindFirstValue(ClaimTypes.Email));

        if (url == null)
        {
            TempData["Error"] = error ?? "The payment page could not be opened.";
            return RedirectToAction(nameof(Details), new { id });
        }

        Response.Headers.Location = url;
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    [HttpGet("{id:int}/installments/{installmentId:int}/cancel")]
    public async Task<IActionResult> CancelInstallment(int id, int installmentId)
    {
        var owns = await _db.Orders.AsNoTracking().AnyAsync(o => o.Id == id && o.BuyerId == UserId);
        if (!owns) return NotFound();

        await _payments.FailPendingInstallmentPaymentAsync(id, installmentId);
        TempData["Error"] = "Installment payment cancelled. You can complete it anytime from your schedule below.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<Models.Entities.Order?> LoadAsync(int id) =>
        _db.Orders.AsNoTracking()
            .Include(o => o.VendorOrders).ThenInclude(v => v.Vendor)
            .Include(o => o.VendorOrders).ThenInclude(v => v.Items)
            .Include(o => o.VendorOrders).ThenInclude(v => v.RefundRequest)
            .Include(o => o.Payments)
            .Include(o => o.InstallmentPlan).ThenInclude(p => p!.Installments)
            .FirstOrDefaultAsync(o => o.Id == id && o.BuyerId == UserId);
}
