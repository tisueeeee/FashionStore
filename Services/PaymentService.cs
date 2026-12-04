using System.Net;
using System.Text;
using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

// our own entities win over Stripe.net types that happen to share a name
using Order = FashionStore.Models.Entities.Order;
using OrderItem = FashionStore.Models.Entities.OrderItem;
using Payment = FashionStore.Models.Entities.Payment;
using ShippingOptions = FashionStore.Options.ShippingOptions;

namespace FashionStore.Services;

public enum FulfillResult { Paid, AlreadyPaid, RefundedOutOfStock, RefundedCancelled, NotFound }

public interface IPaymentService
{
    bool IsConfigured { get; }

    /// <summary>Creates the Stripe Checkout page for an order (or its 1st installment) and returns its address.</summary>
    Task<(string? Url, string? Error)> CreateCheckoutSessionAsync(Order order, string successUrl, string cancelUrl, string? email);

    /// <summary>Creates a Stripe Checkout page for a specific scheduled installment of an order.</summary>
    Task<(string? Url, string? Error)> CreateInstallmentCheckoutSessionAsync(Order order, Installment installment, int totalInstallments, string successUrl, string cancelUrl, string? email);

    /// <summary>Called when a payment succeeded: marks the order paid, takes the stock, writes the receipt.
    /// Safe to call many times for the same order (the webhook AND the success page both call it).</summary>
    Task<FulfillResult> FulfillAsync(int orderId, string? paymentIntentId);

    /// <summary>Records a successful installment payment (either 1st installment fulfilling the order, or subsequent installment #2..N).</summary>
    Task<FulfillResult> FulfillInstallmentAsync(int orderId, int installmentId, string? paymentIntentId);

    /// <summary>Marks pending checkout sessions for a single installment as Failed without cancelling the paid order.</summary>
    Task FailPendingInstallmentPaymentAsync(int orderId, int installmentId);

    /// <summary>The success page asks Stripe directly, so it works even before the webhook arrives.</summary>
    Task<(int? OrderId, FulfillResult? Result)> ConfirmFromStripeAsync(string sessionId, int buyerId);

    /// <summary>Cancels unpaid orders (all of a buyer's, or one order) and closes their Stripe pages.</summary>
    Task CancelPendingAsync(int? buyerId, int? orderId);

    Task HandleWebhookEventAsync(Event stripeEvent);

    /// <summary>Gives back part of what an order paid (one shop's share). Safe to repeat with the same key:
    /// Stripe returns the same refund instead of paying twice. Returns the Stripe refund id.</summary>
    Task<(string? RefundId, string? Error)> RefundAmountAsync(int orderId, decimal amount, string idempotencyKey, string note);
}

public class PaymentService : IPaymentService
{
    private readonly AppDbContext _db;
    private readonly StripeOptions _stripe;
    private readonly ShippingOptions _shipping;
    private readonly IAppEmailSender _email;
    private readonly IActivityLogger _log;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(AppDbContext db, IOptions<StripeOptions> stripe, IOptions<ShippingOptions> shipping,
        IAppEmailSender email, IActivityLogger log, ILogger<PaymentService> logger)
    {
        _db = db;
        _stripe = stripe.Value;
        _shipping = shipping.Value;
        _email = email;
        _log = log;
        _logger = logger;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_stripe.SecretKey);

    // ───────────────────────── start a payment ─────────────────────────
    public async Task<(string? Url, string? Error)> CreateCheckoutSessionAsync(Order order, string successUrl, string cancelUrl, string? email)
    {
        if (order.PaymentPlan == PaymentPlanType.Installment)
        {
            var plan = await _db.InstallmentPlans.AsNoTracking()
                .Include(p => p.Installments)
                .FirstOrDefaultAsync(p => p.OrderId == order.Id);
            var first = plan?.Installments.OrderBy(i => i.InstallmentNumber).FirstOrDefault();
            if (first != null && plan != null)
                return await CreateInstallmentCheckoutSessionAsync(order, first, plan.InstallmentCount, successUrl, cancelUrl, email);
        }

        return await CreateStripeSessionCoreAsync(order, order.GrandTotal, null, 1, successUrl, cancelUrl, email);
    }

