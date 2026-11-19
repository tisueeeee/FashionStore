using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>
/// Site-wide promotions created by an admin. They work for every customer on any shop's items, and the discount
/// is paid by the PLATFORM: shops still receive their full price (see Pricing and VendorOrder.VendorPayout).
/// The form page is shared with the vendor promotions; ViewData["IsPlatform"] switches its wording.
/// </summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/promotions")]
public class AdminPromotionsController : Controller
{
    private const string FormView = "~/Views/VendorPromotions/Form.cshtml";

    private readonly AppDbContext _db;
    private readonly ILocalTime _time;
    private readonly IActivityLogger _log;

    public AdminPromotionsController(AppDbContext db, ILocalTime time, IActivityLogger log)
    {
        _db = db;
        _time = time;
        _log = log;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ViewData["IsPlatform"] = true;
        base.OnActionExecuting(context);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var promos = await _db.Promotions.AsNoTracking().Where(p => p.Scope == PromotionScope.Platform)
            .OrderByDescending(p => p.CreatedAt).ToListAsync();

        var costs = await _db.Orders.AsNoTracking()
            .Where(o => o.PlatformPromotionId != null && o.Status == OrderStatus.Paid)
            .GroupBy(o => o.PlatformPromotionId)
            .Select(g => new { Id = g.Key, Cost = g.Sum(o => o.PlatformDiscount) })
            .ToDictionaryAsync(x => x.Id!.Value, x => x.Cost);

        var now = DateTime.UtcNow;
        return View(promos.Select(p => new AdminPromotionRowViewModel
        {
            Promotion = p,
            PlatformCost = costs.TryGetValue(p.Id, out var c) ? c : 0m,
            Status = !p.IsActive ? "Disabled"
                   : now < p.StartsAt ? "Scheduled"
                   : now > p.EndsAt ? "Expired"
                   : p.UsageLimit.HasValue && p.UsedCount >= p.UsageLimit.Value ? "Used up"
                   : "Active"
        }).ToList());
    }

    [HttpGet("create")]
    public IActionResult Create()
    {
        var today = _time.Now.Date;
        return View(FormView, new PromotionFormViewModel { StartDate = today, EndDate = today.AddDays(30) });
    }

