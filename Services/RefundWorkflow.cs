using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

public interface IRefundWorkflow
{
    /// <summary>Can the buyer ask for a refund on this shop order right now? (and if not, why not)</summary>
    (bool Allowed, string? Reason) CanRequest(Order order, VendorOrder vo, DateTime nowUtc);

    Task<(RefundRequest? Request, string? Error)> RequestAsync(int buyerId, int vendorOrderId, string reason, IReadOnlyList<IFormFile> photos);
    Task<string?> VendorAcceptAsync(int vendorId, int requestId, bool restock);
    Task<string?> VendorRejectAsync(int vendorId, int requestId, string reason);
    Task<string?> AdminApproveAsync(int adminId, int requestId, string? note, bool restock);
    Task<string?> AdminRejectAsync(int adminId, int requestId, string note);
    Task<string?> WithdrawAsync(int buyerId, int requestId);

    /// <summary>Shop cancels a shipment that has a logistics problem (lost, damaged, returned). Only while Shipped.
    /// The buyer is refunded in full at once; no admin involved.</summary>
    Task<string?> UndoShipmentAsync(int vendorId, int vendorOrderId, string reason, bool restock);
}

/// <summary>
/// The refund journey (every method returns null on success, or a message to show the user):
///   buyer requests (reason + 1-5 photos)  ->  shop ACCEPTS: refunded at once, no admin needed
///                                         ->  shop REJECTS: sent to an admin, who APPROVES (refund) or REJECTS (final)
/// The buyer may withdraw while the request is still open. Moving money is PaymentService's job.
/// </summary>
public class RefundWorkflow : IRefundWorkflow
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _payments;
    private readonly IImageStorage _images;
    private readonly IActivityLogger _log;
    private readonly IOrderNotifier _notifier;
    private readonly RefundOptions _options;

    public RefundWorkflow(AppDbContext db, IPaymentService payments, IImageStorage images, IActivityLogger log,
        IOrderNotifier notifier, IOptions<RefundOptions> options)
    {
        _db = db;
        _payments = payments;
        _images = images;
        _log = log;
        _notifier = notifier;
        _options = options.Value;
    }

    public (bool Allowed, string? Reason) CanRequest(Order order, VendorOrder vo, DateTime nowUtc)
    {
        if (order.Status != OrderStatus.Paid) return (false, "Only paid orders can be refunded.");
        if (vo.RefundRequest != null) return (false, "A refund request already exists for this order.");
        if (vo.Status == FulfillmentStatus.Pending)
            return (false, "The shop has not shipped this order yet. You can ask for a refund once it has been shipped.");
        if (vo.Status is FulfillmentStatus.Cancelled or FulfillmentStatus.Refunded)
            return (false, "This order can no longer be refunded.");
        if (vo.Status == FulfillmentStatus.Delivered && vo.DeliveredAt.HasValue
            && nowUtc > vo.DeliveredAt.Value.AddDays(_options.WindowDays))
            return (false, $"The {_options.WindowDays}-day refund period after delivery has ended.");
        return (true, null);
    }

    // ───────────────────────── buyer ─────────────────────────
    public async Task<(RefundRequest? Request, string? Error)> RequestAsync(int buyerId, int vendorOrderId, string reason, IReadOnlyList<IFormFile> photos)
    {
        reason = (reason ?? "").Trim();
        if (reason.Length < 20) return (null, "Please explain what is wrong (at least 20 characters).");
        var files = photos.Where(f => f.Length > 0).ToList();
        if (files.Count == 0) return (null, "Please add at least one photo as evidence.");
        if (files.Count > _options.MaxPhotos) return (null, $"You can add up to {_options.MaxPhotos} photos.");

        var vo = await _db.VendorOrders.AsNoTracking().Include(v => v.Order).Include(v => v.RefundRequest)
            .FirstOrDefaultAsync(v => v.Id == vendorOrderId && v.Order.BuyerId == buyerId);
        if (vo == null) return (null, "Order not found.");
        var (allowed, why) = CanRequest(vo.Order, vo, DateTime.UtcNow);
        if (!allowed) return (null, why);

        var saved = new List<string>();
        foreach (var file in files)
        {
            var (path, error) = await _images.SaveAsync(file, "refunds");
            if (error != null)
            {
                foreach (var p in saved) _images.Delete(p);
                return (null, $"Photo \"{file.FileName}\": {error}");
            }
            saved.Add(path!);
        }

        var request = new RefundRequest { VendorOrderId = vo.Id, BuyerId = buyerId, Reason = reason, Amount = vo.Total };
        foreach (var path in saved) request.Photos.Add(new RefundPhoto { ImagePath = path });
        _db.RefundRequests.Add(request);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            foreach (var p in saved) _images.Delete(p);
            return (null, "A refund request already exists for this order.");
        }

        await _log.LogAsync(buyerId, "RefundRequested", nameof(RefundRequest), request.Id, $"{vo.Order.OrderNumber} {Money.Format(request.Amount)}");
        await _notifier.RefundAsync(request.Id, RefundEvent.Requested);
        return (request, null);
    }

    public async Task<string?> WithdrawAsync(int buyerId, int requestId)
    {
        var now = DateTime.UtcNow;
        var rows = await _db.RefundRequests
            .Where(r => r.Id == requestId && r.BuyerId == buyerId
                        && (r.Status == RefundRequestStatus.PendingVendor || r.Status == RefundRequestStatus.PendingAdmin))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RefundRequestStatus.Withdrawn).SetProperty(r => r.UpdatedAt, now));
        if (rows == 0) return "This request can no longer be withdrawn.";

        await _log.LogAsync(buyerId, "RefundWithdrawn", nameof(RefundRequest), requestId);
        await _notifier.RefundAsync(requestId, RefundEvent.Withdrawn);
        return null;
    }

    // ───────────────────────── shop ─────────────────────────
    public async Task<string?> VendorAcceptAsync(int vendorId, int requestId, bool restock)
    {
        var request = await LoadAsync(requestId);
        if (request == null || request.VendorOrder.VendorId != vendorId) return "Request not found.";
        if (request.Status != RefundRequestStatus.PendingVendor) return "This request has already been handled.";

        // the shop said yes: no admin needed, the money goes back now
        return await RefundNowAsync(request, RefundRequestStatus.PendingVendor, restock, request.VendorOrder.Vendor.UserId, null);
    }

    public async Task<string?> VendorRejectAsync(int vendorId, int requestId, string reason)
    {
        reason = (reason ?? "").Trim();
        if (reason.Length < 10) return "Please tell the customer why you are rejecting (at least 10 characters).";

        var request = await LoadAsync(requestId);
        if (request == null || request.VendorOrder.VendorId != vendorId) return "Request not found.";

        var now = DateTime.UtcNow;
        var rows = await _db.RefundRequests.Where(r => r.Id == requestId && r.Status == RefundRequestStatus.PendingVendor)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RefundRequestStatus.PendingAdmin)   // escalate to an admin
                .SetProperty(r => r.VendorResponse, reason)
                .SetProperty(r => r.VendorRespondedAt, now)
                .SetProperty(r => r.UpdatedAt, now));
        if (rows == 0) return "This request has already been handled.";

        await _log.LogAsync(request.VendorOrder.Vendor.UserId, "RefundRejectedByShop", nameof(RefundRequest), requestId, request.VendorOrder.Order.OrderNumber);
        await _notifier.RefundAsync(requestId, RefundEvent.VendorRejected);
        return null;
    }

    public async Task<string?> UndoShipmentAsync(int vendorId, int vendorOrderId, string reason, bool restock)
    {
        reason = (reason ?? "").Trim();
        if (reason.Length < 10) return "Please describe the logistics problem (at least 10 characters).";
        if (reason.Length > 900) reason = reason[..900];

        var vo = await _db.VendorOrders.AsNoTracking().Include(v => v.Order).Include(v => v.Vendor).Include(v => v.RefundRequest)
            .FirstOrDefaultAsync(v => v.Id == vendorOrderId && v.VendorId == vendorId);
        if (vo == null) return "Order not found.";
        if (vo.Order.Status != OrderStatus.Paid) return "Only paid orders can be changed.";
        if (vo.Status != FulfillmentStatus.Shipped)
            return "Only an order that is Shipped can be undone. Once it is delivered, the customer must ask for a refund.";
        if (vo.RefundRequest != null)
            return "The customer already has a refund request for this order. Please answer it under Refunds instead.";

        // record the case as a refund request that is already answered "yes" by the shop
        var tracking = string.IsNullOrWhiteSpace(vo.TrackingNumber) ? "" : $" (tracking {vo.TrackingNumber})";
        var request = new RefundRequest
        {
            VendorOrderId = vo.Id, BuyerId = vo.Order.BuyerId, Amount = vo.Total,
            Reason = $"Shipment cancelled by the shop because of a delivery problem{tracking}: {reason}",
            Status = RefundRequestStatus.PendingVendor
        };
        _db.RefundRequests.Add(request);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateException) { return "A refund request already exists for this order."; }

        // reload as a clean, untracked copy (same way the accept/approve paths do) instead of hanging the loaded graph on the tracked request
        var loaded = await LoadAsync(request.Id);
        if (loaded == null) return "Request not found.";
        var error = await RefundNowAsync(loaded, RefundRequestStatus.PendingVendor, restock, vo.Vendor.UserId, null, RefundEvent.ShipmentUndone);
        if (error != null)
        {
            // money did not move (e.g. Stripe error): leave the order exactly as it was
            await _db.RefundRequests.Where(r => r.Id == request.Id && r.Status == RefundRequestStatus.PendingVendor).ExecuteDeleteAsync();
            return error;
        }

        // the shipment record is voided
        await _db.VendorOrders.Where(v => v.Id == vo.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.TrackingNumber, (string?)null).SetProperty(v => v.ShippedAt, (DateTime?)null));
        await _log.LogAsync(vo.Vendor.UserId, "ShipmentUndone", nameof(VendorOrder), vo.Id, $"{vo.Order.OrderNumber}{tracking}: {reason}");
        return null;
    }

    // ───────────────────────── admin ─────────────────────────
    public async Task<string?> AdminApproveAsync(int adminId, int requestId, string? note, bool restock)
    {
        var request = await LoadAsync(requestId);
        if (request == null) return "Request not found.";
        if (request.Status != RefundRequestStatus.PendingAdmin) return "This request is not waiting for an admin.";
        return await RefundNowAsync(request, RefundRequestStatus.PendingAdmin, restock, adminId, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
    }

    public async Task<string?> AdminRejectAsync(int adminId, int requestId, string note)
    {
        note = (note ?? "").Trim();
        if (note.Length < 10) return "Please explain your decision (at least 10 characters).";

        var request = await LoadAsync(requestId);
        if (request == null) return "Request not found.";

        var now = DateTime.UtcNow;
        var rows = await _db.RefundRequests.Where(r => r.Id == requestId && r.Status == RefundRequestStatus.PendingAdmin)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RefundRequestStatus.RejectedByAdmin)
                .SetProperty(r => r.DecidedByAdminId, adminId)
                .SetProperty(r => r.AdminNote, note)
                .SetProperty(r => r.AdminDecidedAt, now)
                .SetProperty(r => r.UpdatedAt, now));
        if (rows == 0) return "This request is not waiting for an admin.";

        await _log.LogAsync(adminId, "RefundRejectedByAdmin", nameof(RefundRequest), requestId, request.VendorOrder.Order.OrderNumber);
        await _notifier.RefundAsync(requestId, RefundEvent.AdminRejected);
        return null;
    }

    // ───────────────────────── shared ─────────────────────────
    private Task<RefundRequest?> LoadAsync(int id) =>
        _db.RefundRequests.AsNoTracking()
            .Include(r => r.VendorOrder).ThenInclude(v => v.Order)
            .Include(r => r.VendorOrder).ThenInclude(v => v.Vendor)
            .FirstOrDefaultAsync(r => r.Id == id);

    /// <summary>Returns the money (Stripe), then records it. The Stripe call carries a key made from the request id,
    /// so repeating it (double click, retry after an error) can never refund twice.</summary>
    private async Task<string?> RefundNowAsync(RefundRequest request, RefundRequestStatus expected, bool restock, int actorId, string? adminNote, RefundEvent? vendorEvent = null)
    {
        var vo = request.VendorOrder;
        var (refundId, error) = await _payments.RefundAmountAsync(vo.OrderId, request.Amount, $"refund-request-{request.Id}", vo.Order.OrderNumber);
        if (error != null) return error;

        var now = DateTime.UtcNow;
        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            // only one caller can move the request from "waiting" to "refunded"
            var claimed = await _db.RefundRequests.Where(r => r.Id == request.Id && r.Status == expected)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RefundRequestStatus.Refunded)
                    .SetProperty(r => r.StripeRefundId, refundId)
                    .SetProperty(r => r.RefundedAt, now)
                    .SetProperty(r => r.RestockItems, restock)
                    .SetProperty(r => r.UpdatedAt, now));
            if (claimed == 0)
            {
                await tx.RollbackAsync();
                return "This request has already been handled.";
            }

            if (expected == RefundRequestStatus.PendingVendor)
                await _db.RefundRequests.Where(r => r.Id == request.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.VendorRespondedAt, now));
            else
                await _db.RefundRequests.Where(r => r.Id == request.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.DecidedByAdminId, actorId)
                        .SetProperty(r => r.AdminDecidedAt, now)
                        .SetProperty(r => r.AdminNote, adminNote));

            await _db.VendorOrders.Where(v => v.Id == vo.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, FulfillmentStatus.Refunded).SetProperty(v => v.UpdatedAt, now));

            if (restock)
            {
                var lines = await _db.OrderItems.Where(i => i.VendorOrderId == vo.Id)
                    .Select(i => new { i.SkuId, i.Quantity }).ToListAsync();
                foreach (var line in lines)
                {
                    var skuId = line.SkuId;
                    var qty = line.Quantity;
                    await _db.ProductSkus.Where(s => s.Id == skuId)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.StockQuantity, x => x.StockQuantity + qty));
                }
            }

            // every shop part refunded -> the whole order counts as refunded
            var orderId = vo.OrderId;
            var anyLeft = await _db.VendorOrders.AnyAsync(v => v.OrderId == orderId && v.Status != FulfillmentStatus.Refunded);
            if (!anyLeft)
            {
                await _db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.Paid)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Refunded));
                await _db.Payments.Where(p => p.OrderId == orderId && p.Status == PaymentStatus.Succeeded)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Refunded));
                await _db.InstallmentPlans.Where(p => p.OrderId == orderId && p.Status != InstallmentPlanStatus.Refunded)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, InstallmentPlanStatus.Refunded).SetProperty(p => p.CancelledAt, now));
                await _db.Installments.Where(i => i.InstallmentPlan.OrderId == orderId
                                                  && (i.Status == InstallmentStatus.Pending || i.Status == InstallmentStatus.Overdue))
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InstallmentStatus.Refunded));
            }

            await tx.CommitAsync();
        }

        var byShop = expected == RefundRequestStatus.PendingVendor;
        if (vendorEvent == null) await _log.LogAsync(actorId, byShop ? "RefundAcceptedByShop" : "RefundApprovedByAdmin", nameof(RefundRequest), request.Id,
            $"{vo.Order.OrderNumber} {Money.Format(request.Amount)}");
        await _notifier.RefundAsync(request.Id, vendorEvent ?? (byShop ? RefundEvent.VendorAccepted : RefundEvent.AdminApproved));
        return null;
    }
}
