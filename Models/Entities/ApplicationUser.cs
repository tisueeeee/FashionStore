using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace FashionStore.Models.Entities;

/// <summary>Every account is a buyer. A user "becomes" a vendor by owning a Vendor row (+ Vendor role).
/// Passwords live in PasswordHash (ASP.NET Identity PBKDF2) - never plain text.</summary>
public class ApplicationUser : IdentityUser<int>
{
    [Required, MaxLength(120)] public string FullName { get; set; } = "";
    [MaxLength(500)] public string? Address { get; set; }
    [MaxLength(255)] public string? AvatarPath { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Vendor? Vendor { get; set; }
    public Cart? Cart { get; set; }
    public ICollection<Order> Orders { get; set; } = new List<Order>();
    public ICollection<Review> Reviews { get; set; } = new List<Review>();
    public ICollection<UserSecurityToken> SecurityTokens { get; set; } = new List<UserSecurityToken>();
    public ICollection<UserAddress> Addresses { get; set; } = new List<UserAddress>();
}

public class ApplicationRole : IdentityRole<int>
{
    public ApplicationRole() { }
    public ApplicationRole(string name) : base(name) { }
}
