using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

[Route("vendor/products")]
public class VendorProductsController : VendorAreaController
{
    private const int PageSize = 15;
    private readonly IImageStorage _images;
    private readonly IActivityLogger _log;

    public VendorProductsController(AppDbContext db, UserManager<ApplicationUser> users, IImageStorage images, IActivityLogger log)
        : base(db, users)
    {
        _images = images;
        _log = log;
    }

    // ───── List ─────
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1)
    {
        page = Math.Max(1, page);
        var query = Db.Products.AsNoTracking().Where(p => p.VendorId == Shop.Id);
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(p => p.Name.Contains(q));
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(p => p.UpdatedAt ?? p.CreatedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(p => new ProductRowViewModel
            {
                Id = p.Id,
                Name = p.Name,
                CategoryName = p.Category.Name,
                ImagePath = p.ImagePath,
                IsActive = p.IsActive,
                SkuCount = p.Skus.Count(s => s.IsActive),
                TotalStock = p.Skus.Where(s => s.IsActive).Sum(s => (int?)s.StockQuantity) ?? 0,
                MinPrice = p.Skus.Where(s => s.IsActive).Min(s => (decimal?)s.Price),
                MaxPrice = p.Skus.Where(s => s.IsActive).Max(s => (decimal?)s.Price)
            }).ToListAsync();

        return View(new ProductListViewModel
        {
            Items = items, Search = q, Page = page, Total = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize))
        });
    }

    // ───── Create ─────
    [HttpGet("create")]
    public async Task<IActionResult> Create()
    {
        var model = new ProductFormViewModel { Skus = new List<SkuInputModel> { new() } };
        await FillCategoriesAsync(model);
        return View("Form", model);
    }

    [HttpPost("create")]
    public async Task<IActionResult> Create(ProductFormViewModel model)
    {
        model.Id = null;
        if (!await IsValidAsync(model))
            return await FormWithErrorsAsync(model);

        var product = new Product
        {
            VendorId = Shop.Id,
            CategoryId = model.CategoryId,
            Name = model.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim(),
            IsActive = model.IsActive
        };

        if (model.ImageFile is { Length: > 0 })
        {
            var (path, error) = await _images.SaveAsync(model.ImageFile, "products");
            if (error != null)
            {
                ModelState.AddModelError(nameof(model.ImageFile), error);
                return await FormWithErrorsAsync(model);
            }
            product.ImagePath = path;
        }

        foreach (var s in model.Skus) product.Skus.Add(NewSku(s));
        product.Price = product.Skus.Where(s => s.IsActive).Select(s => (decimal?)s.Price).Min()
                        ?? product.Skus.Select(s => (decimal?)s.Price).Min() ?? 0m;
        product.StockQty = product.Skus.Where(s => s.IsActive).Sum(s => s.StockQuantity);
        Db.Products.Add(product);

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            _images.Delete(product.ImagePath);
            ModelState.AddModelError("", "Could not save the product. A SKU code or a size/colour combination is already in use.");
            return await FormWithErrorsAsync(model);
        }

        await _log.LogAsync(CurrentUserId, "ProductCreated", nameof(Product), product.Id, product.Name);
        TempData["Success"] = $"\"{product.Name}\" was added.";
        return RedirectToAction(nameof(Index));
    }

    // ───── Edit ─────
    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var product = await Db.Products.AsNoTracking().Include(p => p.Skus)
            .FirstOrDefaultAsync(p => p.Id == id && p.VendorId == Shop.Id);
        if (product == null) return NotFound();

        var model = new ProductFormViewModel
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            CategoryId = product.CategoryId,
            IsActive = product.IsActive,
            CurrentImagePath = product.ImagePath,
            Skus = product.Skus.OrderBy(s => s.Id).Select(s => new SkuInputModel
            {
                Id = s.Id, SkuCode = s.SkuCode, Size = s.Size, Color = s.Color, Price = s.Price,
                StockQuantity = s.StockQuantity, IsActive = s.IsActive,
                RowVersion = Convert.ToBase64String(s.RowVersion)
            }).ToList()
        };
        await FillCategoriesAsync(model);
        return View("Form", model);
    }

    [HttpPost("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id, ProductFormViewModel model)
    {
        var product = await Db.Products.Include(p => p.Skus)
            .FirstOrDefaultAsync(p => p.Id == id && p.VendorId == Shop.Id);
        if (product == null) return NotFound();

        model.Id = id;
        model.CurrentImagePath = product.ImagePath;
        if (!await IsValidAsync(model))
            return await FormWithErrorsAsync(model);

        // Every posted SKU id must really belong to this product.
        var postedIds = model.Skus.Where(s => s.Id.HasValue).Select(s => s.Id!.Value).ToHashSet();
        if (postedIds.Any(pid => product.Skus.All(s => s.Id != pid))) return BadRequest();

        // Image
        string? newImage = null;
        if (model.ImageFile is { Length: > 0 })
        {
            var (path, error) = await _images.SaveAsync(model.ImageFile, "products");
            if (error != null)
            {
                ModelState.AddModelError(nameof(model.ImageFile), error);
                return await FormWithErrorsAsync(model);
            }
            newImage = path;
        }
        var oldImage = product.ImagePath;
        if (newImage != null) product.ImagePath = newImage;
        else if (model.RemoveImage) product.ImagePath = null;

        product.Name = model.Name.Trim();
        product.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        product.CategoryId = model.CategoryId;
        product.IsActive = model.IsActive;
        product.UpdatedAt = DateTime.UtcNow;

        // Variants removed from the form: delete them, or archive them if they were ever sold.
        var removed = product.Skus.Where(s => !postedIds.Contains(s.Id)).ToList();
        if (removed.Count > 0)
        {
            var removedIds = removed.Select(s => s.Id).ToList();
            var soldIds = await Db.OrderItems.Where(i => removedIds.Contains(i.SkuId))
                .Select(i => i.SkuId).Distinct().ToListAsync();
            var cartRows = await Db.CartItems.Where(c => removedIds.Contains(c.SkuId)).ToListAsync();
            Db.CartItems.RemoveRange(cartRows);
            foreach (var sku in removed)
            {
                if (soldIds.Contains(sku.Id)) sku.IsActive = false;
                else Db.ProductSkus.Remove(sku);
            }
        }

        // Variants kept: update them. The row version makes a concurrent sale visible.
        foreach (var input in model.Skus.Where(s => s.Id.HasValue))
        {
            var sku = product.Skus.First(s => s.Id == input.Id);
            if (!string.IsNullOrEmpty(input.RowVersion))
            {
                try { Db.Entry(sku).Property(s => s.RowVersion).OriginalValue = Convert.FromBase64String(input.RowVersion); }
                catch (FormatException) { return BadRequest(); }
            }
            sku.Size = input.Size.Trim();
            sku.Color = input.Color.Trim();
            sku.Price = input.Price;
            sku.StockQuantity = input.StockQuantity;
            sku.IsActive = input.IsActive;
            if (!string.IsNullOrWhiteSpace(input.SkuCode)) sku.SkuCode = input.SkuCode.Trim().ToUpperInvariant();
        }

        // New variants.
        foreach (var input in model.Skus.Where(s => !s.Id.HasValue)) product.Skus.Add(NewSku(input));

        product.Price = product.Skus.Where(s => s.IsActive).Select(s => (decimal?)s.Price).Min()
                        ?? product.Skus.Select(s => (decimal?)s.Price).Min() ?? 0m;
        product.StockQty = product.Skus.Where(s => s.IsActive).Sum(s => s.StockQuantity);

        try
        {
            await Db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _images.Delete(newImage);
            TempData["Error"] = "Stock or price changed while you were editing (probably a customer just bought this item). Nothing was saved - please review the fresh numbers and save again.";
            return RedirectToAction(nameof(Edit), new { id });
        }
        catch (DbUpdateException)
        {
            _images.Delete(newImage);
            Db.ChangeTracker.Clear();
            ModelState.AddModelError("", "Could not save. A SKU code or a size/colour combination is already in use (it may belong to an archived variant).");
            return await FormWithErrorsAsync(model);
        }

        if (product.ImagePath != oldImage) _images.Delete(oldImage);
        await _log.LogAsync(CurrentUserId, "ProductUpdated", nameof(Product), product.Id, product.Name);
        TempData["Success"] = "Product saved.";
        return RedirectToAction(nameof(Index));
    }

    // ───── Show / hide, delete ─────
    [HttpPost("{id:int}/toggle")]
    public async Task<IActionResult> Toggle(int id)
    {
        var product = await Db.Products.FirstOrDefaultAsync(p => p.Id == id && p.VendorId == Shop.Id);
        if (product == null) return NotFound();

        product.IsActive = !product.IsActive;
        product.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        TempData["Success"] = product.IsActive ? "Product is now visible." : "Product is now hidden.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var product = await Db.Products.Include(p => p.Skus)
            .FirstOrDefaultAsync(p => p.Id == id && p.VendorId == Shop.Id);
        if (product == null) return NotFound();

        if (await Db.OrderItems.AnyAsync(i => i.ProductId == id))
        {
            // Past orders still point at it, so keep the record and just hide it.
            product.IsActive = false;
            product.UpdatedAt = DateTime.UtcNow;
            await Db.SaveChangesAsync();
            TempData["Success"] = "This product has past orders, so it was hidden instead of deleted.";
            return RedirectToAction(nameof(Index));
        }

        var skuIds = product.Skus.Select(s => s.Id).ToList();
        Db.CartItems.RemoveRange(await Db.CartItems.Where(c => skuIds.Contains(c.SkuId)).ToListAsync());
        var image = product.ImagePath;
        Db.Products.Remove(product);
        await Db.SaveChangesAsync();
        _images.Delete(image);

        await _log.LogAsync(CurrentUserId, "ProductDeleted", nameof(Product), id, product.Name);
        TempData["Success"] = $"\"{product.Name}\" was deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ───── Inventory (quick stock editing) ─────
    [HttpGet("inventory")]
    public async Task<IActionResult> Inventory(bool lowOnly = false, string? q = null)
    {
        var query = Db.ProductSkus.AsNoTracking().Where(s => s.Product.VendorId == Shop.Id);
        if (lowOnly) query = query.Where(s => s.IsActive && s.StockQuantity <= LowStockThreshold);
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(s => s.Product.Name.Contains(q) || s.SkuCode.Contains(q) || s.Color.Contains(q));
        }

        var rows = await query.OrderBy(s => s.StockQuantity).ThenBy(s => s.Product.Name).ThenBy(s => s.Size)
            .Select(s => new InventoryRowViewModel
            {
                SkuId = s.Id, ProductId = s.ProductId, ProductName = s.Product.Name, SkuCode = s.SkuCode,
                Size = s.Size, Color = s.Color, Stock = s.StockQuantity, IsActive = s.IsActive
            }).ToListAsync();

        // RowVersion is fetched separately so the projection above stays translatable.
        var versions = await query.Select(s => new { s.Id, s.RowVersion }).ToDictionaryAsync(x => x.Id, x => x.RowVersion);
        foreach (var r in rows) r.RowVersion = Convert.ToBase64String(versions[r.SkuId]);

        return View(new InventoryViewModel { Rows = rows, LowOnly = lowOnly, Threshold = LowStockThreshold, Search = q });
    }

    [HttpPost("inventory/{skuId:int}")]
    public async Task<IActionResult> UpdateStock(int skuId, int quantity, string? rowVersion, bool lowOnly = false, string? q = null)
    {
        var sku = await Db.ProductSkus.Include(s => s.Product).ThenInclude(p => p.Skus)
            .FirstOrDefaultAsync(s => s.Id == skuId && s.Product.VendorId == Shop.Id);
        if (sku == null) return NotFound();

        if (quantity < 0 || quantity > 100000)
        {
            TempData["Error"] = "Stock must be between 0 and 100000.";
            return RedirectToAction(nameof(Inventory), new { lowOnly, q });
        }

        if (quantity < sku.ReservedQuantity)
        {
            TempData["Error"] = $"Cannot set stock to {quantity}. Currently, {sku.ReservedQuantity} item(s) are reserved in active customer checkouts.";
            return RedirectToAction(nameof(Inventory), new { lowOnly, q });
        }

        if (!string.IsNullOrEmpty(rowVersion))
        {
            try { Db.Entry(sku).Property(s => s.RowVersion).OriginalValue = Convert.FromBase64String(rowVersion); }
            catch (FormatException) { return BadRequest(); }
        }
        sku.StockQuantity = quantity;
        sku.Product.StockQty = sku.Product.Skus.Where(s => s.IsActive).Sum(s => s.Id == sku.Id ? quantity : s.StockQuantity);

        try
        {
            await Db.SaveChangesAsync();
            TempData["Success"] = $"{sku.Product.Name} ({sku.Size} / {sku.Color}) stock set to {quantity}.";
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = "That item's stock changed in the meantime (a customer may have just bought it). The list below shows the current number - please try again.";
        }
        return RedirectToAction(nameof(Inventory), new { lowOnly, q });
    }

    // ───── helpers ─────
    private static ProductSku NewSku(SkuInputModel s) => new()
    {
        SkuCode = string.IsNullOrWhiteSpace(s.SkuCode)
            ? "SKU-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()
            : s.SkuCode.Trim().ToUpperInvariant(),
        Size = s.Size.Trim(),
        Color = s.Color.Trim(),
        Price = s.Price,
        StockQuantity = s.StockQuantity,
        IsActive = s.IsActive
    };

    private async Task FillCategoriesAsync(ProductFormViewModel model) =>
        model.Categories = await Db.Categories.AsNoTracking().OrderBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString())).ToListAsync();

    private async Task<IActionResult> FormWithErrorsAsync(ProductFormViewModel model)
    {
        await FillCategoriesAsync(model);
        return View("Form", model);
    }

    private async Task<bool> IsValidAsync(ProductFormViewModel model)
    {
        if (!await Db.Categories.AnyAsync(c => c.Id == model.CategoryId))
            ModelState.AddModelError(nameof(model.CategoryId), "Please choose a category.");

        var hasImage = model.ImageFile is { Length: > 0 }
                       || (!string.IsNullOrEmpty(model.CurrentImagePath) && !model.RemoveImage);
        if (!hasImage)
            ModelState.AddModelError(nameof(model.ImageFile), "Please upload a product photo.");

        if (model.Skus.Count == 0)
            ModelState.AddModelError("", "Add at least one variant (size / colour).");

        var combos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in model.Skus)
        {
            if (!combos.Add($"{s.Size?.Trim()}|{s.Color?.Trim()}"))
                ModelState.AddModelError("", $"The variant {s.Size} / {s.Color} is listed more than once.");
            if (!string.IsNullOrWhiteSpace(s.SkuCode) && !codes.Add(s.SkuCode.Trim()))
                ModelState.AddModelError("", $"The SKU code {s.SkuCode} is used twice.");
        }

        if (codes.Count > 0)
        {
            var wanted = codes.Select(c => c.ToUpperInvariant()).ToList();
            var ownIds = model.Skus.Where(s => s.Id.HasValue).Select(s => s.Id!.Value).ToList();
            if (await Db.ProductSkus.AnyAsync(s => wanted.Contains(s.SkuCode) && !ownIds.Contains(s.Id)))
                ModelState.AddModelError("", "One of the SKU codes is already used by another variant.");
        }

        return ModelState.IsValid;
    }
}
