using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>The shop answers refund requests: accept (money goes back at once) or reject (an admin then decides).</summary>
[Route("vendor/refunds")]
public class VendorRefundsController : VendorAreaController
{
    private readonly IRefundWorkflow _refunds;

    public VendorRefundsController(AppDbContext db, UserManager<ApplicationUser> users, IRefundWorkflow refunds)
        : base(db, users) => _refunds = refunds;

    [HttpGet("")]
    public async Task<IActionResult> Index(string tab = "waiting")
    {
        var own = Db.RefundRequests.AsNoTracking().Where(r => r.VendorOrder.VendorId == Shop.Id);
        var query = tab == "all" ? own : own.Where(r => r.Status == RefundRequestStatus.PendingVendor);

        var rows = await query.OrderByDescending(r => r.CreatedAt)
            .Select(r => new RefundRowViewModel
            {
                Id = r.Id, OrderNumber = r.VendorOrder.Order.OrderNumber, BuyerName = r.Buyer.FullName,
                BrandName = r.VendorOrder.Vendor.BrandName, Amount = r.Amount, Status = r.Status,
                CreatedAt = r.CreatedAt, PhotoCount = r.Photos.Count
            }).ToListAsync();

        return View(new RefundListViewModel
        {
            Items = rows, Tab = tab == "all" ? "all" : "waiting",
            WaitingCount = await own.CountAsync(r => r.Status == RefundRequestStatus.PendingVendor)
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var request = await RefundQueries.Detailed(Db).FirstOrDefaultAsync(r => r.Id == id && r.VendorOrder.VendorId == Shop.Id);
        return request == null ? NotFound() : View(request);
    }

    [HttpPost("{id:int}/accept")]
    public async Task<IActionResult> Accept(int id, bool restock)
    {
        if (!await Db.RefundRequests.AnyAsync(r => r.Id == id && r.VendorOrder.VendorId == Shop.Id)) return NotFound();
        var error = await _refunds.VendorAcceptAsync(Shop.Id, id, restock);
        TempData[error == null ? "Success" : "Error"] = error ?? "Refund accepted - the money is on its way back to the customer.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:int}/reject")]
    public async Task<IActionResult> Reject(int id, string? reason)
    {
        if (!await Db.RefundRequests.AnyAsync(r => r.Id == id && r.VendorOrder.VendorId == Shop.Id)) return NotFound();
        var error = await _refunds.VendorRejectAsync(Shop.Id, id, reason ?? "");
        TempData[error == null ? "Success" : "Error"] = error ?? "Rejected. The case was passed to an admin, who will make the final decision.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
