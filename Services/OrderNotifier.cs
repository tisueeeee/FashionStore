using System.Net;
using FashionStore.Data;
using FashionStore.Models.Enums;
using FashionStore.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

public enum RefundEvent { Requested, VendorAccepted, VendorRejected, AdminApproved, AdminRejected, Withdrawn, ShipmentUndone }

public interface IOrderNotifier
{
    /// <summary>Tells the buyer by email when a shop ships or delivers their order.</summary>
    Task ShipmentAsync(int vendorOrderId);
    /// <summary>Tells the people involved in a refund request what just happened.</summary>
    Task RefundAsync(int refundRequestId, RefundEvent what);
    /// <summary>Tells the vendor by email when a customer posts or updates a product review.</summary>
    Task ReviewAsync(int reviewId, bool isUpdated);
}

/// <summary>Email notifications. Sending is best-effort: a failed email never breaks the action that caused it.
/// With no SMTP server configured the emails are printed in the console (see SmtpEmailSender).</summary>
public class OrderNotifier : IOrderNotifier
{
    private readonly AppDbContext _db;
    private readonly IAppEmailSender _email;
    private readonly RefundOptions _refunds;
    private readonly ILogger<OrderNotifier> _logger;

    public OrderNotifier(AppDbContext db, IAppEmailSender email, IOptions<RefundOptions> refunds, ILogger<OrderNotifier> logger)
    {
        _db = db;
        _email = email;
        _refunds = refunds.Value;
        _logger = logger;
    }

    private static string H(string? text) => WebUtility.HtmlEncode(text ?? "");