    public Task<(string? Url, string? Error)> CreateInstallmentCheckoutSessionAsync(
        Order order, Installment installment, int totalInstallments, string successUrl, string cancelUrl, string? email) =>
        CreateStripeSessionCoreAsync(order, installment.Amount, installment, totalInstallments, successUrl, cancelUrl, email);

    private async Task<(string? Url, string? Error)> CreateStripeSessionCoreAsync(
        Order order, decimal amount, Installment? installment, int totalInstallments, string successUrl, string cancelUrl, string? email)
    {
        if (!IsConfigured) return (null, "Online payment is not set up yet (the Stripe key is missing).");

        // close any earlier unfinished payment page of this order (or specific installment)
        var oldQuery = _db.Payments.Where(p => p.OrderId == order.Id && p.Status == PaymentStatus.Pending);
        if (installment != null) oldQuery = oldQuery.Where(p => p.InstallmentId == installment.Id);
        var old = await oldQuery.ToListAsync();
        foreach (var p in old)
        {
            await TryExpireAsync(p.StripeCheckoutSessionId);
            p.Status = PaymentStatus.Failed;
        }

        var currency = _shipping.Currency.ToLowerInvariant();
        var cents = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

        string itemName;
        string itemDescription;
        if (installment != null)
        {
            itemName = $"Order {order.OrderNumber} (Installment {installment.InstallmentNumber}/{totalInstallments})";
            itemDescription = $"Installment {installment.InstallmentNumber} of {totalInstallments} · Order total {Money.Format(order.GrandTotal)}";
        }
        else
        {
            var itemCount = await _db.OrderItems.Where(i => i.VendorOrder.OrderId == order.Id).SumAsync(i => (int?)i.Quantity) ?? 0;
            var shops = await _db.VendorOrders.CountAsync(v => v.OrderId == order.Id);
            itemName = $"Order {order.OrderNumber}";
            itemDescription = $"{itemCount} item(s) from {shops} shop(s), incl. shipping and discounts";
        }

        var metadata = new Dictionary<string, string>
        {
            ["order_id"] = order.Id.ToString(),
            ["order_number"] = order.OrderNumber
        };
        if (installment != null)
        {
            metadata["installment_id"] = installment.Id.ToString();
            metadata["installment_number"] = installment.InstallmentNumber.ToString();
        }

        try
        {
            // One line on the Stripe page ("Order LT-...") with the amount due now; the itemised
            // breakdown (items, shipping, discounts, installment schedule) is on our own order page and e-receipt.
            var session = await new SessionService().CreateAsync(new SessionCreateOptions
            {
                Mode = "payment",
                SuccessUrl = successUrl,
                CancelUrl = cancelUrl,
                ClientReferenceId = order.Id.ToString(),
                CustomerEmail = string.IsNullOrWhiteSpace(email) ? null : email,
                Metadata = metadata,
                LineItems = new List<SessionLineItemOptions>
                {
                    new()
                    {
                        Quantity = 1,
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = currency,
                            UnitAmount = cents,
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = itemName,
                                Description = itemDescription
                            }
                        }
                    }
                },
                PaymentIntentData = new SessionPaymentIntentDataOptions
                {
                    Description = itemName,
                    Metadata = new Dictionary<string, string>(metadata)
                }
            });

