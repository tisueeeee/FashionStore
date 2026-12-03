using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Services;

/// <summary>Shared validation and entity-mapping rules for platform and vendor promotions.</summary>
public static class PromotionValidator
{
    private static readonly DateTime MinAllowedDate = new(2000, 1, 1);
    private static readonly DateTime MaxAllowedDate = new(2100, 12, 31);

    public static async Task ValidateAsync(
        AppDbContext db,
        ILocalTime time,
        ModelStateDictionary modelState,
        PromotionFormViewModel model,
        Promotion? existingPromo)
    {
        if (model.DiscountType == DiscountType.Percentage && model.DiscountValue > 100)
            modelState.AddModelError(nameof(model.DiscountValue), "A percentage discount cannot be more than 100.");

        if (model.DiscountType == DiscountType.FixedAmount)
            model.MaxDiscountAmount = null;

        ValidateDates(time, modelState, model, existingPromo);

        var existingId = existingPromo?.Id;
        if (!string.IsNullOrWhiteSpace(model.Code) &&
            await db.Promotions.AnyAsync(p => p.Code == model.Code && (existingId == null || p.Id != existingId)))
        {
            modelState.AddModelError(nameof(model.Code), "That code is already in use.");
        }
    }

    public static void ValidateDates(
        ILocalTime time,
        ModelStateDictionary modelState,
        PromotionFormViewModel model,
        Promotion? existingPromo)
    {
        var today = time.Now.Date;
        var start = model.StartDate.Date;
        var end = model.EndDate.Date;

        var startInRange = start >= MinAllowedDate && start <= MaxAllowedDate;
        var endInRange = end >= MinAllowedDate && end <= MaxAllowedDate;

        if (!startInRange)
            modelState.AddModelError(nameof(model.StartDate), "Please enter a valid start date between 2000 and 2100.");

        if (!endInRange)
            modelState.AddModelError(nameof(model.EndDate), "Please enter a valid end date between 2000 and 2100.");

        if (!startInRange || !endInRange)
            return;

        if (existingPromo == null)
        {
            if (start < today)
                modelState.AddModelError(nameof(model.StartDate), $"Start date cannot be in the past (earliest is {today:dd MMM yyyy}).");

            if (end < today)
                modelState.AddModelError(nameof(model.EndDate), $"End date cannot be in the past (earliest is {today:dd MMM yyyy}).");
        }
        else
        {
            var originalStart = time.ToLocal(existingPromo.StartsAt).Date;
            var originalEnd = time.ToLocal(existingPromo.EndsAt).Date;

            if (start != originalStart && start < today)
                modelState.AddModelError(nameof(model.StartDate), $"Start date cannot be changed to a past date (earliest is {today:dd MMM yyyy}).");

            if (end != originalEnd && end < today)
                modelState.AddModelError(nameof(model.EndDate), $"End date cannot be changed to a past date (earliest is {today:dd MMM yyyy}).");
        }

        if (end < start)
            modelState.AddModelError(nameof(model.EndDate), "The end date cannot be before the start date.");
    }

    public static void ApplyToEntity(Promotion promo, PromotionFormViewModel model, ILocalTime time, bool includeLockedFields)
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
        promo.StartsAt = time.ToUtc(model.StartDate.Date);
        promo.EndsAt = time.ToUtc(model.EndDate.Date.AddDays(1).AddSeconds(-1)); // whole last day counts
        promo.UsageLimit = model.UsageLimit;
        promo.IsActive = model.IsActive;
    }
}