    public async Task ShipmentAsync(int vendorOrderId)
    {
        try
        {
            var vo = await _db.VendorOrders.AsNoTracking()
                .Include(v => v.Vendor).Include(v => v.Order).ThenInclude(o => o.Buyer)
                .FirstOrDefaultAsync(v => v.Id == vendorOrderId);
            if (vo == null || string.IsNullOrEmpty(vo.Order.Buyer.Email)) return;

            string subject, body;
            if (vo.Status == FulfillmentStatus.Shipped)
            {
                subject = $"Your order {vo.Order.OrderNumber} from {vo.Vendor.BrandName} has shipped";
                body = $"<p>Good news, {H(vo.Order.ShippingName)}! <strong>{H(vo.Vendor.BrandName)}</strong> has shipped your order <strong>{vo.Order.OrderNumber}</strong>.</p>"
                     + (string.IsNullOrEmpty(vo.TrackingNumber) ? "" : $"<p>Tracking number: <strong>{H(vo.TrackingNumber)}</strong></p>")
                     + "<p>You can follow it any time under <em>My Orders</em>.</p>";
            }
            else if (vo.Status == FulfillmentStatus.Delivered)
            {
                subject = $"Your order {vo.Order.OrderNumber} from {vo.Vendor.BrandName} was delivered";
                body = $"<p>Your order <strong>{vo.Order.OrderNumber}</strong> from <strong>{H(vo.Vendor.BrandName)}</strong> is marked as delivered.</p>"
                     + $"<p>Something wrong? Under <em>My Orders</em> you can ask for a refund within {_refunds.WindowDays} days of delivery. You can also write a review of what you bought.</p>";
            }
            else return;

            await _email.SendAsync(vo.Order.Buyer.Email, subject, body);
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Shipment email for vendor order {Id} was not sent", vendorOrderId); }
    }

    public async Task RefundAsync(int refundRequestId, RefundEvent what)
    {
        try
        {
            var r = await _db.RefundRequests.AsNoTracking()
                .Include(x => x.Buyer)
                .Include(x => x.VendorOrder).ThenInclude(v => v.Order)
                .Include(x => x.VendorOrder).ThenInclude(v => v.Vendor).ThenInclude(v => v.User)
                .FirstOrDefaultAsync(x => x.Id == refundRequestId);
            if (r == null) return;

            var order = r.VendorOrder.Order.OrderNumber;
            var shop = H(r.VendorOrder.Vendor.BrandName);
            var amount = Money.Format(r.Amount);
            var buyerMail = r.Buyer.Email;
            var shopMail = r.VendorOrder.Vendor.ContactEmail ?? r.VendorOrder.Vendor.User.Email;

            switch (what)
            {
                case RefundEvent.Requested:
                    await Send(shopMail, $"New refund request for order {order}",
                        $"<p>A customer asked for a refund of <strong>{amount}</strong> on order <strong>{order}</strong>.</p>"
                        + $"<p><em>{H(r.Reason)}</em></p>"
                        + "<p>Open <em>My shop &rarr; Refunds</em> to look at the photos and answer. If you reject it, an admin will review the case.</p>");
                    break;
                case RefundEvent.VendorAccepted:
                    await Send(buyerMail, $"Your refund for order {order} was accepted",
                        $"<p><strong>{shop}</strong> accepted your refund request. <strong>{amount}</strong> is on its way back to your card; banks usually need a few business days to show it.</p>");
                    break;
                case RefundEvent.ShipmentUndone:
                    await Send(buyerMail, $"Delivery problem with order {order}: you have been refunded",
                        $"<p>We are sorry: <strong>{shop}</strong> could not complete the delivery of order <strong>{order}</strong> and cancelled the shipment.</p>"
                        + $"<p><em>{H(r.Reason)}</em></p>"
                        + $"<p><strong>{amount}</strong> is on its way back to your card; banks usually need a few business days to show it.</p>");
                    break;
                case RefundEvent.VendorRejected:
                    await Send(buyerMail, $"{r.VendorOrder.Vendor.BrandName} rejected your refund request for order {order}",
                        $"<p><strong>{shop}</strong> did not accept your request: <em>{H(r.VendorResponse)}</em></p>"
                        + "<p>Your case has been passed to an admin who will make the final decision. We will email you again.</p>");
                    break;
                case RefundEvent.AdminApproved:
                    await Send(buyerMail, $"Your refund for order {order} was approved",
                        $"<p>An admin reviewed your case and approved the refund of <strong>{amount}</strong>. It is on its way back to your card.</p>"
                        + (string.IsNullOrWhiteSpace(r.AdminNote) ? "" : $"<p>Note: <em>{H(r.AdminNote)}</em></p>"));
                    await Send(shopMail, $"Refund approved by admin for order {order}",
                        $"<p>An admin approved the refund of <strong>{amount}</strong> on order <strong>{order}</strong>.</p>"
                        + (string.IsNullOrWhiteSpace(r.AdminNote) ? "" : $"<p>Note: <em>{H(r.AdminNote)}</em></p>"));
                    break;
                case RefundEvent.AdminRejected:
                    await Send(buyerMail, $"Your refund request for order {order} was not approved",
                        "<p>An admin reviewed your case and decided not to refund this order.</p>"
                        + $"<p>Reason: <em>{H(r.AdminNote)}</em></p>");
                    await Send(shopMail, $"Admin rejected the refund request for order {order}",
                        $"<p>An admin decided in your favour on order <strong>{order}</strong>: no refund.</p>");
                    break;
                case RefundEvent.Withdrawn:
                    await Send(shopMail, $"Refund request for order {order} was withdrawn",
                        "<p>The customer withdrew the refund request. Nothing more to do.</p>");
                    break;
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Refund email for request {Id} was not sent", refundRequestId); }
    }

    public async Task ReviewAsync(int reviewId, bool isUpdated)
    {
        try
        {
            var r = await _db.Reviews.AsNoTracking()
                .Include(x => x.User)
                .Include(x => x.Photos)
                .Include(x => x.Product).ThenInclude(p => p.Vendor).ThenInclude(v => v.User)
                .FirstOrDefaultAsync(x => x.Id == reviewId);
            if (r == null) return;

            var shopMail = r.Product.Vendor.ContactEmail ?? r.Product.Vendor.User.Email;
            var action = isUpdated ? "updated their review" : "left a new review";
            var subject = isUpdated
                ? $"Updated {r.Rating}-star review on {r.Product.Name}"
                : $"New {r.Rating}-star review on {r.Product.Name}";

            var stars = new string('★', r.Rating) + new string('☆', 5 - r.Rating);
            var body = $"<p>Hi <strong>{H(r.Product.Vendor.BrandName)}</strong>,</p>"
                     + $"<p><strong>{H(r.User.FullName)}</strong> {action} on <strong>{H(r.Product.Name)}</strong>.</p>"
                     + $"<p>Rating: <strong>{stars} ({r.Rating}/5)</strong></p>"
                     + (string.IsNullOrWhiteSpace(r.Comment) ? "" : $"<p>Comment: <em>{H(r.Comment)}</em></p>")
                     + (r.Photos.Count > 0 ? $"<p>Attached photos: {r.Photos.Count}</p>" : "")
                     + "<p>You can view all reviews on the product page in your shop.</p>";

            await Send(shopMail, subject, body);
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Review notification email for review {Id} was not sent", reviewId); }
    }

    private async Task Send(string? to, string subject, string html)
    {
        if (string.IsNullOrWhiteSpace(to)) return;
        await _email.SendAsync(to, subject, html);
    }
}
