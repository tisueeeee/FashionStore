using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

public interface ICartService
{
    /// <summary>The user's cart (created on first use), with its items loaded and tracked.</summary>
    Task<Cart> GetOrCreateAsync(int userId);
    /// <summary>The cart as the page shows it: grouped by shop, with shipping and totals.</summary>
    Task<CartViewModel> BuildAsync(int userId);
    Task<int> CountAsync(int userId);
}

public class CartService : ICartService
{
    private readonly AppDbContext _db;
    private readonly ShippingOptions _shipping;

    public CartService(AppDbContext db, IOptions<ShippingOptions> shipping)
    {
        _db = db;
        _shipping = shipping.Value;
    }

    public async Task<Cart> GetOrCreateAsync(int userId)
    {
        var cart = await _db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == userId);
        if (cart != null) return cart;

        cart = new Cart { UserId = userId };
        _db.Carts.Add(cart);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException) // two requests created it at the same moment - use the one that won
        {
            _db.ChangeTracker.Clear();
            cart = await _db.Carts.Include(c => c.Items).FirstAsync(c => c.UserId == userId);
        }
        return cart;
    }

    public async Task<int> CountAsync(int userId) =>
        await _db.CartItems.Where(i => i.Cart.UserId == userId).SumAsync(i => (int?)i.Quantity) ?? 0;

    public async Task<CartViewModel> BuildAsync(int userId)
    {
        var rows = await _db.CartItems.AsNoTracking()
            .Where(i => i.Cart.UserId == userId)
            .OrderBy(i => i.Id)
            .Select(i => new
            {
                i.Id, i.Quantity, i.SkuId,
                i.Sku.Size, i.Sku.Color, i.Sku.Price, Stock = Math.Max(0, i.Sku.StockQuantity - i.Sku.ReservedQuantity),
                SkuActive = i.Sku.IsActive,
                ProductId = i.Sku.ProductId,
                ProductName = i.Sku.Product.Name,
                i.Sku.Product.ImagePath,
                ProductActive = i.Sku.Product.IsActive,
                VendorId = i.Sku.Product.VendorId,
                Brand = i.Sku.Product.Vendor.BrandName,
                VendorActive = i.Sku.Product.Vendor.Status == VendorStatus.Active
            }).ToListAsync();

        var vm = new CartViewModel();
        foreach (var g in rows.GroupBy(r => r.VendorId))
        {
            vm.Groups.Add(new CartGroupViewModel
            {
                VendorId = g.Key,
                BrandName = g.First().Brand,
                ShippingFee = _shipping.FlatFeePerVendorOrder, // fixed fee, once per shop
                Lines = g.Select(r => new CartLineViewModel
                {
                    ItemId = r.Id, SkuId = r.SkuId, ProductId = r.ProductId, ProductName = r.ProductName,
                    Size = r.Size, Color = r.Color, ImagePath = r.ImagePath,
                    UnitPrice = r.Price, Quantity = r.Quantity, Stock = r.Stock,
                    Problem = !r.SkuActive || !r.ProductActive || !r.VendorActive ? "No longer available"
                            : r.Stock <= 0 ? "Sold out"
                            : r.Quantity > r.Stock ? $"Only {r.Stock} left"
                            : null
                }).ToList()
            });
        }
        return vm;
    }
}
