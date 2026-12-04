using System.Security.Cryptography;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

public class CheckoutPreview
{
    public CartViewModel Cart { get; set; } = new();
    public PricingResult Pricing { get; set; } = new();
}

public interface ICheckoutService
{
    Task<CheckoutPreview> PreviewAsync(int userId, IEnumerable<string> codes);
    Task<(Order? Order, string? Error)> PlaceOrderAsync(int userId, CheckoutForm form, IEnumerable<string> codes);
}

public class CheckoutService : ICheckoutService
{
    private readonly AppDbContext _db;
    private readonly ICartService _cart;
    private readonly IPaymentService _payments;
    private readonly InstallmentOptions _installments;

    public CheckoutService(AppDbContext db, ICartService cart, IPaymentService payments, IOptions<InstallmentOptions> installments)
    {
        _db = db;
        _cart = cart;
        _payments = payments;
        _installments = installments.Value;
    }

    public async Task<CheckoutPreview> PreviewAsync(int userId, IEnumerable<string> codes)
    {
        var cart = await _cart.BuildAsync(userId);

        var wanted = codes.Select(c => (c ?? "").Trim().ToUpperInvariant())
            .Where(c => c.Length > 0).Distinct().ToList();
        var found = await _db.Promotions.AsNoTracking().Where(p => wanted.Contains(p.Code)).ToListAsync();
        var ordered = wanted.Select(c => (Code: c, Promo: found.FirstOrDefault(p => p.Code == c))).ToList();

        var groups = cart.Groups.Select(g => new GroupInput
        {
            VendorId = g.VendorId, BrandName = g.BrandName, Subtotal = g.Subtotal, ShippingFee = g.ShippingFee
        }).ToList();

        return new CheckoutPreview { Cart = cart, Pricing = Pricing.Calculate(groups, ordered, DateTime.UtcNow) };
    }

    public async Task<(Order? Order, string? Error)> PlaceOrderAsync(int userId, CheckoutForm form, IEnumerable<string> codes)
    {
        var preview = await PreviewAsync(userId, codes);
        var cart = preview.Cart;

        if (cart.IsEmpty) return (null, "Your cart is empty.");
        if (cart.HasProblems) return (null, "Some items in your cart are sold out or low on stock. Please fix them first.");

        var pricing = preview.Pricing;
        var useInstallment = form.PaymentPlan == PaymentPlanType.Installment && pricing.GrandTotal > 0;
        if (useInstallment)
        {
            if (!_installments.Enabled)
                return (null, "Installment payments are currently disabled.");
            if (pricing.GrandTotal < _installments.MinimumOrderAmount)
                return (null, $"Installment plans require a minimum order total of {Money.Format(_installments.MinimumOrderAmount)}.");
            if (!_installments.SupportedMonths.Contains(form.InstallmentMonths))
                return (null, "Please choose a valid installment plan.");
        }

        var vendorIds = cart.Groups.Select(g => g.VendorId).ToList();
        if (await _db.Vendors.AnyAsync(v => v.UserId == userId && vendorIds.Contains(v.Id)))
            return (null, "Your cart contains your own products. Please remove them to check out.");

        // a fresh order replaces any earlier unpaid attempt
        await _payments.CancelPendingAsync(userId, null);

        var needed = cart.Groups.SelectMany(g => g.Lines)
            .GroupBy(l => l.SkuId)
            .Select(g => new { SkuId = g.Key, Qty = g.Sum(x => x.Quantity) })
            .ToList();

        // Atomically reserve inventory for 15 minutes before creating the order and opening Stripe
        const int reservationMinutes = 15;
        var expiresAt = DateTime.UtcNow.AddMinutes(reservationMinutes);

        var reservedSkus = new List<(int SkuId, int Qty)>();
        var reservationFailed = false;

        foreach (var item in needed)
        {
            var skuId = item.SkuId;
            var qty = item.Qty;
            var rows = await _db.ProductSkus
                .Where(s => s.Id == skuId && (s.StockQuantity - s.ReservedQuantity) >= qty)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity + qty));

