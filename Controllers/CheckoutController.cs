using System.Security.Claims;
using System.Text.Json;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Options;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FashionStore.Controllers;

[Authorize]
[Route("checkout")]
public class CheckoutController : Controller
{
    private const string CodesKey = "checkout.codes";
    private const string FormKey = "checkout.form";

    private readonly ICheckoutService _checkout;
    private readonly IPaymentService _payments;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AppDbContext _db;
    private readonly InstallmentOptions _installments;

    public CheckoutController(ICheckoutService checkout, IPaymentService payments, UserManager<ApplicationUser> users, AppDbContext db, IOptions<InstallmentOptions> installments)
    {
        _db = db;
        _checkout = checkout;
        _payments = payments;
        _users = users;
        _installments = installments.Value;
    }

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // ───── page ─────
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var vm = await BuildAsync(null);
        if (vm == null) return RedirectToAction("Index", "Cart");
        return View(vm);
    }

    // ───── promo codes (the buttons live inside the checkout form so typed address fields are not lost) ─────
    [HttpPost("apply-code")]
    public async Task<IActionResult> ApplyCode(CheckoutForm form, string? code)
    {
        StashForm(form);
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0)
        {
            TempData["Error"] = "Please type a promo code first.";
            return RedirectToAction(nameof(Index));
        }

        var codes = GetCodes();
        if (!codes.Contains(code)) codes.Add(code);

        var preview = await _checkout.PreviewAsync(UserId, codes);
        SetCodes(preview.Pricing.AcceptedCodes);

        var rejection = preview.Pricing.Rejections.FirstOrDefault(r => r.Code == code);
        if (rejection.Code != null) TempData["Error"] = rejection.Message;
        else TempData["Success"] = $"Code {code} applied.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("remove-code")]
    public IActionResult RemoveCode(CheckoutForm form, string? removeCode)
    {
        StashForm(form);
        var codes = GetCodes();
        codes.RemoveAll(c => string.Equals(c, removeCode, StringComparison.OrdinalIgnoreCase));
        SetCodes(codes);
        return RedirectToAction(nameof(Index));
    }

    // ───── pay ─────
    [HttpPost("pay")]
    public async Task<IActionResult> Pay(CheckoutForm form)
    {
        StashForm(form);

        if (!ModelState.IsValid)
        {
            var invalid = await BuildAsync(form);
            return invalid == null ? RedirectToAction("Index", "Cart") : View("Index", invalid);
        }
        if (!_payments.IsConfigured)
        {
            TempData["Error"] = "Online payment is not set up yet: the Stripe key is missing (see the README).";
            return RedirectToAction(nameof(Index));
        }

        var (order, error) = await _checkout.PlaceOrderAsync(UserId, form, GetCodes());
        if (order == null)
        {
            TempData["Error"] = error ?? "Could not place the order.";
            return RedirectToAction("Index", "Cart");
        }

        if (order.GrandTotal <= 0) // a 100% discount: nothing to pay
        {
            await _payments.FulfillAsync(order.Id, null);
            ClearCheckoutState();
            TempData["Success"] = "Your order is confirmed.";
            return RedirectToAction("Details", "Orders", new { id = order.Id });
        }

        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var (url, payError) = await _payments.CreateCheckoutSessionAsync(
            order,
            successUrl: $"{baseUrl}/checkout/success?session_id={{CHECKOUT_SESSION_ID}}",
            cancelUrl: $"{baseUrl}/checkout/cancel?orderId={order.Id}",
            email: User.FindFirstValue(ClaimTypes.Email));

        if (url == null)
        {
            await _payments.CancelPendingAsync(UserId, order.Id);
            TempData["Error"] = payError ?? "The payment page could not be opened.";
            return RedirectToAction(nameof(Index));
        }

        ClearCheckoutState();
        Response.Headers.Location = url;
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    // ───── back from Stripe ─────
    [HttpGet("success")]
    public async Task<IActionResult> Success([FromQuery(Name = "session_id")] string? sessionId)
    {
        if (string.IsNullOrEmpty(sessionId)) return RedirectToAction("Index", "Orders");

        var (orderId, result) = await _payments.ConfirmFromStripeAsync(sessionId, UserId);
        if (orderId == null) return NotFound();

        switch (result)
        {
            case FulfillResult.Paid:
            case FulfillResult.AlreadyPaid:
                TempData["Success"] = "Payment received - thank you! Your e-receipt is ready below.";
                break;
            case FulfillResult.RefundedOutOfStock:
                TempData["Error"] = "Sorry - an item sold out while you were paying. Your payment has been refunded in full.";
                break;
            case FulfillResult.RefundedCancelled:
                TempData["Error"] = "This order had been cancelled, so your payment has been refunded.";
                break;
            default:
                TempData["Success"] = "Thanks! We are still confirming your payment - this page will show it as paid in a moment.";
                break;
        }
        return RedirectToAction("Details", "Orders", new { id = orderId });
    }

    [HttpGet("cancel")]
    public async Task<IActionResult> Cancel(int orderId)
    {
        await _payments.CancelPendingAsync(UserId, orderId);
        TempData["Error"] = "Payment cancelled. Your cart is still here whenever you are ready.";
        return RedirectToAction("Index", "Cart");
    }

    // ───── helpers ─────
    private async Task<CheckoutViewModel?> BuildAsync(CheckoutForm? posted)
    {
        var preview = await _checkout.PreviewAsync(UserId, GetCodes());
        if (preview.Cart.IsEmpty) return null;
        if (preview.Cart.HasProblems)
        {
            TempData["Error"] = "Some items in your cart are sold out or low on stock. Please fix them before checking out.";
            return null;
        }

        // codes that stopped being valid are dropped, with an explanation
        SetCodes(preview.Pricing.AcceptedCodes);
        if (posted == null && preview.Pricing.Rejections.Count > 0)
            TempData["Error"] = string.Join(" ", preview.Pricing.Rejections.Select(r => r.Message));

        // addresses used before (most recent first), then the one in the profile
        var saved = await LoadSavedAddressesAsync();

        var form = posted ?? ReadStashedForm();
        if (form == null)
        {
            // start from the most recently used address, so repeat buyers type nothing
            var first = saved.FirstOrDefault();
            var user = await _users.GetUserAsync(User);
            form = new CheckoutForm
            {
                ShippingName = first?.Name ?? user?.FullName ?? "",
                ShippingPhone = first?.Phone ?? user?.PhoneNumber ?? "",
                ShippingAddress = first?.Address ?? user?.Address ?? ""
            };
        }

        var installmentsAvailable = _installments.Enabled && preview.Pricing.GrandTotal >= _installments.MinimumOrderAmount;
        var installmentOptions = installmentsAvailable
            ? _installments.SupportedMonths
                .OrderBy(m => m)
                .Select(m => InstallmentCalculator.BuildPreview(preview.Pricing.GrandTotal, m, _installments.IntervalDays, DateTime.UtcNow))
                .ToList()
            : new List<InstallmentOptionPreview>();

        if (!installmentsAvailable)
            form.PaymentPlan = PaymentPlanType.Full;
        else if (!_installments.SupportedMonths.Contains(form.InstallmentMonths))
            form.InstallmentMonths = _installments.SupportedMonths.OrderBy(m => m).FirstOrDefault(3);

        return new CheckoutViewModel
        {
            Cart = preview.Cart,
            Pricing = preview.Pricing,
            Form = form,
            SavedAddresses = saved,
            PaymentsConfigured = _payments.IsConfigured,
            InstallmentsEnabled = installmentsAvailable,
            InstallmentMinAmount = _installments.MinimumOrderAmount,
            InstallmentOptions = installmentOptions
        };
    }

    private async Task<List<SavedAddress>> LoadSavedAddressesAsync()
    {
        var used = await _db.Orders.AsNoTracking().Where(o => o.BuyerId == UserId)
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new { o.ShippingName, o.ShippingPhone, o.ShippingAddress, o.CreatedAt })
            .Take(40).ToListAsync();

        var list = used
            .GroupBy(o => new { o.ShippingName, o.ShippingPhone, o.ShippingAddress })   // the same address once
            .Select(g => new SavedAddress
            {
                Name = g.Key.ShippingName, Phone = g.Key.ShippingPhone, Address = g.Key.ShippingAddress,
                Source = "used " + g.First().CreatedAt.ToString("dd MMM yyyy")
            })
            .Take(5).ToList();

        var user = await _users.GetUserAsync(User);
        if (user != null && !string.IsNullOrWhiteSpace(user.Address)
            && !list.Any(a => string.Equals(a.Address.Trim(), user.Address.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(new SavedAddress
            {
                Name = user.FullName, Phone = user.PhoneNumber ?? "", Address = user.Address.Trim(), Source = "from your profile"
            });
        }
        return list;
    }

    private List<string> GetCodes() =>
        JsonSerializer.Deserialize<List<string>>(HttpContext.Session.GetString(CodesKey) ?? "[]") ?? new();

    private void SetCodes(IEnumerable<string> codes) =>
        HttpContext.Session.SetString(CodesKey, JsonSerializer.Serialize(codes.ToList()));

    private void StashForm(CheckoutForm form) =>
        HttpContext.Session.SetString(FormKey, JsonSerializer.Serialize(form));

    private CheckoutForm? ReadStashedForm()
    {
        var json = HttpContext.Session.GetString(FormKey);
        return json == null ? null : JsonSerializer.Deserialize<CheckoutForm>(json);
    }

    private void ClearCheckoutState()
    {
        HttpContext.Session.Remove(CodesKey);
        HttpContext.Session.Remove(FormKey);
    }
}
