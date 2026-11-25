using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FashionStore.Models.Entities;

/// <summary>
/// Address book allowing buyers to store, label, and manage multiple delivery addresses.
/// </summary>
public class UserAddress
{
    public int Id { get; set; }

    public int UserId { get; set; }

    /// <summary>Label to identify address (e.g., "Home", "Office", "Parents").</summary>
    [Required, MaxLength(50)]
    public string Label { get; set; } = "Home";

    [Required, MaxLength(120)]
    public string RecipientName { get; set; } = "";

    [Required, MaxLength(30)]
    public string PhoneNumber { get; set; } = "";

    [Required, MaxLength(200)]
    public string AddressLine1 { get; set; } = "";

    [MaxLength(200)]
    public string? AddressLine2 { get; set; }

    [Required, MaxLength(100)]
    public string City { get; set; } = "";

    [Required, MaxLength(100)]
    public string State { get; set; } = "";

    [Required, MaxLength(20)]
    public string PostalCode { get; set; } = "";

    [Required, MaxLength(60)]
    public string Country { get; set; } = "Malaysia";

    /// <summary>Indicates whether this is the default shipping address for checkout.</summary>
    public bool IsDefault { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;

    [NotMapped]
    public string FormattedAddress =>
        string.Join(", ", new[] { AddressLine1, AddressLine2, $"{PostalCode} {City}", State, Country }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
}

