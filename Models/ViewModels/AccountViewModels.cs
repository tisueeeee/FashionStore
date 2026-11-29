using System.ComponentModel.DataAnnotations;
using FashionStore.Models.Validation;

namespace FashionStore.Models.ViewModels;

public class RegisterViewModel
{
    [Required, StringLength(120), Display(Name = "Full name")]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(180)]
    public string Email { get; set; } = "";

    [ContactNumber, StringLength(30)]
    public string? Phone { get; set; }

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = "";

    [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match."), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";

    [Display(Name = "I also want to sell on LuxeThread (register as a vendor)")]
    public bool RegisterAsVendor { get; set; }

    [StringLength(100), Display(Name = "Brand / shop name")]
    public string? BrandName { get; set; }

    [StringLength(150), Display(Name = "Registered Business Name (as per SSM)")]
    public string? BusinessRegistrationName { get; set; }

    [StringLength(50), Display(Name = "SSM Registration Number (e.g. 202301012345 / 1234567-X)")]
    public string? SsmNumber { get; set; }

    [Display(Name = "SSM Business Registration Document (PDF, JPG, PNG - max 10MB)")]
    public IFormFile? SsmDocument { get; set; }

    [Display(Name = "I agree to the Vendor Terms & Conditions and 10% Commission Policy")]
    public bool AgreeToVendorTerms { get; set; }
}

public class LoginViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class ForgotPasswordViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";
}

public class ResetPasswordViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Token { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "New password")]
    public string Password { get; set; } = "";

    [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match."), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";
}

public class ProfileViewModel
{
    public string? Email { get; set; }

    [Required, StringLength(120), Display(Name = "Full name")]
    public string FullName { get; set; } = "";

    [ContactNumber, StringLength(30)]
    public string? Phone { get; set; }

    [StringLength(500), ShippingAddress]
    public string? Address { get; set; }

    public string? CurrentAvatar { get; set; }
    public IFormFile? AvatarFile { get; set; }
    public bool RemoveAvatar { get; set; }
}

public class BecomeVendorViewModel
{
    [Required, StringLength(100), Display(Name = "Brand / shop name")]
    public string BrandName { get; set; } = "";

    [Required(ErrorMessage = "Registered business name is required."), StringLength(150), Display(Name = "Registered Business Name (as per SSM)")]
    public string BusinessRegistrationName { get; set; } = "";

    [Required(ErrorMessage = "SSM registration number is required."), StringLength(50), Display(Name = "SSM Registration Number (e.g. 202301012345 / 1234567-X)")]
    public string SsmNumber { get; set; } = "";

    [StringLength(2000)]
    public string? Description { get; set; }

    [EmailAddress, StringLength(180), Display(Name = "Contact email (optional)")]
    public string? ContactEmail { get; set; }

    [Required(ErrorMessage = "Please upload your SSM business registration document.")]
    [Display(Name = "SSM Business Registration Document (PDF, JPG, PNG - max 10MB)")]
    public IFormFile SsmDocument { get; set; } = null!;

    [Range(typeof(bool), "true", "true", ErrorMessage = "You must agree to the Vendor Terms & Conditions and Commission Agreement.")]
    [Display(Name = "I agree to the Vendor Terms & Conditions and 10% Commission Policy")]
    public bool AgreeToVendorTerms { get; set; }
}

public class AdminUserRowViewModel
{
    public int Id { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public bool IsActive { get; set; }
    public bool IsAdmin { get; set; }
    public string? BrandName { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AdminUserListViewModel
{
    public List<AdminUserRowViewModel> Users { get; set; } = new();
    public string? Search { get; set; }
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int TotalUsers { get; set; }
}

public class ChangePasswordViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match."), Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}

public class ConfirmChangePasswordViewModel
{
    [Required(ErrorMessage = "Verification code is required."), StringLength(6, MinimumLength = 6, ErrorMessage = "Verification code must be exactly 6 digits.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Verification code must be 6 numeric digits.")]
    [Display(Name = "6-Digit Email Verification Code")]
    public string Code { get; set; } = "";
}

public class ResendEmailConfirmationViewModel
{
    [Required, EmailAddress]
    [Display(Name = "Account Email Address")]
    public string Email { get; set; } = "";
}

// ───── Two-Factor Authentication (MFA) ─────
public class ManageMfaViewModel
{
    public bool IsMfaEnabled { get; set; }
    public string Email { get; set; } = "";
    public int ActiveRecoveryCodesCount { get; set; }
}

public class EnableMfaViewModel
{
    [Required, StringLength(6, MinimumLength = 6, ErrorMessage = "Verification code must be exactly 6 digits.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Verification code must be 6 numeric digits.")]
    [Display(Name = "6-Digit Verification Code")]
    public string Code { get; set; } = "";
}

public class DisableMfaViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string Password { get; set; } = "";
}

public class ShowRecoveryCodesViewModel
{
    public List<string> RecoveryCodes { get; set; } = new();
}

public class LoginWith2faViewModel
{
    [Required, StringLength(6, MinimumLength = 6, ErrorMessage = "Verification code must be 6 digits.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Verification code must be 6 numeric digits.")]
    [Display(Name = "6-Digit Verification Code")]
    public string Code { get; set; } = "";

    [Display(Name = "Remember this device")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class LoginWithRecoveryCodeViewModel
{
    [Required, Display(Name = "Backup Recovery Code")]
    public string RecoveryCode { get; set; } = "";

    [Display(Name = "Remember this device")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}
