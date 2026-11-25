using FashionStore.Data;
using FashionStore.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Services;

public static class RefundQueries
{
    /// <summary>A refund request with everything its detail pages show.</summary>
    public static IQueryable<RefundRequest> Detailed(AppDbContext db) =>
        db.RefundRequests.AsNoTracking()
            .Include(r => r.Photos)
            .Include(r => r.Buyer)
            .Include(r => r.DecidedByAdmin)
            .Include(r => r.VendorOrder).ThenInclude(v => v.Order)
            .Include(r => r.VendorOrder).ThenInclude(v => v.Vendor)
            .Include(r => r.VendorOrder).ThenInclude(v => v.Items);
}
