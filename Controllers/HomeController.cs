using FashionStore.Data;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _db;
    public HomeController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index() => View(new HomeViewModel
    {
        Featured = await ShopQueries.Visible(_db).AsNoTracking()
            .OrderByDescending(p => p.CreatedAt).Take(8).ToCards().ToListAsync(),
        Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Name)
            .Select(c => new ShopFilterOption { Value = c.Slug, Label = c.Name }).ToListAsync()
    });
}
