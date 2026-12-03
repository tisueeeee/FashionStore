using FashionStore.Data;
using FashionStore.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.ViewComponents;

/// <summary>The "Shop" dropdown - always in step with the categories in the database.
/// (Brand browsing moved into the Shop page's own filter; the nav no longer lists brands.)</summary>
public class NavMenuViewComponent : ViewComponent
{
    private readonly AppDbContext _db;
    public NavMenuViewComponent(AppDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync() => View(new NavMenuViewModel
    {
        Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new ShopFilterOption { Value = c.CategoryCode, Label = c.Name }).ToListAsync()
    });
}
