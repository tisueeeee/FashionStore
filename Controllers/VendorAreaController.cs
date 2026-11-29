using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Controllers;

/// <summary>Base for every vendor-only page. Only users with the Vendor role get in, and every
/// query in the derived controllers is filtered by <see cref="Shop"/>, so a vendor can never see or
/// change another vendor's data.</summary>
[Authorize(Roles = Roles.Vendor)]
public abstract class VendorAreaController : Controller
{
    protected const int LowStockThreshold = 5;

    protected readonly AppDbContext Db;
    protected readonly UserManager<ApplicationUser> Users;

    protected Vendor Shop { get; private set; } = null!;
    protected int CurrentUserId => int.Parse(Users.GetUserId(User)!);

    protected VendorAreaController(AppDbContext db, UserManager<ApplicationUser> users)
    {
        Db = db;
        Users = users;
    }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var userId = CurrentUserId;
        var shop = await Db.Vendors.FirstOrDefaultAsync(v => v.UserId == userId);
        if (shop == null)
        {
            context.Result = RedirectToAction("BecomeVendor", "Account");
            return;
        }
        if (shop.Status == VendorStatus.Pending)
        {
            context.Result = View("~/Views/Shared/VendorPending.cshtml", shop);
            return;
        }
        if (shop.Status == VendorStatus.Rejected)
        {
            context.Result = View("~/Views/Shared/VendorRejected.cshtml", shop);
            return;
        }
        if (shop.Status == VendorStatus.Suspended)
        {
            context.Result = View("~/Views/Shared/VendorSuspended.cshtml");
            return;
        }

        Shop = shop;
        await next();
    }
}
