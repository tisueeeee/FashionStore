using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.ViewComponents;

/// <summary>The "Shop" and "Brands" dropdowns - always in step with the categories and shops in the database.</summary>
public class NavMenuViewComponent : ViewComponent
{
    private readonly AppDbContext _db;
    public NavMenuViewComponent(AppDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync() => View(new NavMenuViewModel
    {
        Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new ShopFilterOption { Value = c.CategoryCode, Label = c.Name }).ToListAsync(),
        Brands = await _db.Vendors.AsNoTracking()
            .Where(v => v.Status == VendorStatus.Active && v.Products.Any(p => p.IsActive && p.Skus.Any(s => s.IsActive)))
            .OrderBy(v => v.BrandName).Select(v => v.BrandName).ToListAsync()
    });
}
