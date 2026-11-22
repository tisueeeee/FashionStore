using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.ViewModels;
using FashionStore.Options;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FashionStore.Controllers;

/// <summary>The buyer's side of refunds: ask (reason + photos), follow the case, withdraw it.</summary>
[Authorize]
[Route("refunds")]
public class RefundsController : Controller
{
    private readonly AppDbContext _db;
    private readonly IRefundWorkflow _refunds;
    private readonly RefundOptions _options;

    public RefundsController(AppDbContext db, IRefundWorkflow refunds, IOptions<RefundOptions> options)
    {
        _db = db;
        _refunds = refunds;
        _options = options.Value;
    }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var rows = await _db.RefundRequests.AsNoTracking().Where(r => r.BuyerId == UserId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new RefundRowViewModel
            {
                Id = r.Id, OrderNumber = r.VendorOrder.Order.OrderNumber, BrandName = r.VendorOrder.Vendor.BrandName,
                Amount = r.Amount, Status = r.Status, CreatedAt = r.CreatedAt, PhotoCount = r.Photos.Count
            }).ToListAsync();
        return View(rows);
    }

    [HttpGet("new")]
    public async Task<IActionResult> New(int vendorOrderId)
    {
        var vo = await LoadOwnVendorOrderAsync(vendorOrderId);
        if (vo == null) return NotFound();

        var (allowed, why) = _refunds.CanRequest(vo.Order, vo, DateTime.UtcNow);
        if (!allowed)
        {
            TempData["Error"] = why;
            return RedirectToAction("Details", "Orders", new { id = vo.OrderId });
        }
        return View(Build(vo, ""));
    }

    [HttpPost("new")]
    public async Task<IActionResult> New(RefundFormViewModel form)
    {
        var vo = await LoadOwnVendorOrderAsync(form.VendorOrderId);
        if (vo == null) return NotFound();

        if (!ModelState.IsValid) return View(Build(vo, form.Reason));

        var (request, error) = await _refunds.RequestAsync(UserId, form.VendorOrderId, form.Reason, form.Photos);
        if (request == null)
        {
            ModelState.AddModelError("", error ?? "Could not send the request.");
            return View(Build(vo, form.Reason));
        }

        TempData["Success"] = "Your refund request was sent to the shop. We will email you when it answers.";
        return RedirectToAction(nameof(Details), new { id = request.Id });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var request = await RefundQueries.Detailed(_db).FirstOrDefaultAsync(r => r.Id == id && r.BuyerId == UserId);
        return request == null ? NotFound() : View(request);
    }

    [HttpPost("{id:int}/withdraw")]
    public async Task<IActionResult> Withdraw(int id)
    {
        if (!await _db.RefundRequests.AnyAsync(r => r.Id == id && r.BuyerId == UserId)) return NotFound();
        var error = await _refunds.WithdrawAsync(UserId, id);
        TempData[error == null ? "Success" : "Error"] = error ?? "Your refund request was withdrawn.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ───── helpers ─────
    private Task<VendorOrder?> LoadOwnVendorOrderAsync(int vendorOrderId) =>
        _db.VendorOrders.AsNoTracking()
            .Include(v => v.Order).Include(v => v.Vendor).Include(v => v.Items).Include(v => v.RefundRequest)
            .FirstOrDefaultAsync(v => v.Id == vendorOrderId && v.Order.BuyerId == UserId);

    private RefundNewViewModel Build(VendorOrder vo, string reason) => new()
    {
        VendorOrderId = vo.Id,
        OrderNumber = vo.Order.OrderNumber,
        BrandName = vo.Vendor.BrandName,
        Amount = vo.Total,
        ItemLines = vo.Items.Select(i => $"{i.ProductName} ({i.Size}, {i.Color}) × {i.Quantity}").ToList(),
        Reason = reason,
        WindowDays = _options.WindowDays,
        MaxPhotos = _options.MaxPhotos
    };
}
