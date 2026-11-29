using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Services;

public interface IVendorOnboardingService
{
    Task<bool> IsBrandNameTakenAsync(string brandName);
    Task<(bool Success, string? Error)> BecomeVendorAsync(
        ApplicationUser user,
        string brandName,
        string? businessRegistrationName,
        string? ssmNumber,
        string? ssmDocumentPath,
        string? description,
        string? contactEmail);
}

/// <summary>A user submits a vendor registration: a Vendor row is created in Pending status for Admin approval.</summary>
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
        ApplicationUser user,
        string brandName,
        string? businessRegistrationName,
        string? ssmNumber,
        string? ssmDocumentPath,
        string? description,
        string? contactEmail)
    {
        brandName = brandName.Trim();

        if (await _db.Vendors.AnyAsync(v => v.UserId == user.Id))
            return (false, "You have already submitted a shop registration.");
        if (await IsBrandNameTakenAsync(brandName))
            return (false, "That brand name is already taken.");

        try
        {
            var vendor = new Vendor
            {
                UserId = user.Id,
                BrandName = brandName,
                BusinessRegistrationName = string.IsNullOrWhiteSpace(businessRegistrationName) ? null : businessRegistrationName.Trim(),
                SsmNumber = string.IsNullOrWhiteSpace(ssmNumber) ? null : ssmNumber.Trim(),
                SsmDocumentPath = ssmDocumentPath,
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                ContactEmail = string.IsNullOrWhiteSpace(contactEmail) ? user.Email : contactEmail.Trim(),
                Status = VendorStatus.Pending
            };
            _db.Vendors.Add(vendor);
            await _db.SaveChangesAsync();

            await _log.LogAsync(user.Id, "VendorApplicationSubmitted", nameof(Vendor), vendor.Id, $"{brandName} (SSM: {ssmNumber})");
            return (true, null);
        }
        catch (DbUpdateException)
        {
            return (false, "That brand name is already taken.");
        }
    }
}
