using System.Security.Claims;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>Shopping cart: add, change quantity, remove. Stored in the database, so it follows the user.
/// Any logged-in user can use it (everyone is a buyer).</summary>
[Authorize]
[Route("cart")]
public class CartController : Controller
{
    private readonly AppDbContext _db;
    private readonly ICartService _cart;

    public CartController(AppDbContext db, ICartService cart)
    {
        _db = db;
        _cart = cart;
    }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await _cart.BuildAsync(UserId));

    [HttpPost("add")]
    public async Task<IActionResult> Add(int skuId, int quantity = 1)
    {
        var sku = await _db.ProductSkus.Include(s => s.Product).ThenInclude(p => p.Vendor)
            .FirstOrDefaultAsync(s => s.Id == skuId);

        if (sku == null || !sku.IsActive || !sku.Product.IsActive || sku.Product.Vendor.Status != VendorStatus.Active)
            return Back("That item is no longer available.", false, sku?.ProductId);
        if (sku.Product.Vendor.UserId == UserId)
            return Back("This is your own product, so you can't buy it.", false, sku.ProductId);

        var available = Math.Max(0, sku.StockQuantity - sku.ReservedQuantity);
        if (available <= 0)
            return Back("Sorry, this item is sold out or currently reserved.", false, sku.ProductId);

        quantity = Math.Clamp(quantity, 1, 100000);
        var cart = await _cart.GetOrCreateAsync(UserId);
        var item = cart.Items.FirstOrDefault(i => i.SkuId == skuId);

        var wanted = (item?.Quantity ?? 0) + quantity;
        var clamped = wanted > available;
        var finalQty = Math.Min(wanted, available);

        if (item == null) cart.Items.Add(new CartItem { SkuId = skuId, Quantity = finalQty });
        else item.Quantity = finalQty;
        cart.UpdatedAt = DateTime.UtcNow;

        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Back("Could not add the item. Please try again.", false, sku.ProductId); }

        TempData[clamped ? "Error" : "Success"] = clamped
            ? $"Only {available} available - your cart now holds {finalQty}."
            : $"\"{sku.Product.Name}\" was added to your cart.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("update")]
    public async Task<IActionResult> Update(int itemId, int quantity)
    {
        var item = await _db.CartItems.Include(i => i.Sku)
            .FirstOrDefaultAsync(i => i.Id == itemId && i.Cart.UserId == UserId);
        if (item == null) return RedirectToAction(nameof(Index));

        var available = Math.Max(0, item.Sku.StockQuantity - item.Sku.ReservedQuantity);
        if (quantity <= 0)
        {
            _db.CartItems.Remove(item);
        }
        else if (available <= 0)
        {
            TempData["Error"] = "That item is currently sold out or reserved - please remove it.";
            return RedirectToAction(nameof(Index));
        }
        else
        {
            if (quantity > available)
            {
                quantity = available;
                TempData["Error"] = $"Only {available} available.";
            }
            item.Quantity = quantity;
        }

        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("remove")]
    public async Task<IActionResult> Remove(int itemId)
    {
        var item = await _db.CartItems.FirstOrDefaultAsync(i => i.Id == itemId && i.Cart.UserId == UserId);
        if (item != null)
        {
            _db.CartItems.Remove(item);
            await _db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("clear")]
    public async Task<IActionResult> Clear()
    {
        var items = await _db.CartItems.Where(i => i.Cart.UserId == UserId).ToListAsync();
        _db.CartItems.RemoveRange(items);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Back(string message, bool success, int? productId)
    {
        TempData[success ? "Success" : "Error"] = message;
        return productId.HasValue
            ? RedirectToAction("Details", "Shop", new { id = productId.Value })
            : RedirectToAction("Index", "Shop");
    }
}
