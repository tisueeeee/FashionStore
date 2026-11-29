using System.Security.Claims;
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

/// <summary>Admin view of every shop, with review/approval for new applications,
/// and suspend / re-activate for active vendors.</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/vendors")]
public class AdminVendorsController : Controller
{
    private const int PageSize = 20;
    private readonly AppDbContext _db;
    private readonly IActivityLogger _log;
    private readonly IAppEmailSender _email;
    private readonly UserManager<ApplicationUser> _users;

    public AdminVendorsController(AppDbContext db, IActivityLogger log, IAppEmailSender email, UserManager<ApplicationUser> users)
    {
        _db = db;
        _log = log;
        _email = email;
        _users = users;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? tab = "all", int page = 1)
    {
        page = Math.Max(1, page);
        tab = string.IsNullOrWhiteSpace(tab) ? "all" : tab.Trim().ToLowerInvariant();

        // Status counts for tabs
        var pendingCount = await _db.Vendors.CountAsync(v => v.Status == VendorStatus.Pending);
        var activeCount = await _db.Vendors.CountAsync(v => v.Status == VendorStatus.Active);
        var suspendedCount = await _db.Vendors.CountAsync(v => v.Status == VendorStatus.Suspended);
        var rejectedCount = await _db.Vendors.CountAsync(v => v.Status == VendorStatus.Rejected);
        var allCount = await _db.Vendors.CountAsync();

        var query = _db.Vendors.AsNoTracking().AsQueryable();

        // Tab filtering
        query = tab switch
        {
            "pending" => query.Where(v => v.Status == VendorStatus.Pending),
            "active" => query.Where(v => v.Status == VendorStatus.Active),
            "suspended" => query.Where(v => v.Status == VendorStatus.Suspended),
            "rejected" => query.Where(v => v.Status == VendorStatus.Rejected),
            _ => query
        };

        // Search filtering
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(v => v.BrandName.Contains(q)
                || v.User.FullName.Contains(q)
                || (v.User.Email != null && v.User.Email.Contains(q))
                || (v.BusinessRegistrationName != null && v.BusinessRegistrationName.Contains(q))
                || (v.SsmNumber != null && v.SsmNumber.Contains(q)));
        }

        var total = await query.CountAsync();

        // Order pending applications first, then newest
        var items = await query
            .OrderBy(v => v.Status == VendorStatus.Pending ? 0 : 1)
            .ThenByDescending(v => v.CreatedAt)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(v => new AdminVendorRowViewModel
            {
                Id = v.Id,
                BrandName = v.BrandName,
                OwnerName = v.User.FullName,
                OwnerEmail = v.User.Email ?? "",
                BusinessRegistrationName = v.BusinessRegistrationName,
                SsmNumber = v.SsmNumber,
                SsmDocumentPath = v.SsmDocumentPath,
                AdminNotes = v.AdminNotes,
                ProductCount = v.Products.Count,
                PaidOrders = v.VendorOrders.Count(o => o.Order.Status == OrderStatus.Paid),
                Revenue = v.VendorOrders.Where(o => o.Order.Status == OrderStatus.Paid && o.Status != FulfillmentStatus.Cancelled && o.Status != FulfillmentStatus.Refunded)
                    .Sum(o => (decimal?)(o.Subtotal + o.ShippingFee - o.VendorDiscount)) ?? 0m,
                Status = v.Status,
                CreatedAt = v.CreatedAt,
                ReviewedAt = v.ReviewedAt
            }).ToListAsync();

