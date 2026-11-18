using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Services;

public interface IVendorOnboardingService
{
    Task<bool> IsBrandNameTakenAsync(string brandName);
    Task<(bool Success, string? Error)> BecomeVendorAsync(ApplicationUser user, string brandName, string? description, string? contactEmail);
}

/// <summary>A user "becomes" a vendor: a Vendor row is created and the Vendor role is added.
/// The user keeps the Buyer role, so they can still shop.</summary>
public class VendorOnboardingService : IVendorOnboardingService
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IActivityLogger _log;

    public VendorOnboardingService(AppDbContext db, UserManager<ApplicationUser> users, IActivityLogger log)
    {
        _db = db;
        _users = users;
        _log = log;
    }

    public Task<bool> IsBrandNameTakenAsync(string brandName) =>
        _db.Vendors.AnyAsync(v => v.BrandName == brandName.Trim());

    public async Task<(bool Success, string? Error)> BecomeVendorAsync(
        ApplicationUser user, string brandName, string? description, string? contactEmail)
    {
        brandName = brandName.Trim();

        if (await _db.Vendors.AnyAsync(v => v.UserId == user.Id))
            return (false, "You already have a shop.");
        if (await IsBrandNameTakenAsync(brandName))
            return (false, "That brand name is already taken.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var vendor = new Vendor
            {
                UserId = user.Id,
                BrandName = brandName,
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                ContactEmail = string.IsNullOrWhiteSpace(contactEmail) ? user.Email : contactEmail.Trim()
            };
            _db.Vendors.Add(vendor);
            await _db.SaveChangesAsync();

            var roleResult = await _users.AddToRoleAsync(user, Roles.Vendor);
            if (!roleResult.Succeeded)
            {
                await tx.RollbackAsync();
                return (false, string.Join("; ", roleResult.Errors.Select(e => e.Description)));
            }

            await tx.CommitAsync();
            await _log.LogAsync(user.Id, "VendorCreated", nameof(Vendor), vendor.Id, brandName);
            return (true, null);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync();
            return (false, "That brand name is already taken.");
        }
    }
}