            if (rows == 0)
            {
                reservationFailed = true;
                break;
            }
            reservedSkus.Add((skuId, qty));
        }

        if (reservationFailed)
        {
            foreach (var (skuId, qty) in reservedSkus)
            {
                await _db.ProductSkus
                    .Where(s => s.Id == skuId && s.ReservedQuantity >= qty)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity - qty));
            }
            return (null, "An item in your cart was just reserved or purchased by another customer. Please review your cart.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var now = DateTime.UtcNow;
            var order = new Order
            {
                OrderNumber = NewOrderNumber(),
                BuyerId = userId,
                ShippingName = form.ShippingName.Trim(),
                ShippingPhone = form.ShippingPhone.Trim(),
                ShippingAddress = form.ShippingAddress.Trim(),
                Note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim(),
                Subtotal = pricing.Subtotal,
                ShippingTotal = pricing.ShippingTotal,
                DiscountTotal = pricing.DiscountTotal,
                GrandTotal = pricing.GrandTotal,
                PlatformPromotionId = pricing.PlatformPromo?.Id,
                PlatformDiscount = pricing.PlatformDiscount,
                Status = OrderStatus.PendingPayment,
                PaymentPlan = useInstallment ? PaymentPlanType.Installment : PaymentPlanType.Full,
                InstallmentMonths = useInstallment ? form.InstallmentMonths : 1,
                ReservationExpiresAt = expiresAt
            };

            if (useInstallment)
            {
                var schedule = InstallmentCalculator.BuildSchedule(
                    pricing.GrandTotal, form.InstallmentMonths, _installments.IntervalDays, now);
                var plan = new InstallmentPlan
                {
                    TotalAmount = pricing.GrandTotal,
                    InstallmentCount = schedule.Count,
                    PaidCount = 0,
                    PaidAmount = 0m,
                    Status = InstallmentPlanStatus.Active,
                    CreatedAt = now
                };
                foreach (var line in schedule)
                {
                    plan.Installments.Add(new Installment
                    {
                        InstallmentNumber = line.Number,
                        Amount = line.Amount,
                        DueDate = line.DueDateUtc,
                        Status = InstallmentStatus.Pending,
                        CreatedAt = now
                    });
                }
                order.InstallmentPlan = plan;
            }

            foreach (var g in pricing.Groups)
            {
                var cartGroup = cart.Groups.First(x => x.VendorId == g.VendorId);
                var vo = new VendorOrder
                {
                    VendorId = g.VendorId,
                    Subtotal = g.Subtotal,
                    ShippingFee = g.ShippingFee,
                    VendorPromotionId = g.VendorPromotionId,
                    VendorDiscount = g.VendorDiscount,
                    PlatformDiscountShare = g.PlatformShare
                };
                foreach (var l in cartGroup.Lines)
                    vo.Items.Add(new OrderItem
                    {
                        ProductId = l.ProductId, SkuId = l.SkuId, ProductName = l.ProductName,
                        Size = l.Size, Color = l.Color, UnitPrice = l.UnitPrice, Quantity = l.Quantity
                    });
                order.VendorOrders.Add(vo);
            }

            _db.Orders.Add(order);
            try
            {
                await _db.SaveChangesAsync();
                return (order, null);
            }
            catch (DbUpdateException)
            {
                _db.Entry(order).State = EntityState.Detached;
                foreach (var vo in order.VendorOrders)
                {
                    foreach (var item in vo.Items) _db.Entry(item).State = EntityState.Detached;
                    _db.Entry(vo).State = EntityState.Detached;
                }
                // most likely a duplicate order number: try again with a new one
            }
        }

        // Release reservation if order creation failed completely
        foreach (var (skuId, qty) in reservedSkus)
        {
            await _db.ProductSkus
                .Where(s => s.Id == skuId && s.ReservedQuantity >= qty)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity - qty));
        }

        return (null, "Could not create your order. Please try again.");
    }

    private static string NewOrderNumber() =>
        $"LT-{DateTime.UtcNow:yyMMdd}-{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";
}