    [HttpPost("create")]
    public async Task<IActionResult> Create(PromotionFormViewModel model)
    {
        model.Id = null;
        model.Code = (model.Code ?? "").Trim().ToUpperInvariant();
        await ValidateAsync(model, null);
        if (!ModelState.IsValid) return View(FormView, model);

        var promo = new Promotion { Scope = PromotionScope.Platform, VendorId = null, CreatedByUserId = CurrentUserId };
        Apply(promo, model, includeLockedFields: true);
        _db.Promotions.Add(promo);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(model.Code), "That code is already in use.");
            return View(FormView, model);
        }

        await _log.LogAsync(CurrentUserId, "PlatformPromotionCreated", nameof(Promotion), promo.Id, promo.Code);
        TempData["Success"] = $"Site-wide promotion {promo.Code} created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var promo = await FindAsync(id, track: false);
        if (promo == null) return NotFound();

        return View(FormView, new PromotionFormViewModel
        {
            Id = promo.Id, Code = promo.Code, Description = promo.Description,
            DiscountType = promo.DiscountType, DiscountValue = promo.DiscountValue,
            MinOrderAmount = promo.MinOrderAmount, MaxDiscountAmount = promo.MaxDiscountAmount,
            StartDate = _time.ToLocal(promo.StartsAt).Date, EndDate = _time.ToLocal(promo.EndsAt).Date,
            UsageLimit = promo.UsageLimit, IsActive = promo.IsActive, IsLocked = promo.UsedCount > 0
        });
    }

    [HttpPost("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, PromotionFormViewModel model)
    {
        var promo = await FindAsync(id, track: true);
        if (promo == null) return NotFound();

        model.Id = id;
        model.IsLocked = promo.UsedCount > 0;
        if (model.IsLocked)
        {
            // once customers have used the code, its code and discount are frozen
            model.Code = promo.Code;
            model.DiscountType = promo.DiscountType;
            model.DiscountValue = promo.DiscountValue;
            model.MinOrderAmount = promo.MinOrderAmount;
            model.MaxDiscountAmount = promo.MaxDiscountAmount;
        }
        else model.Code = (model.Code ?? "").Trim().ToUpperInvariant();

        await ValidateAsync(model, id);
        if (model.IsLocked && model.UsageLimit.HasValue && model.UsageLimit.Value < promo.UsedCount)
            ModelState.AddModelError(nameof(model.UsageLimit), $"The code was already used {promo.UsedCount} times.");
        if (!ModelState.IsValid) return View(FormView, model);

        Apply(promo, model, includeLockedFields: !model.IsLocked);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(model.Code), "That code is already in use.");
            return View(FormView, model);
        }

        await _log.LogAsync(CurrentUserId, "PlatformPromotionUpdated", nameof(Promotion), promo.Id, promo.Code);
        TempData["Success"] = "Promotion saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/toggle")]
    public async Task<IActionResult> Toggle(int id)
    {
        var promo = await FindAsync(id, track: true);
        if (promo == null) return NotFound();
        promo.IsActive = !promo.IsActive;
        await _db.SaveChangesAsync();
        await _log.LogAsync(CurrentUserId, promo.IsActive ? "PlatformPromotionEnabled" : "PlatformPromotionDisabled", nameof(Promotion), promo.Id, promo.Code);
        TempData["Success"] = promo.IsActive ? $"{promo.Code} is on." : $"{promo.Code} is off.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var promo = await FindAsync(id, track: true);
        if (promo == null) return NotFound();

        var inUse = promo.UsedCount > 0 || await _db.Orders.AnyAsync(o => o.PlatformPromotionId == id);
        if (inUse)
        {
            promo.IsActive = false;
            await _db.SaveChangesAsync();
            TempData["Success"] = $"{promo.Code} was already used in orders, so it was turned off instead of deleted.";
        }
        else
        {
            _db.Promotions.Remove(promo);
            await _db.SaveChangesAsync();
            await _log.LogAsync(CurrentUserId, "PlatformPromotionDeleted", nameof(Promotion), id, promo.Code);
            TempData["Success"] = $"{promo.Code} was deleted.";
        }
        return RedirectToAction(nameof(Index));
    }

    // ───── helpers ─────
    private Task<Promotion?> FindAsync(int id, bool track)
    {
        var q = track ? _db.Promotions.AsQueryable() : _db.Promotions.AsNoTracking();
        return q.FirstOrDefaultAsync(p => p.Id == id && p.Scope == PromotionScope.Platform);
    }

    private async Task ValidateAsync(PromotionFormViewModel model, int? existingId)
    {
        if (model.DiscountType == DiscountType.Percentage && model.DiscountValue > 100)
            ModelState.AddModelError(nameof(model.DiscountValue), "A percentage discount cannot be more than 100.");
        if (model.DiscountType == DiscountType.FixedAmount)
            model.MaxDiscountAmount = null;
        if (model.EndDate.Date < model.StartDate.Date)
            ModelState.AddModelError(nameof(model.EndDate), "The end date cannot be before the start date.");
        if (await _db.Promotions.AnyAsync(p => p.Code == model.Code && (existingId == null || p.Id != existingId)))
            ModelState.AddModelError(nameof(model.Code), "That code is already in use.");
    }

    private void Apply(Promotion promo, PromotionFormViewModel model, bool includeLockedFields)
    {
        if (includeLockedFields)
        {
            promo.Code = model.Code;
            promo.DiscountType = model.DiscountType;
            promo.DiscountValue = model.DiscountValue;
            promo.MinOrderAmount = model.MinOrderAmount;
            promo.MaxDiscountAmount = model.DiscountType == DiscountType.Percentage ? model.MaxDiscountAmount : null;
        }
        promo.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        promo.StartsAt = _time.ToUtc(model.StartDate.Date);
        promo.EndsAt = _time.ToUtc(model.EndDate.Date.AddDays(1).AddSeconds(-1));
        promo.UsageLimit = model.UsageLimit;
        promo.IsActive = model.IsActive;
    }
}
