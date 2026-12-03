using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.ViewComponents;

/// <summary>"My Orders" nav link with a red dot when a shop has shipped, delivered or refunded
/// something since the buyer last opened their orders page.</summary>
public class OrdersBadgeViewComponent : ViewComponent
{
    private readonly AppDbContext _db;
    public OrdersBadgeViewComponent(AppDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var idText = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idText, out var userId)) return View(false);

        var user = await _db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.OrdersCheckedAt, u.CreatedAt }).FirstOrDefaultAsync();
        if (user == null) return View(false);

        var since = user.OrdersCheckedAt ?? user.CreatedAt;
        var hasUpdate = await _db.VendorOrders.AsNoTracking()
            .Where(v => v.Order.BuyerId == userId && v.UpdatedAt > since
                        && (v.Status == FulfillmentStatus.Shipped || v.Status == FulfillmentStatus.Delivered
                            || v.Status == FulfillmentStatus.Refunded))
            .AnyAsync();

        return View(hasUpdate);
    }
}
