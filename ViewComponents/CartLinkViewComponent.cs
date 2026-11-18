using System.Security.Claims;
using FashionStore.Services;
using Microsoft.AspNetCore.Mvc;

namespace FashionStore.ViewComponents;

/// <summary>"Cart" link with the number of items in it.</summary>
public class CartLinkViewComponent : ViewComponent
{
    private readonly ICartService _cart;
    public CartLinkViewComponent(ICartService cart) => _cart = cart;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var idText = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        var count = int.TryParse(idText, out var id) ? await _cart.CountAsync(id) : 0;
        return View(count);
    }
}