            _db.Payments.Add(new Payment
            {
                OrderId = order.Id,
                InstallmentId = installment?.Id,
                Provider = "Stripe",
                StripeCheckoutSessionId = session.Id,
                Amount = amount,
                Currency = currency,
                Status = PaymentStatus.Pending
            });
            await _db.SaveChangesAsync();
            return (session.Url, null);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe could not create a checkout session for order {Order}", order.OrderNumber);
            await _db.SaveChangesAsync(); // keep the 'old pages closed' bookkeeping
            return (null, "The payment page could not be opened: " + (ex.StripeError?.Message ?? ex.Message));
        }
    }

    // ───────────────────────── payment succeeded ─────────────────────────
    public async Task<FulfillResult> FulfillAsync(int orderId, string? paymentIntentId)
    {
        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.VendorOrders).ThenInclude(v => v.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null) return FulfillResult.NotFound;
        if (order.Status == OrderStatus.Paid) return FulfillResult.AlreadyPaid;
        if (order.Status == OrderStatus.Refunded) return FulfillResult.RefundedOutOfStock;
        if (order.Status == OrderStatus.Cancelled)
        {
            // money arrived for an order we had cancelled: give it back
            await RefundAsync(order, paymentIntentId);
            return FulfillResult.RefundedCancelled;
        }

        var lines = order.VendorOrders.SelectMany(v => v.Items)
            .GroupBy(i => i.SkuId).Select(g => new { SkuId = g.Key, Qty = g.Sum(i => i.Quantity) }).ToList();
        var promoIds = order.VendorOrders.Where(v => v.VendorPromotionId != null).Select(v => v.VendorPromotionId!.Value)
            .Concat(order.PlatformPromotionId.HasValue ? new[] { order.PlatformPromotionId.Value } : Array.Empty<int>())
            .Distinct().ToList();
        var now = DateTime.UtcNow;
        int paymentId;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            // Only ONE caller can flip PendingPayment -> Paid, so stock is never taken twice.
            var flipped = await _db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.PendingPayment)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, OrderStatus.Paid)
                    .SetProperty(o => o.PaidAt, now)
                    .SetProperty(o => o.ReservationExpiresAt, (DateTime?)null));
            if (flipped == 0)
            {
                await tx.RollbackAsync();
                return FulfillResult.AlreadyPaid; // another request handled it a moment ago
            }

            // Take the stock and consume the reservation. The WHERE clause makes it impossible to go below zero.
            var outOfStock = false;
            foreach (var line in lines)
            {
                var skuId = line.SkuId;
                var qty = line.Qty;
                var rows = await _db.ProductSkus.Where(s => s.Id == skuId && s.StockQuantity >= qty)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.StockQuantity, x => x.StockQuantity - qty)
                        .SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity >= qty ? x.ReservedQuantity - qty : 0));
                if (rows == 0) { outOfStock = true; break; }
            }
            if (outOfStock)
            {
                await tx.RollbackAsync(); // nothing is kept: the order is still unpaid, stock untouched
                await RefundAsync(order, paymentIntentId);
                return FulfillResult.RefundedOutOfStock;
            }

            foreach (var promoId in promoIds)
            {
                var id = promoId;
                await _db.Promotions.Where(p => p.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.UsedCount, p => p.UsedCount + 1));
            }

            // the bought items leave the buyer's cart
            var cartId = await _db.Carts.Where(c => c.UserId == order.BuyerId).Select(c => (int?)c.Id).FirstOrDefaultAsync();
            if (cartId.HasValue)
            {
                var skuIds = lines.Select(l => l.SkuId).ToList();
                await _db.CartItems.Where(c => c.CartId == cartId.Value && skuIds.Contains(c.SkuId)).ExecuteDeleteAsync();
            }

            Installment? firstInstallment = null;
            if (order.PaymentPlan == PaymentPlanType.Installment)
            {
                var plan = await _db.InstallmentPlans.Include(p => p.Installments)
                    .FirstOrDefaultAsync(p => p.OrderId == orderId);
                firstInstallment = plan?.Installments.OrderBy(i => i.InstallmentNumber).FirstOrDefault();
                if (plan != null && firstInstallment != null)
                {
                    firstInstallment.Status = InstallmentStatus.Paid;
                    firstInstallment.PaidAt = now;
                    plan.PaidCount = 1;
                    plan.PaidAmount = firstInstallment.Amount;
                    if (plan.InstallmentCount <= 1)
                    {
                        plan.Status = InstallmentPlanStatus.Completed;
                        plan.CompletedAt = now;
                    }
                }
            }

            var payment = await _db.Payments
                .Where(p => p.OrderId == orderId && (firstInstallment == null || p.InstallmentId == firstInstallment.Id || p.InstallmentId == null))
                .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
            if (payment == null)
            {
                payment = new Payment
                {
                    OrderId = orderId,
                    InstallmentId = firstInstallment?.Id,
                    Amount = firstInstallment?.Amount ?? order.GrandTotal,
                    Currency = _shipping.Currency.ToLowerInvariant()
                };
                _db.Payments.Add(payment);
            }
            else if (firstInstallment != null && payment.InstallmentId == null)
            {
                payment.InstallmentId = firstInstallment.Id;
                payment.Amount = firstInstallment.Amount;
            }
            payment.Provider = paymentIntentId == null ? "None" : "Stripe";
            payment.Status = PaymentStatus.Succeeded;
            payment.PaidAt = now;
            payment.StripePaymentIntentId ??= paymentIntentId;
            payment.ReceiptNumber ??= firstInstallment != null
                ? $"RC-{order.OrderNumber}-I{firstInstallment.InstallmentNumber}"
                : "RC-" + order.OrderNumber;
            await _db.SaveChangesAsync();
            paymentId = payment.Id;

            await tx.CommitAsync();
        }

        await EnrichPaymentAsync(orderId, paymentId, paymentIntentId);
        await _log.LogAsync(order.BuyerId, "OrderPaid", nameof(Order), order.Id, order.OrderNumber);
        await SendReceiptEmailAsync(orderId);
        return FulfillResult.Paid;
    }

    public async Task<FulfillResult> FulfillInstallmentAsync(int orderId, int installmentId, string? paymentIntentId)
    {
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null) return FulfillResult.NotFound;

        // Installment #1 fulfills the order itself (reserves/deducts stock, marks order Paid).
        if (order.Status == OrderStatus.PendingPayment)
            return await FulfillAsync(orderId, paymentIntentId);

        if (order.Status == OrderStatus.Cancelled)
        {
            await RefundStandaloneIntentAsync(paymentIntentId, order.OrderNumber);
            return FulfillResult.RefundedCancelled;
        }
        if (order.Status == OrderStatus.Refunded)
        {
            await RefundStandaloneIntentAsync(paymentIntentId, order.OrderNumber);
            return FulfillResult.RefundedOutOfStock;
        }

        var inst = await _db.Installments.AsNoTracking()
            .Include(i => i.InstallmentPlan)
            .FirstOrDefaultAsync(i => i.Id == installmentId && i.InstallmentPlan.OrderId == orderId);
        if (inst == null) return FulfillResult.NotFound;
        if (inst.Status == InstallmentStatus.Paid) return FulfillResult.AlreadyPaid;

        var now = DateTime.UtcNow;
        int paymentId;
        int paidCount;
        int totalCount;

        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            var flipped = await _db.Installments
                .Where(i => i.Id == installmentId && (i.Status == InstallmentStatus.Pending || i.Status == InstallmentStatus.Overdue))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(i => i.Status, InstallmentStatus.Paid)
                    .SetProperty(i => i.PaidAt, now));
            if (flipped == 0)
            {
                await tx.RollbackAsync();
                return FulfillResult.AlreadyPaid;
            }

            var payment = await _db.Payments
                .Where(p => p.OrderId == orderId && p.InstallmentId == installmentId)
                .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
            if (payment == null)
            {
                payment = new Payment
                {
                    OrderId = orderId,
                    InstallmentId = installmentId,
                    Amount = inst.Amount,
                    Currency = _shipping.Currency.ToLowerInvariant()
                };
                _db.Payments.Add(payment);
            }
            payment.Provider = paymentIntentId == null ? "None" : "Stripe";
            payment.Status = PaymentStatus.Succeeded;
            payment.PaidAt = now;
            payment.StripePaymentIntentId ??= paymentIntentId;
            payment.ReceiptNumber ??= $"RC-{order.OrderNumber}-I{inst.InstallmentNumber}";
            await _db.SaveChangesAsync();
            paymentId = payment.Id;

            var paidStats = await _db.Installments
                .Where(i => i.InstallmentPlanId == inst.InstallmentPlanId && i.Status == InstallmentStatus.Paid)
                .GroupBy(_ => 1)
                .Select(g => new { Count = g.Count(), Amount = g.Sum(x => x.Amount) })
                .FirstAsync();

            paidCount = paidStats.Count;
            totalCount = inst.InstallmentPlan.InstallmentCount;
            var isDone = paidCount >= totalCount;

            await _db.InstallmentPlans.Where(p => p.Id == inst.InstallmentPlanId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.PaidCount, paidStats.Count)
                    .SetProperty(p => p.PaidAmount, paidStats.Amount)
                    .SetProperty(p => p.Status, isDone ? InstallmentPlanStatus.Completed : InstallmentPlanStatus.Active)
                    .SetProperty(p => p.CompletedAt, isDone ? now : (DateTime?)null));

            await tx.CommitAsync();
        }

        await EnrichPaymentAsync(orderId, paymentId, paymentIntentId);
        await _log.LogAsync(order.BuyerId, "InstallmentPaid", nameof(Order), order.Id,
            $"{order.OrderNumber} installment {inst.InstallmentNumber}/{totalCount}");
        await SendInstallmentReceiptEmailAsync(orderId, inst.Id);
        return FulfillResult.Paid;
    }

    public async Task FailPendingInstallmentPaymentAsync(int orderId, int installmentId)
    {
        var sessions = await _db.Payments
            .Where(p => p.OrderId == orderId && p.InstallmentId == installmentId && p.Status == PaymentStatus.Pending)
            .Select(p => p.StripeCheckoutSessionId).ToListAsync();
        await _db.Payments
            .Where(p => p.OrderId == orderId && p.InstallmentId == installmentId && p.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Failed));
        foreach (var sid in sessions) await TryExpireAsync(sid);
    }

    public async Task<(int? OrderId, FulfillResult? Result)> ConfirmFromStripeAsync(string sessionId, int buyerId)
    {
        var payment = await _db.Payments.AsNoTracking().Include(p => p.Order)
            .FirstOrDefaultAsync(p => p.StripeCheckoutSessionId == sessionId && p.Order.BuyerId == buyerId);
        if (payment == null) return (null, null);
        if (!IsConfigured) return (payment.OrderId, null);

        Session session;
        try { session = await new SessionService().GetAsync(sessionId); }
        catch (StripeException) { return (payment.OrderId, null); }

        if (session.PaymentStatus != "paid") return (payment.OrderId, null); // still processing

        if (payment.InstallmentId.HasValue)
            return (payment.OrderId, await FulfillInstallmentAsync(payment.OrderId, payment.InstallmentId.Value, session.PaymentIntentId));

        return (payment.OrderId, await FulfillAsync(payment.OrderId, session.PaymentIntentId));
    }

    // ───────────────────────── cancel / refund ─────────────────────────
    public async Task CancelPendingAsync(int? buyerId, int? orderId)
    {
        var query = _db.Orders.AsNoTracking().Where(o => o.Status == OrderStatus.PendingPayment);
        if (buyerId.HasValue) query = query.Where(o => o.BuyerId == buyerId.Value);
        if (orderId.HasValue) query = query.Where(o => o.Id == orderId.Value);
        var ids = await query.Select(o => o.Id).ToListAsync();
        var now = DateTime.UtcNow;

        foreach (var id in ids)
        {
            // atomic: if the customer paid in the meantime, the order is no longer pending and is left alone
            var rows = await _db.Orders.Where(o => o.Id == id && o.Status == OrderStatus.PendingPayment)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.Status, OrderStatus.Cancelled)
                    .SetProperty(o => o.ReservationExpiresAt, (DateTime?)null));
            if (rows == 0) continue;

            // Cancel any associated installment schedule
            await _db.InstallmentPlans.Where(p => p.OrderId == id && p.Status == InstallmentPlanStatus.Active)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.Status, InstallmentPlanStatus.Cancelled)
                    .SetProperty(p => p.CancelledAt, now));
            await _db.Installments.Where(i => i.InstallmentPlan.OrderId == id && i.Status != InstallmentStatus.Paid)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InstallmentStatus.Cancelled));

            // Release any reserved inventory held for this order
            var orderItems = await _db.OrderItems
                .Where(i => i.VendorOrder.OrderId == id)
                .GroupBy(i => i.SkuId)
                .Select(g => new { SkuId = g.Key, Qty = g.Sum(i => i.Quantity) })
                .ToListAsync();

            foreach (var item in orderItems)
            {
                var skuId = item.SkuId;
                var qty = item.Qty;
                await _db.ProductSkus
                    .Where(s => s.Id == skuId && s.ReservedQuantity > 0)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReservedQuantity, x => x.ReservedQuantity >= qty ? x.ReservedQuantity - qty : 0));
            }

            var sessions = await _db.Payments.Where(p => p.OrderId == id && p.Status == PaymentStatus.Pending)
                .Select(p => p.StripeCheckoutSessionId).ToListAsync();
            await _db.Payments.Where(p => p.OrderId == id && p.Status == PaymentStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Failed));
            foreach (var sessionId in sessions) await TryExpireAsync(sessionId);
        }
    }

    private async Task RefundStandaloneIntentAsync(string? paymentIntentId, string orderNumber)
    {
        if (!string.IsNullOrEmpty(paymentIntentId) && IsConfigured)
        {
            try { await new RefundService().CreateAsync(new RefundCreateOptions { PaymentIntent = paymentIntentId }); }
            catch (StripeException ex) { _logger.LogError(ex, "Refund failed for order {Order} - refund it by hand in the Stripe dashboard", orderNumber); }
        }
    }

    private async Task RefundAsync(Order order, string? paymentIntentId)
    {
        await RefundStandaloneIntentAsync(paymentIntentId, order.OrderNumber);

        await _db.Orders.Where(o => o.Id == order.Id && o.Status != OrderStatus.Paid)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Refunded));
        await _db.Payments.Where(p => p.OrderId == order.Id && p.Status != PaymentStatus.Succeeded)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Refunded));
        await _db.InstallmentPlans.Where(p => p.OrderId == order.Id && p.Status != InstallmentPlanStatus.Refunded)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, InstallmentPlanStatus.Refunded).SetProperty(p => p.CancelledAt, DateTime.UtcNow));
        await _db.Installments.Where(i => i.InstallmentPlan.OrderId == order.Id && i.Status != InstallmentStatus.Paid)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InstallmentStatus.Refunded));
        await _log.LogAsync(order.BuyerId, "OrderRefunded", nameof(Order), order.Id, order.OrderNumber);
    }

    private async Task TryExpireAsync(string? sessionId)
    {
        if (string.IsNullOrEmpty(sessionId) || !IsConfigured) return;
        try { await new SessionService().ExpireAsync(sessionId); }
        catch (Exception) { /* already completed or expired - nothing to close */ }
    }

    public async Task<(string? RefundId, string? Error)> RefundAmountAsync(int orderId, decimal amount, string idempotencyKey, string note)
    {
        var succeeded = await _db.Payments.AsNoTracking()
            .Where(p => p.OrderId == orderId && p.Status == PaymentStatus.Succeeded)
            .OrderBy(p => p.Id)
            .ToListAsync();
        if (succeeded.Count == 0) return (null, "No successful payment was found for this order.");

        var cardPayments = succeeded.Where(p => !string.IsNullOrEmpty(p.StripePaymentIntentId)).ToList();
        // nothing was charged to a card (100% discount), so there is nothing to give back
        if (amount <= 0 || cardPayments.Count == 0) return ("none", null);
        if (!IsConfigured) return (null, "Online payment is not set up (the Stripe key is missing).");

        var remaining = amount;
        var refundIds = new List<string>();
        try
        {
            foreach (var p in cardPayments)
            {
                if (remaining <= 0) break;
                var available = Math.Max(0m, p.Amount - p.RefundedAmount);
                if (available <= 0) continue;

                var chunk = Math.Min(remaining, available);
                var key = cardPayments.Count == 1 ? idempotencyKey : $"{idempotencyKey}-p{p.Id}";
                var refund = await new RefundService().CreateAsync(new RefundCreateOptions
                {
                    PaymentIntent = p.StripePaymentIntentId,
                    Amount = (long)Math.Round(chunk * 100m, MidpointRounding.AwayFromZero),
                    Reason = "requested_by_customer",
                    Metadata = new Dictionary<string, string> { ["order_id"] = orderId.ToString(), ["note"] = note }
                }, new RequestOptions { IdempotencyKey = key });

                refundIds.Add(refund.Id);
                await _db.Payments.Where(x => x.Id == p.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.RefundedAmount, x => x.RefundedAmount + chunk));
                remaining -= chunk;
            }

            if (refundIds.Count == 0) return ("none", null);
            var combined = string.Join(",", refundIds);
            return (combined.Length <= 255 ? combined : combined[..255], null);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe refund failed for order {OrderId}", orderId);
            return (null, "Stripe could not refund this payment: " + (ex.StripeError?.Message ?? ex.Message));
        }
    }

    // ───────────────────────── webhook ─────────────────────────
    public async Task HandleWebhookEventAsync(Event stripeEvent)
    {
        switch (stripeEvent.Type)
        {
            case "checkout.session.completed":
            case "checkout.session.async_payment_succeeded":
                if (stripeEvent.Data.Object is Session paid && paid.PaymentStatus == "paid"
                    && int.TryParse(paid.ClientReferenceId, out var paidOrderId))
                {
                    if (paid.Metadata != null
                        && paid.Metadata.TryGetValue("installment_id", out var instStr)
                        && int.TryParse(instStr, out var instId))
                    {
                        await FulfillInstallmentAsync(paidOrderId, instId, paid.PaymentIntentId);
                    }
                    else
                    {
                        await FulfillAsync(paidOrderId, paid.PaymentIntentId);
                    }
                }
                break;

            case "checkout.session.expired":
            case "checkout.session.async_payment_failed":
                if (stripeEvent.Data.Object is Session lost && int.TryParse(lost.ClientReferenceId, out var lostOrderId))
                {
                    if (lost.Metadata != null
                        && lost.Metadata.TryGetValue("installment_id", out var lostInstStr)
                        && int.TryParse(lostInstStr, out var lostInstId))
                    {
                        await FailPendingInstallmentPaymentAsync(lostOrderId, lostInstId);
                    }
                    await CancelPendingAsync(null, lostOrderId);
                }
                break;
        }
    }

    // ───────────────────────── receipt details ─────────────────────────
    /// <summary>Adds card last-4 and Stripe's own receipt link. Nice to have, so a failure here never matters.</summary>
    private async Task EnrichPaymentAsync(int orderId, int paymentId, string? paymentIntentId)
    {
        if (string.IsNullOrEmpty(paymentIntentId) || !IsConfigured) return;
        try
        {
            var intent = await new PaymentIntentService().GetAsync(paymentIntentId,
                new PaymentIntentGetOptions { Expand = new List<string> { "latest_charge" } });
            var charge = intent.LatestCharge;
            var payment = await _db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId && p.OrderId == orderId);
            if (payment == null) return;
            payment.ReceiptUrl = charge?.ReceiptUrl;
            payment.CardLast4 = charge?.PaymentMethodDetails?.Card?.Last4;
            await _db.SaveChangesAsync();
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Could not read card details for order {OrderId}", orderId); }
    }

    private async Task SendReceiptEmailAsync(int orderId)
    {
        try
        {
            var order = await _db.Orders.AsNoTracking().Include(o => o.Buyer)
                .Include(o => o.VendorOrders).ThenInclude(v => v.Vendor)
                .Include(o => o.VendorOrders).ThenInclude(v => v.Items)
                .Include(o => o.Payments)
                .Include(o => o.InstallmentPlan).ThenInclude(p => p!.Installments)
                .FirstAsync(o => o.Id == orderId);
            if (string.IsNullOrEmpty(order.Buyer.Email)) return;

            var latestPay = order.Payments.Where(p => p.Status == PaymentStatus.Succeeded).OrderByDescending(p => p.Id).FirstOrDefault();
            var receiptNo = latestPay?.ReceiptNumber ?? "RC-" + order.OrderNumber;
            var sb = new StringBuilder();
            sb.Append($"<h2>Thank you for your order, {WebUtility.HtmlEncode(order.ShippingName)}!</h2>");
            sb.Append($"<p>Receipt <strong>{receiptNo}</strong> &middot; Order <strong>{order.OrderNumber}</strong></p>");
            foreach (var vo in order.VendorOrders)
            {
                sb.Append($"<h3>{WebUtility.HtmlEncode(vo.Vendor.BrandName)}</h3><ul>");
                foreach (var i in vo.Items)
                    sb.Append($"<li>{WebUtility.HtmlEncode(i.ProductName)} ({WebUtility.HtmlEncode(i.Size)}, {WebUtility.HtmlEncode(i.Color)}) &times; {i.Quantity} &ndash; {Money.Format(i.UnitPrice * i.Quantity)}</li>");
                sb.Append("</ul>");
            }
            sb.Append($"<p>Items: {Money.Format(order.Subtotal)}<br>Shipping: {Money.Format(order.ShippingTotal)}<br>");
            if (order.DiscountTotal > 0) sb.Append($"Discounts: -{Money.Format(order.DiscountTotal)}<br>");
            sb.Append($"<strong>Order total: {Money.Format(order.GrandTotal)}</strong></p>");

            if (order.PaymentPlan == PaymentPlanType.Installment && order.InstallmentPlan != null)
            {
                var plan = order.InstallmentPlan;
                sb.Append($"<p><strong>Installment Plan ({plan.InstallmentCount} payments, 0% interest):</strong><br>");
                sb.Append($"Paid now: {Money.Format(plan.PaidAmount)} ({plan.PaidCount} of {plan.InstallmentCount})<br>");
                sb.Append($"Remaining balance: {Money.Format(plan.RemainingAmount)}</p>");
                sb.Append("<ul>");
                foreach (var inst in plan.Installments.OrderBy(i => i.InstallmentNumber))
                    sb.Append($"<li>Installment #{inst.InstallmentNumber}: {Money.Format(inst.Amount)} &ndash; {(inst.Status == InstallmentStatus.Paid ? "Paid" : $"Due {inst.DueDate:dd MMM yyyy}")}</li>");
                sb.Append("</ul>");
            }

            sb.Append($"<p>Ship to: {WebUtility.HtmlEncode(order.ShippingAddress)}</p>");
            sb.Append("<p>You can follow your order, pay upcoming installments, and print receipts any time under <em>My Orders</em>.</p>");

            await _email.SendAsync(order.Buyer.Email, $"Your LuxeThread receipt {receiptNo}", sb.ToString());
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Receipt email for order {OrderId} was not sent", orderId); }
    }

    private async Task SendInstallmentReceiptEmailAsync(int orderId, int installmentId)
    {
        try
        {
            var order = await _db.Orders.AsNoTracking().Include(o => o.Buyer)
                .Include(o => o.Payments)
                .Include(o => o.InstallmentPlan).ThenInclude(p => p!.Installments)
                .FirstAsync(o => o.Id == orderId);
            if (string.IsNullOrEmpty(order.Buyer.Email) || order.InstallmentPlan == null) return;

            var inst = order.InstallmentPlan.Installments.FirstOrDefault(i => i.Id == installmentId);
            if (inst == null) return;

            var pay = order.Payments.Where(p => p.InstallmentId == installmentId && p.Status == PaymentStatus.Succeeded)
                .OrderByDescending(p => p.Id).FirstOrDefault();
            var receiptNo = pay?.ReceiptNumber ?? $"RC-{order.OrderNumber}-I{inst.InstallmentNumber}";
            var plan = order.InstallmentPlan;

            var sb = new StringBuilder();
            sb.Append($"<h2>Installment payment received!</h2>");
            sb.Append($"<p>Hi {WebUtility.HtmlEncode(order.ShippingName)}, we received your payment for <strong>Installment #{inst.InstallmentNumber} of {plan.InstallmentCount}</strong> on order <strong>{order.OrderNumber}</strong>.</p>");
            sb.Append($"<p>Receipt: <strong>{receiptNo}</strong><br>");
            sb.Append($"Amount paid: <strong>{Money.Format(inst.Amount)}</strong><br>");
            sb.Append($"Total paid so far: {Money.Format(plan.PaidAmount)} / {Money.Format(plan.TotalAmount)}<br>");
            sb.Append(plan.RemainingAmount > 0
                ? $"Remaining balance: <strong>{Money.Format(plan.RemainingAmount)}</strong></p>"
                : "<strong>Your installment plan is now paid in full!</strong></p>");
            sb.Append("<p>You can view your payment schedule any time under <em>My Orders</em>.</p>");

            await _email.SendAsync(order.Buyer.Email, $"LuxeThread installment receipt {receiptNo}", sb.ToString());
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Installment receipt email for order {OrderId} installment {InstallmentId} was not sent", orderId, installmentId); }
    }
}
