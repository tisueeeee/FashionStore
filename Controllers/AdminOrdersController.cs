using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>Read-only monitoring of every order on the platform.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/orders")]
public class AdminOrdersController : Controller
{
    private const int PageSize = 20;
    private readonly AppDbContext _db;
    public AdminOrdersController(AppDbContext db) => _db = db;

    [HttpGet("")]
    public async Task<IActionResult> Index(OrderStatus? status, string? q, int page = 1)
    {
        page = Math.Max(1, page);
        var query = _db.Orders.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(o => o.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(o => o.OrderNumber.Contains(q) || o.Buyer.FullName.Contains(q) || (o.Buyer.Email != null && o.Buyer.Email.Contains(q)));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(o => o.CreatedAt).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(o => new AdminOrderRowViewModel
            {
                Id = o.Id, OrderNumber = o.OrderNumber, BuyerName = o.Buyer.FullName, BuyerEmail = o.Buyer.Email ?? "",
                CreatedAt = o.CreatedAt, ShopCount = o.VendorOrders.Count,
                ItemCount = o.VendorOrders.SelectMany(v => v.Items).Sum(i => (int?)i.Quantity) ?? 0,
                GrandTotal = o.GrandTotal, PlatformDiscount = o.PlatformDiscount, Status = o.Status,
                PaymentPlan = o.PaymentPlan,
                InstallmentsPaid = o.InstallmentPlan != null ? o.InstallmentPlan.PaidCount : (int?)null,
                InstallmentCount = o.InstallmentPlan != null ? o.InstallmentPlan.InstallmentCount : (int?)null
            }).ToListAsync();

        return View(new PagedViewModel<AdminOrderRowViewModel>
        {
            Items = items, Search = q, Filter = status?.ToString(), Page = page, Total = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize))
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.Buyer)
            .Include(o => o.PlatformPromotion)
            .Include(o => o.VendorOrders).ThenInclude(v => v.Vendor)
            .Include(o => o.VendorOrders).ThenInclude(v => v.VendorPromotion)
            .Include(o => o.VendorOrders).ThenInclude(v => v.Items)
            .Include(o => o.Payments)
            .Include(o => o.InstallmentPlan).ThenInclude(p => p!.Installments)
            .FirstOrDefaultAsync(o => o.Id == id);
        return order == null ? NotFound() : View(order);
    }
}
