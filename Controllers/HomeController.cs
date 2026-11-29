using FashionStore.Data;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _db;
    public HomeController(AppDbContext db) => _db = db;

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View();

    /// <summary>Shown for 404 / 403 etc. (see UseStatusCodePagesWithReExecute in Program.cs).</summary>
    [Route("Home/Status")]
    public IActionResult Status(int code = 404)
    {
        ViewData["Code"] = code;
        return View();
    }

    public async Task<IActionResult> Index() => View(new HomeViewModel
    {
        Featured = await ShopQueries.Visible(_db).AsNoTracking()
            .OrderByDescending(p => p.CreatedAt).Take(8).ToCards().ToListAsync(),
        Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new ShopFilterOption { Value = c.CategoryCode, Label = c.Name }).ToListAsync()
    });
}
