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

/// <summary>The only place where an Admin role can be granted: by another admin.
/// (Step 6 adds the full dashboard; this is the user-management part.)</summary>
[Authorize(Roles = Roles.Admin)]
[Route("admin/users")]
public class AdminUsersController : Controller
{
    private const int PageSize = 20;

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly RoleManager<ApplicationRole> _roles;
    private readonly IActivityLogger _log;

    public AdminUsersController(AppDbContext db, UserManager<ApplicationUser> users,
        RoleManager<ApplicationRole> roles, IActivityLogger log)
    {
        _db = db;
        _users = users;
        _roles = roles;
        _log = log;
    }

    private int CurrentUserId => int.Parse(_users.GetUserId(User)!);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, int page = 1)
    {
        page = Math.Max(1, page);
        var query = _db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(u => u.FullName.Contains(q) || (u.Email != null && u.Email.Contains(q)));
        }

        var total = await query.CountAsync();
        var rows = await query.OrderBy(u => u.Id)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(u => new AdminUserRowViewModel
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? "",
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt,
                BrandName = u.Vendor != null ? u.Vendor.BrandName : null
            })
            .ToListAsync();

        var adminRole = await _roles.FindByNameAsync(Roles.Admin);
        if (adminRole != null)
        {
            var ids = rows.Select(r => r.Id).ToList();
            var adminIds = await _db.UserRoles
                .Where(ur => ur.RoleId == adminRole.Id && ids.Contains(ur.UserId))
                .Select(ur => ur.UserId).ToListAsync();
            foreach (var r in rows) r.IsAdmin = adminIds.Contains(r.Id);
        }

        return View(new AdminUserListViewModel
        {
            Users = rows,
            Search = q,
            Page = page,
            TotalUsers = total,
            TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize))
        });
    }

    [HttpPost("{id:int}/grant-admin")]
    public async Task<IActionResult> GrantAdmin(int id)
    {
        var user = await _users.FindByIdAsync(id.ToString());
        if (user == null) return NotFound();
        if (!user.IsActive) return Back(false, "Activate the account before making it an admin.");
        if (await _users.IsInRoleAsync(user, Roles.Admin)) return Back(false, "That user is already an admin.");

        var result = await _users.AddToRoleAsync(user, Roles.Admin);
        if (!result.Succeeded) return Back(false, string.Join("; ", result.Errors.Select(e => e.Description)));

        await _log.LogAsync(CurrentUserId, "AdminGranted", nameof(ApplicationUser), user.Id, user.Email);
        return Back(true, $"{user.FullName} is now an admin.");
    }

    [HttpPost("{id:int}/revoke-admin")]
    public async Task<IActionResult> RevokeAdmin(int id)
    {
        if (id == CurrentUserId) return Back(false, "You cannot remove your own admin role.");

        var user = await _users.FindByIdAsync(id.ToString());
        if (user == null) return NotFound();
        if (!await _users.IsInRoleAsync(user, Roles.Admin)) return Back(false, "That user is not an admin.");

        var admins = await _users.GetUsersInRoleAsync(Roles.Admin);
        if (admins.Count <= 1) return Back(false, "At least one admin must remain.");

        var result = await _users.RemoveFromRoleAsync(user, Roles.Admin);
        if (!result.Succeeded) return Back(false, string.Join("; ", result.Errors.Select(e => e.Description)));

        await _users.UpdateSecurityStampAsync(user); // forces that user to log in again without admin rights
        await _log.LogAsync(CurrentUserId, "AdminRevoked", nameof(ApplicationUser), user.Id, user.Email);
        return Back(true, $"{user.FullName} is no longer an admin.");
    }

    [HttpPost("{id:int}/deactivate")]
    public async Task<IActionResult> Deactivate(int id)
    {
        if (id == CurrentUserId) return Back(false, "You cannot deactivate your own account.");

        var user = await _users.FindByIdAsync(id.ToString());
        if (user == null) return NotFound();
        if (await _users.IsInRoleAsync(user, Roles.Admin)) return Back(false, "Remove the admin role first.");

        user.IsActive = false;
        user.UpdatedAt = DateTime.UtcNow;
        await _users.UpdateAsync(user);
        await _users.SetLockoutEnabledAsync(user, true);
        await _users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        await _users.UpdateSecurityStampAsync(user); // kicks out any active session

        await _log.LogAsync(CurrentUserId, "UserDeactivated", nameof(ApplicationUser), user.Id, user.Email);
        return Back(true, $"{user.FullName} has been deactivated.");
    }

    [HttpPost("{id:int}/activate")]
    public async Task<IActionResult> Activate(int id)
    {
        var user = await _users.FindByIdAsync(id.ToString());
        if (user == null) return NotFound();

        user.IsActive = true;
        user.UpdatedAt = DateTime.UtcNow;
        await _users.UpdateAsync(user);
        await _users.SetLockoutEndDateAsync(user, null);
        await _users.ResetAccessFailedCountAsync(user);

        await _log.LogAsync(CurrentUserId, "UserActivated", nameof(ApplicationUser), user.Id, user.Email);
        return Back(true, $"{user.FullName} has been re-activated.");
    }

    private IActionResult Back(bool success, string message)
    {
        TempData[success ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Index));
    }
}
