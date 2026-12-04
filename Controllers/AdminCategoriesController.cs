using System.Text;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>Admin-only category management (create / rename / delete). Vendors only pick from this list.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/categories")]
public class AdminCategoriesController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IActivityLogger _log;

    public AdminCategoriesController(AppDbContext db, UserManager<ApplicationUser> users, IActivityLogger log)
    {
        _db = db;
        _users = users;
        _log = log;
    }

    private int CurrentUserId => int.Parse(_users.GetUserId(User)!);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q)
    {
        q = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        var query = _db.Categories.AsNoTracking();
        if (q != null)
            query = query.Where(c => c.Name.Contains(q) || c.CategoryCode.Contains(q));

        var rows = await query.OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new CategoryRowViewModel
            {
                Id = c.Id, Name = c.Name, CategoryCode = c.CategoryCode, SortOrder = c.SortOrder,
                CreatedAt = c.CreatedAt, UpdatedAt = c.UpdatedAt,
                ProductCount = c.Products.Count,
                VendorCount = c.Products.Select(p => p.VendorId).Distinct().Count()
            }).ToListAsync();

        ViewBag.Search = q;
        return View(rows);
    }

    [HttpGet("create")]
    public IActionResult Create() => View("Form", new CategoryFormViewModel());

    [HttpPost("create")]
    public async Task<IActionResult> Create(CategoryFormViewModel model)
    {
        model.Id = null;
        await ValidateAsync(model, null);
        if (!ModelState.IsValid) return View("Form", model);

        var category = new Category
        {
            Name = model.Name.Trim(),
            CategoryCode = model.CategoryCode.Trim().ToUpperInvariant(),
            SortOrder = model.SortOrder,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = null
        };
        _db.Categories.Add(category);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            ModelState.AddModelError("", "That name or category code is already used by another category.");
            return View("Form", model);
        }

        await _log.LogAsync(CurrentUserId, "CategoryCreated", nameof(Category), category.Id, category.Name);
        TempData["Success"] = $"Category \"{category.Name}\" was added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await _db.Categories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        return View("Form", new CategoryFormViewModel
        {
            Id = c.Id,
            Name = c.Name,
            CategoryCode = c.CategoryCode,
            SortOrder = c.SortOrder
        });
    }

    [HttpPost("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, CategoryFormViewModel model)
    {
        var c = await _db.Categories.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();

        model.Id = id;
        await ValidateAsync(model, id);
        if (!ModelState.IsValid) return View("Form", model);

        c.Name = model.Name.Trim();
        c.CategoryCode = model.CategoryCode.Trim().ToUpperInvariant();
        c.SortOrder = model.SortOrder;
        c.UpdatedAt = DateTime.UtcNow;
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            ModelState.AddModelError("", "That name or category code is already used by another category.");
            return View("Form", model);
        }

        await _log.LogAsync(CurrentUserId, "CategoryUpdated", nameof(Category), c.Id, c.Name);
        TempData["Success"] = "Category saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await _db.Categories.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();

        var count = await _db.Products.CountAsync(p => p.CategoryId == id);
        if (count > 0)
        {
            TempData["Error"] = $"\"{c.Name}\" still has {count} product(s). Move them to another category (or delete them) before deleting this category.";
            return RedirectToAction(nameof(Index));
        }

        _db.Categories.Remove(c);
        await _db.SaveChangesAsync();
        await _log.LogAsync(CurrentUserId, "CategoryDeleted", nameof(Category), id, c.Name);
        TempData["Success"] = $"Category \"{c.Name}\" was deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ───── helpers ─────
    private async Task ValidateAsync(CategoryFormViewModel model, int? existingId)
    {
        model.Name = (model.Name ?? "").Trim();
        model.CategoryCode = (model.CategoryCode ?? "").Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(model.CategoryCode))
        {
            ModelState.AddModelError(nameof(model.CategoryCode), "Please type a category code (e.g. SHIRT).");
        }
        else if (model.CategoryCode.Length > 20)
        {
            ModelState.AddModelError(nameof(model.CategoryCode), "Category code cannot exceed 20 characters.");
        }
        else if (!System.Text.RegularExpressions.Regex.IsMatch(model.CategoryCode, @"^[A-Za-z0-9_\-]+$"))
        {
            ModelState.AddModelError(nameof(model.CategoryCode), "Use letters, digits, dashes or underscores only (e.g. SHIRT).");
        }

        if (await _db.Categories.AnyAsync(c => c.Name == model.Name && (existingId == null || c.Id != existingId)))
            ModelState.AddModelError(nameof(model.Name), "A category with this name already exists.");
        if (!string.IsNullOrEmpty(model.CategoryCode) && await _db.Categories.AnyAsync(c => c.CategoryCode == model.CategoryCode && (existingId == null || c.Id != existingId)))
            ModelState.AddModelError(nameof(model.CategoryCode), "That category code is already used.");
    }
}
