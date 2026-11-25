using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>Cases the shop rejected come here. The admin's decision is final.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/refunds")]
public class AdminRefundsController : Controller
{
    private readonly AppDbContext _db;
    private readonly IRefundWorkflow _refunds;

    public AdminRefundsController(AppDbContext db, IRefundWorkflow refunds)
    {
        _db = db;
        _refunds = refunds;
    }

    private int AdminId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("")]
    public async Task<IActionResult> Index(string tab = "review")
    {
        var all = _db.RefundRequests.AsNoTracking();
        var query = tab == "all" ? all : all.Where(r => r.Status == RefundRequestStatus.PendingAdmin);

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
            WaitingCount = await all.CountAsync(r => r.Status == RefundRequestStatus.PendingAdmin)
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var request = await RefundQueries.Detailed(_db).FirstOrDefaultAsync(r => r.Id == id);
        return request == null ? NotFound() : View(request);
    }

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, string? note, bool restock)
    {
        var error = await _refunds.AdminApproveAsync(AdminId, id, note, restock);
        TempData[error == null ? "Success" : "Error"] = error ?? "Approved - the customer has been refunded.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:int}/reject")]
    public async Task<IActionResult> Reject(int id, string? note)
    {
        var error = await _refunds.AdminRejectAsync(AdminId, id, note ?? "");
        TempData[error == null ? "Success" : "Error"] = error ?? "Rejected. The customer and the shop were told.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
