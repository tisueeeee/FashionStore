using System.Security.Claims;
using FashionStore.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

/// <summary>Adds FullName and Avatar to the login cookie so the navbar needs no database query.
/// After the profile changes, call SignInManager.RefreshSignInAsync to refresh them.</summary>
public class AppClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, ApplicationRole>
{
    public AppClaimsPrincipalFactory(UserManager<ApplicationUser> users, RoleManager<ApplicationRole> roles,
        IOptions<IdentityOptions> options) : base(users, roles, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("FullName", user.FullName));
        if (!string.IsNullOrEmpty(user.AvatarPath))
            identity.AddClaim(new Claim("Avatar", user.AvatarPath));
        return identity;
    }
}
