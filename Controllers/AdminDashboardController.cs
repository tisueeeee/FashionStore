using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>The admin's overview of the whole platform: people, shops, orders, money and recent activity.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin")]
public class AdminDashboardController : Controller
{
    private readonly AppDbContext _db;
    private readonly ILocalTime _time;

    public AdminDashboardController(AppDbContext db, ILocalTime time)
    {
        _db = db;
        _time = time;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var now = DateTime.UtcNow;
        var paid = _db.Orders.AsNoTracking().Where(o => o.Status == OrderStatus.Paid);
        var adminRoleId = await _db.Roles.Where(r => r.Name == Roles.Admin).Select(r => (int?)r.Id).FirstOrDefaultAsync();

        var vm = new AdminDashboardViewModel
        {
            TotalUsers = await _db.Users.CountAsync(),
            NewUsers7Days = await _db.Users.CountAsync(u => u.CreatedAt >= now.AddDays(-7)),
            DisabledUsers = await _db.Users.CountAsync(u => !u.IsActive),
            AdminCount = adminRoleId == null ? 0 : await _db.UserRoles.CountAsync(ur => ur.RoleId == adminRoleId),
            VendorCount = await _db.Vendors.CountAsync(),
            SuspendedVendors = await _db.Vendors.CountAsync(v => v.Status == VendorStatus.Suspended),
            RefundsToReview = await _db.RefundRequests.CountAsync(r => r.Status == RefundRequestStatus.PendingAdmin),
            RefundedTotal = await _db.RefundRequests.Where(r => r.Status == RefundRequestStatus.Refunded).SumAsync(r => (decimal?)r.Amount) ?? 0m,
            ProductCount = await _db.Products.CountAsync(),
            HiddenProducts = await _db.Products.CountAsync(p => !p.IsActive),
            PaidOrders = await paid.CountAsync(),
            UnpaidOrders = await _db.Orders.CountAsync(o => o.Status == OrderStatus.PendingPayment),
            ToShip = await _db.VendorOrders.CountAsync(v => v.Order.Status == OrderStatus.Paid && v.Status == FulfillmentStatus.Pending),
            GrossSales = await paid.SumAsync(o => (decimal?)o.GrandTotal) ?? 0m,
            PlatformDiscountSpent = await paid.SumAsync(o => (decimal?)o.PlatformDiscount) ?? 0m,
            ActivePlatformPromotions = await _db.Promotions.CountAsync(p => p.Scope == PromotionScope.Platform
                                                                            && p.IsActive && p.EndsAt >= now),
            RecentOrders = await _db.Orders.AsNoTracking().OrderByDescending(o => o.CreatedAt).Take(8)
                .Select(o => new AdminOrderRowViewModel
                {
                    Id = o.Id, OrderNumber = o.OrderNumber, BuyerName = o.Buyer.FullName, BuyerEmail = o.Buyer.Email ?? "",
                    CreatedAt = o.CreatedAt, GrandTotal = o.GrandTotal, Status = o.Status
                }).ToListAsync(),
            RecentActivity = await _db.ActivityLogs.AsNoTracking().OrderByDescending(a => a.Id).Take(12)
                .Select(a => new ActivityRowViewModel
                {
                    Time = a.CreatedAt, User = a.User != null ? a.User.FullName : "System",
                    Action = a.Action, EntityType = a.EntityType, EntityId = a.EntityId, Details = a.Details
                }).ToListAsync()
        };

        // orders per day, last 14 days (in the shop's local time)
        var today = _time.Now.Date;
        var from = _time.ToUtc(today.AddDays(-13));
        var recent = await paid.Where(o => o.PaidAt >= from).Select(o => new { o.PaidAt, o.GrandTotal }).ToListAsync();
        var byDay = recent.GroupBy(o => _time.ToLocal(o.PaidAt!.Value).Date)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Sum: g.Sum(x => x.GrandTotal)));
        for (var i = 13; i >= 0; i--)
        {
            var day = today.AddDays(-i);
            byDay.TryGetValue(day, out var stat);
            vm.Days.Add(new DayStat { Label = day.ToString("dd/MM"), Orders = stat.Count, Amount = stat.Sum });
        }
        return View(vm);
    }
}