        var model = new AdminVendorListViewModel
        {
            Items = items,
            Search = q,
            Page = page,
            Total = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)),
            CurrentTab = tab,
            PendingCount = pendingCount,
            ActiveCount = activeCount,
            SuspendedCount = suspendedCount,
            RejectedCount = rejectedCount,
            AllCount = allCount
        };

        return View(model);
    }

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, string? currentTab = "pending")
    {
        var vendor = await _db.Vendors.Include(v => v.User).FirstOrDefaultAsync(v => v.Id == id);
        if (vendor == null) return NotFound();

        vendor.Status = VendorStatus.Active;
        vendor.ReviewedAt = DateTime.UtcNow;
        vendor.ReviewedByAdminId = CurrentUserId;
        vendor.AdminNotes = "Approved by admin.";
        vendor.UpdatedAt = DateTime.UtcNow;

        if (vendor.User != null && !await _users.IsInRoleAsync(vendor.User, Roles.Vendor))
        {
            await _users.AddToRoleAsync(vendor.User, Roles.Vendor);
        }

        await _db.SaveChangesAsync();

        await _log.LogAsync(CurrentUserId, "VendorApproved", nameof(Vendor), vendor.Id,
            $"Brand: {vendor.BrandName}, Owner: {vendor.User?.Email}");

        // Email vendor regarding approval
        var recipientEmail = vendor.ContactEmail ?? vendor.User?.Email;
        if (!string.IsNullOrEmpty(recipientEmail))
        {
            var vendorDashboardUrl = Url.Action("Index", "Vendor", null, Request.Scheme);
            await _email.SendAsync(
                recipientEmail,
                "Congratulations! Your LuxeThread Vendor Registration is Approved",
                $"<p>Dear {System.Net.WebUtility.HtmlEncode(vendor.User?.FullName ?? vendor.BrandName)},</p>" +
                $"<p>We are delighted to inform you that your application to become a verified vendor for <strong>{System.Net.WebUtility.HtmlEncode(vendor.BrandName)}</strong> has been approved!</p>" +
                $"<p>Your shop is now active and your vendor privileges have been enabled. You can now access the Vendor Dashboard to set up your shop profile, upload products, and manage your inventory.</p>" +
                $"<p style='margin:1.5rem 0;'><a href=\"{vendorDashboardUrl}\" style='display:inline-block;padding:12px 24px;background:#c5a880;color:#111;text-decoration:none;border-radius:6px;font-weight:bold;'>Go to Vendor Dashboard</a></p>" +
                $"<div style='background:#f4f4f4;padding:12px;border-radius:6px;margin:1rem 0;'>" +
                $"<strong>Vendor Terms Reminder:</strong>" +
                $"<ul style='margin:0.5rem 0 0;padding-left:20px;'>" +
                $"<li>Platform Commission Rate: 10% on completed customer orders</li>" +
                $"<li>Payouts are scheduled bi-weekly upon successful order completion</li>" +
                $"<li>Ensure products comply with genuine fashion items and quality guidelines</li>" +
                $"</ul>" +
                $"</div>" +
                $"<p>Welcome to LuxeThread. We look forward to your collections!</p>" +
                $"<p>Warm regards,<br/>The LuxeThread Marketplace Team</p>");
        }

        TempData["Success"] = $"Vendor application for \"{vendor.BrandName}\" approved successfully. Notification email sent.";
        return RedirectToAction(nameof(Index), new { tab = currentTab });
    }

    [HttpPost("{id:int}/reject")]
    public async Task<IActionResult> Reject(int id, string? reason, string? currentTab = "pending")
    {
        var vendor = await _db.Vendors.Include(v => v.User).FirstOrDefaultAsync(v => v.Id == id);
        if (vendor == null) return NotFound();

        var adminFeedback = string.IsNullOrWhiteSpace(reason)
            ? "Your business registration documents could not be verified according to our marketplace standards."
            : reason.Trim();

        vendor.Status = VendorStatus.Rejected;
        vendor.ReviewedAt = DateTime.UtcNow;
        vendor.ReviewedByAdminId = CurrentUserId;
        vendor.AdminNotes = adminFeedback;
        vendor.UpdatedAt = DateTime.UtcNow;

        if (vendor.User != null && await _users.IsInRoleAsync(vendor.User, Roles.Vendor))
        {
            await _users.RemoveFromRoleAsync(vendor.User, Roles.Vendor);
        }

        await _db.SaveChangesAsync();

        await _log.LogAsync(CurrentUserId, "VendorRejected", nameof(Vendor), vendor.Id,
            $"Brand: {vendor.BrandName}, Reason: {adminFeedback}");

        // Email vendor regarding rejection
        var recipientEmail = vendor.ContactEmail ?? vendor.User?.Email;
        if (!string.IsNullOrEmpty(recipientEmail))
        {
            await _email.SendAsync(
                recipientEmail,
                "Update regarding your LuxeThread Vendor Registration",
                $"<p>Dear {System.Net.WebUtility.HtmlEncode(vendor.User?.FullName ?? vendor.BrandName)},</p>" +
                $"<p>Thank you for submitting a vendor application for <strong>{System.Net.WebUtility.HtmlEncode(vendor.BrandName)}</strong> on LuxeThread.</p>" +
                $"<p>After reviewing your submission and business documentation, our administration team was unable to approve your application at this time.</p>" +
                $"<p><strong>Reason for rejection / Reviewer notes:</strong></p>" +
                $"<blockquote style='background:#fdf2f2;border-left:4px solid #e53e3e;padding:12px 16px;margin:1rem 0;color:#9b2c2c;'>" +
                $"{System.Net.WebUtility.HtmlEncode(adminFeedback)}" +
                $"</blockquote>" +
                $"<p>If you have any questions or wish to rectify your SSM documentation, you may re-apply through your LuxeThread account or contact our vendor support desk.</p>" +
                $"<p>Sincerely,<br/>The LuxeThread Marketplace Team</p>");
        }

        TempData["Success"] = $"Vendor application for \"{vendor.BrandName}\" has been rejected. Notification email sent.";
        return RedirectToAction(nameof(Index), new { tab = currentTab });
    }

    [HttpPost("{id:int}/suspend")]
    public async Task<IActionResult> Suspend(int id, string? currentTab = "all") => await SetStatus(id, VendorStatus.Suspended, currentTab);

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id, string? currentTab = "all") => await SetStatus(id, VendorStatus.Active, currentTab);

    private async Task<IActionResult> SetStatus(int id, VendorStatus status, string? currentTab = "all")
    {
        var vendor = await _db.Vendors.FirstOrDefaultAsync(v => v.Id == id);
        if (vendor == null) return NotFound();

        vendor.Status = status;
        vendor.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _log.LogAsync(CurrentUserId, status == VendorStatus.Suspended ? "VendorSuspended" : "VendorActivated",
            nameof(Vendor), vendor.Id, vendor.BrandName);
        TempData["Success"] = status == VendorStatus.Suspended
            ? $"{vendor.BrandName} is suspended: its products are hidden and the owner cannot use the vendor tools."
            : $"{vendor.BrandName} is active again.";
        return RedirectToAction(nameof(Index), new { tab = currentTab });
    }
}
