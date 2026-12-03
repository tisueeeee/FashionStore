using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>A vendor's own shop promotions. They only apply to this vendor's products and the vendor
/// pays for the discount. (Platform-wide promotions, paid by the platform, are the admin's - step 6.)</summary>
[Route("vendor/promotions")]
public class VendorPromotionsController : VendorAreaController
{
    private readonly ILocalTime _time;
    private readonly IActivityLogger _log;

    public VendorPromotionsController(AppDbContext db, UserManager<ApplicationUser> users, ILocalTime time, IActivityLogger log)
        : base(db, users)
    {
        _time = time;
        _log = log;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var promos = await Db.Promotions.AsNoTracking()
            .Where(p => p.VendorId == Shop.Id && p.Scope == PromotionScope.Vendor)
            .OrderByDescending(p => p.CreatedAt).ToListAsync();

        var now = DateTime.UtcNow;
        var rows = promos.Select(p => new PromotionRowViewModel
        {
            Promotion = p,
            Status = !p.IsActive ? "Disabled"
                   : now < p.StartsAt ? "Scheduled"
                   : now > p.EndsAt ? "Expired"
                   : p.UsageLimit.HasValue && p.UsedCount >= p.UsageLimit.Value ? "Used up"
                   : "Active"
        }).ToList();
        return View(rows);
    }

    [HttpGet("create")]
    public IActionResult Create()
    {
        var today = _time.Now.Date;
        return View("Form", new PromotionFormViewModel { StartDate = today, EndDate = today.AddDays(30) });
    }

    [HttpPost("create")]
    public async Task<IActionResult> Create(PromotionFormViewModel model)
    {
        model.Id = null;
        model.Code = (model.Code ?? "").Trim().ToUpperInvariant();
        await PromotionValidator.ValidateAsync(Db, _time, ModelState, model, existingPromo: null);
        if (!ModelState.IsValid) return View("Form", model);

        var promo = new Promotion
        {
            Scope = PromotionScope.Vendor,
            VendorId = Shop.Id,
            CreatedByUserId = CurrentUserId
        };
        PromotionValidator.ApplyToEntity(promo, model, _time, includeLockedFields: true);
        Db.Promotions.Add(promo);

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(model.Code), "That code is already in use.");
            return View("Form", model);
        }

        await _log.LogAsync(CurrentUserId, "PromotionCreated", nameof(Promotion), promo.Id, promo.Code);
        TempData["Success"] = $"Promotion {promo.Code} created.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var promo = await FindOwnAsync(id, track: false);
        if (promo == null) return NotFound();

        return View("Form", new PromotionFormViewModel
        {
            Id = promo.Id,
            Code = promo.Code,
            Description = promo.Description,
            DiscountType = promo.DiscountType,
            DiscountValue = promo.DiscountValue,
            MinOrderAmount = promo.MinOrderAmount,
            MaxDiscountAmount = promo.MaxDiscountAmount,
            StartDate = _time.ToLocal(promo.StartsAt).Date,
            EndDate = _time.ToLocal(promo.EndsAt).Date,
            UsageLimit = promo.UsageLimit,
            IsActive = promo.IsActive,
            IsLocked = promo.UsedCount > 0
        });
    }

    [HttpPost("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, PromotionFormViewModel model)
    {
        var promo = await FindOwnAsync(id, track: true);
        if (promo == null) return NotFound();

        model.Id = id;
        model.IsLocked = promo.UsedCount > 0;
        if (model.IsLocked)
        {
            // Code and discount are frozen once customers have used the code.
            model.Code = promo.Code;
            model.DiscountType = promo.DiscountType;
            model.DiscountValue = promo.DiscountValue;
            model.MinOrderAmount = promo.MinOrderAmount;
            model.MaxDiscountAmount = promo.MaxDiscountAmount;
        }
        else
        {
            model.Code = (model.Code ?? "").Trim().ToUpperInvariant();
        }

        await PromotionValidator.ValidateAsync(Db, _time, ModelState, model, promo);
        if (model.IsLocked && model.UsageLimit.HasValue && model.UsageLimit.Value < promo.UsedCount)
            ModelState.AddModelError(nameof(model.UsageLimit), $"The code was already used {promo.UsedCount} times.");
        if (!ModelState.IsValid) return View("Form", model);

        PromotionValidator.ApplyToEntity(promo, model, _time, includeLockedFields: !model.IsLocked);
        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(model.Code), "That code is already in use.");
            return View("Form", model);
        }

        await _log.LogAsync(CurrentUserId, "PromotionUpdated", nameof(Promotion), promo.Id, promo.Code);
        TempData["Success"] = "Promotion saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/toggle")]
    public async Task<IActionResult> Toggle(int id)
    {
        var promo = await FindOwnAsync(id, track: true);
        if (promo == null) return NotFound();

        promo.IsActive = !promo.IsActive;
        await Db.SaveChangesAsync();
        TempData["Success"] = promo.IsActive ? $"{promo.Code} is active." : $"{promo.Code} is disabled.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var promo = await FindOwnAsync(id, track: true);
        if (promo == null) return NotFound();

        var inUse = promo.UsedCount > 0 || await Db.VendorOrders.AnyAsync(v => v.VendorPromotionId == id);
        if (inUse)
        {
            promo.IsActive = false;
            await Db.SaveChangesAsync();
            TempData["Success"] = $"{promo.Code} was already used in orders, so it was disabled instead of deleted.";
        }
        else
        {
            Db.Promotions.Remove(promo);
            await Db.SaveChangesAsync();
            await _log.LogAsync(CurrentUserId, "PromotionDeleted", nameof(Promotion), id, promo.Code);
            TempData["Success"] = $"{promo.Code} was deleted.";
        }
        return RedirectToAction(nameof(Index));
    }

    // ───── helpers ─────
    private Task<Promotion?> FindOwnAsync(int id, bool track)
    {
        var q = track ? Db.Promotions.AsQueryable() : Db.Promotions.AsNoTracking();
        return q.FirstOrDefaultAsync(p => p.Id == id && p.VendorId == Shop.Id && p.Scope == PromotionScope.Vendor);
    }
}
