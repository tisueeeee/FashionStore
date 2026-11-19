using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>The full platform activity feed (registrations, shops, products, orders, admin actions ...).</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/activity")]
public class AdminActivityController : Controller
{
    private const int PageSize = 40;
    private readonly AppDbContext _db;
    public AdminActivityController(AppDbContext db) => _db = db;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1)
    {
        page = Math.Max(1, page);
        var query = _db.ActivityLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(a => a.Action.Contains(q) || (a.Details != null && a.Details.Contains(q))
                                     || (a.User != null && a.User.FullName.Contains(q)) || (a.EntityType != null && a.EntityType.Contains(q)));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(a => a.Id).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(a => new ActivityRowViewModel
            {
                Time = a.CreatedAt, User = a.User != null ? a.User.FullName : "System",
                Action = a.Action, EntityType = a.EntityType, EntityId = a.EntityId, Details = a.Details
            }).ToListAsync();

        return View(new PagedViewModel<ActivityRowViewModel>
        {
            Items = items, Search = q, Page = page, Total = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize))
        });
    }
}
