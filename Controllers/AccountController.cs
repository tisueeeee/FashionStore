using FashionStore.Models.Entities;
using FashionStore.Models.Enums;
using FashionStore.Models.ViewModels;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FashionStore.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IVendorOnboardingService _vendors;
    private readonly IAppEmailSender _email;
    private readonly IActivityLogger _log;
    private readonly IImageStorage _images;
    private readonly ISecurityTokenService _securityTokens;

    public AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        IVendorOnboardingService vendors, IAppEmailSender email, IActivityLogger log, IImageStorage images,
        ISecurityTokenService securityTokens)
    {
        _images = images;
        _users = users;
        _signIn = signIn;
        _vendors = vendors;
        _email = email;
        _log = log;
        _securityTokens = securityTokens;
    }

    // ───── Register ─────
    [HttpGet]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (model.RegisterAsVendor)
        {
            if (string.IsNullOrWhiteSpace(model.BrandName))
                ModelState.AddModelError(nameof(model.BrandName), "Brand name is required to register as a vendor.");
            else if (await _vendors.IsBrandNameTakenAsync(model.BrandName))
                ModelState.AddModelError(nameof(model.BrandName), "That brand name is already taken.");
        }
        if (!ModelState.IsValid) return View(model);

        var user = new ApplicationUser
        {
            UserName = model.Email.Trim(),
            Email = model.Email.Trim(),
            FullName = model.FullName.Trim(),
            PhoneNumber = model.Phone
        };

        var result = await _users.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        // Every account is a buyer. Admin can never be chosen here.
        await _users.AddToRoleAsync(user, Roles.Buyer);
        await _log.LogAsync(user.Id, "UserRegistered", nameof(ApplicationUser), user.Id, user.Email);

        if (model.RegisterAsVendor)
        {
            var (ok, error) = await _vendors.BecomeVendorAsync(user, model.BrandName!, null, null);
            if (!ok)
                TempData["Error"] = $"Your account was created, but the shop could not be set up: {error} You can try again from \"Become a vendor\".";
        }

        await _signIn.SignInAsync(user, isPersistent: false);
        TempData["Success"] = "Welcome to LuxeThread!";
        return RedirectToAction("Index", "Home");
    }

    // ───── Login / Logout ─────
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email.Trim());
        if (user != null)
        {
            if (!user.IsActive)
            {
                ModelState.AddModelError("", "This account has been disabled. Please contact support.");
                return View(model);
            }

            var result = await _signIn.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
            if (result.Succeeded)
            {
                // Mitigate session fixation: destroy unauthenticated pre-login session state
                HttpContext.Session.Clear();

                if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                    return Redirect(model.ReturnUrl);
                return RedirectToAction("Index", "Home");
            }
            if (result.RequiresTwoFactor)
            {
                var twoFactorUser = await _signIn.GetTwoFactorAuthenticationUserAsync();
                if (twoFactorUser == null)
                {
                    ModelState.AddModelError("", "Unable to load two-factor authentication user.");
                    return View(model);
                }

                var (otp, _) = await _securityTokens.GenerateTokenAsync(
                    twoFactorUser.Id,
                    SecurityTokenType.MfaEmailOtp,
                    "LoginMfa",
                    TimeSpan.FromMinutes(10),
                    digitLength: 6,
                    ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
                    userAgent: Request.Headers.UserAgent.ToString());

                await _email.SendAsync(twoFactorUser.Email!, "Your LuxeThread 2FA Login Code",
                    $"<p>Hi {System.Net.WebUtility.HtmlEncode(twoFactorUser.FullName)},</p>" +
                    $"<p>Your two-factor verification code is: <strong style='font-size:1.4em;letter-spacing:2px;'>{otp}</strong></p>" +
                    $"<p>This code expires in 10 minutes. If you did not attempt to sign in, someone else may know your password.</p>");

                return RedirectToAction(nameof(LoginWith2fa), new { returnUrl = model.ReturnUrl, rememberMe = model.RememberMe });
            }
            if (result.IsLockedOut)
            {
                ModelState.AddModelError("", "Too many failed attempts. Please try again in a few minutes.");
                return View(model);
            }
        }

        // Same message whether the email exists or not (no account enumeration).
        ModelState.AddModelError("", "Invalid email or password.");
        return View(model);
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Logout()
    {
        HttpContext.Session.Clear();
        await _signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied() => View();

    // ───── Two-Factor Authentication Login ─────
    [HttpGet]
    public async Task<IActionResult> LoginWith2fa(string? returnUrl = null, bool rememberMe = false)
    {
        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToAction(nameof(Login));

        return View(new LoginWith2faViewModel { ReturnUrl = returnUrl, RememberMe = rememberMe });
    }

    [HttpPost]
    public async Task<IActionResult> LoginWith2fa(LoginWith2faViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToAction(nameof(Login));

        var (ok, error) = await _securityTokens.ValidateAndConsumeTokenAsync(
            user.Id, SecurityTokenType.MfaEmailOtp, model.Code, "LoginMfa");

        if (!ok)
        {
            ModelState.AddModelError(nameof(model.Code), error ?? "Invalid verification code.");
            return View(model);
        }

        await _signIn.SignInAsync(user, isPersistent: model.RememberMe);
        HttpContext.Session.Clear();

        await _log.LogAsync(user.Id, "MfaLoginSuccess", nameof(ApplicationUser), user.Id, "Email OTP");

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public async Task<IActionResult> Resend2faCode(string? returnUrl, bool rememberMe)
    {
        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToAction(nameof(Login));

        var (otp, _) = await _securityTokens.GenerateTokenAsync(
            user.Id,
            SecurityTokenType.MfaEmailOtp,
            "LoginMfa",
            TimeSpan.FromMinutes(10),
            digitLength: 6,
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: Request.Headers.UserAgent.ToString());

        await _email.SendAsync(user.Email!, "Your LuxeThread 2FA Login Code",
            $"<p>Hi {System.Net.WebUtility.HtmlEncode(twoFactorUserFullName(user))},</p>" +
            $"<p>Your two-factor verification code is: <strong style='font-size:1.4em;letter-spacing:2px;'>{otp}</strong></p>" +
            $"<p>This code expires in 10 minutes.</p>");

        TempData["Success"] = "A new verification code has been sent to your email.";
        return RedirectToAction(nameof(LoginWith2fa), new { returnUrl, rememberMe });
    }

    [HttpGet]
    public async Task<IActionResult> LoginWithRecoveryCode(string? returnUrl = null, bool rememberMe = false)
    {
        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToAction(nameof(Login));

        return View(new LoginWithRecoveryCodeViewModel { ReturnUrl = returnUrl, RememberMe = rememberMe });
    }

    [HttpPost]
    public async Task<IActionResult> LoginWithRecoveryCode(LoginWithRecoveryCodeViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null) return RedirectToAction(nameof(Login));

        var (ok, error) = await _securityTokens.ValidateAndConsumeTokenAsync(
            user.Id, SecurityTokenType.MfaRecoveryCode, model.RecoveryCode, "RecoveryCode");

        if (!ok)
        {
            ModelState.AddModelError(nameof(model.RecoveryCode), error ?? "Invalid recovery code.");
            return View(model);
        }

        await _signIn.SignInAsync(user, isPersistent: model.RememberMe);
        HttpContext.Session.Clear();

        await _log.LogAsync(user.Id, "MfaRecoveryCodeLogin", nameof(ApplicationUser), user.Id);
        TempData["Success"] = "Welcome back! You signed in using a single-use backup recovery code.";

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    // ───── Manage 2FA ─────
    [HttpGet, Authorize]
    public async Task<IActionResult> ManageMfa()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var recoveryCount = await _securityTokens.CountActiveRecoveryCodesAsync(user.Id);
        return View(new ManageMfaViewModel
        {
            IsMfaEnabled = user.TwoFactorEnabled,
            Email = user.Email ?? "",
            ActiveRecoveryCodesCount = recoveryCount
        });
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> EnableMfa()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        if (user.TwoFactorEnabled) return RedirectToAction(nameof(ManageMfa));

        // Generate and email initial 6-digit confirmation code
        var (code, _) = await _securityTokens.GenerateTokenAsync(
            user.Id,
            SecurityTokenType.MfaEmailOtp,
            "EnableMfa",
            TimeSpan.FromMinutes(10),
            digitLength: 6,
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: Request.Headers.UserAgent.ToString());

        await _email.SendAsync(user.Email!, "Verify your email to enable LuxeThread 2FA",
            $"<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
            $"<p>To enable two-factor authentication on your account, enter the following code:</p>" +
            $"<p><strong style='font-size:1.4em;letter-spacing:2px;'>{code}</strong></p>" +
            $"<p>This code expires in 10 minutes.</p>");

        return View(new EnableMfaViewModel());
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> EnableMfa(EnableMfaViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        if (user.TwoFactorEnabled) return RedirectToAction(nameof(ManageMfa));

        if (!ModelState.IsValid) return View(model);

        var (ok, error) = await _securityTokens.ValidateAndConsumeTokenAsync(
            user.Id, SecurityTokenType.MfaEmailOtp, model.Code, "EnableMfa");

        if (!ok)
        {
            ModelState.AddModelError(nameof(model.Code), error ?? "Invalid confirmation code.");
            return View(model);
        }

        user.TwoFactorEnabled = true;
        user.UpdatedAt = DateTime.UtcNow;
        var updateResult = await _users.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            foreach (var e in updateResult.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        // Generate 5 backup recovery codes
        var codes = await _securityTokens.GenerateRecoveryCodesAsync(user.Id, 5);
        await _log.LogAsync(user.Id, "MfaEnabled", nameof(ApplicationUser), user.Id);

        TempData["RecoveryCodes"] = string.Join(";", codes);
        TempData["Success"] = "Two-factor authentication is now enabled!";
        return RedirectToAction(nameof(ShowRecoveryCodes));
    }

    [HttpGet, Authorize]
    public IActionResult ShowRecoveryCodes()
    {
        var raw = TempData["RecoveryCodes"] as string;
        if (string.IsNullOrEmpty(raw))
            return RedirectToAction(nameof(ManageMfa));

        var codes = raw.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
        return View(new ShowRecoveryCodesViewModel { RecoveryCodes = codes });
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> DisableMfa()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToAction(nameof(ManageMfa));

        return View(new DisableMfaViewModel());
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> DisableMfa(DisableMfaViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToAction(nameof(ManageMfa));

        var validPassword = await _users.CheckPasswordAsync(user, model.Password);
        if (!validPassword)
        {
            ModelState.AddModelError(nameof(model.Password), "Incorrect password.");
            return View(model);
        }

        user.TwoFactorEnabled = false;
        user.UpdatedAt = DateTime.UtcNow;
        await _users.UpdateAsync(user);

        // Revoke all remaining recovery codes and active OTPs
        await _securityTokens.RevokeUserTokensAsync(user.Id, SecurityTokenType.MfaRecoveryCode);
        await _securityTokens.RevokeUserTokensAsync(user.Id, SecurityTokenType.MfaEmailOtp);

        await _log.LogAsync(user.Id, "MfaDisabled", nameof(ApplicationUser), user.Id);
        TempData["Success"] = "Two-factor authentication has been disabled.";
        return RedirectToAction(nameof(ManageMfa));
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> RegenerateRecoveryCodes()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        if (!user.TwoFactorEnabled) return RedirectToAction(nameof(ManageMfa));

        var codes = await _securityTokens.GenerateRecoveryCodesAsync(user.Id, 5);
        await _log.LogAsync(user.Id, "MfaRecoveryCodesRegenerated", nameof(ApplicationUser), user.Id);

        TempData["RecoveryCodes"] = string.Join(";", codes);
        TempData["Success"] = "New backup recovery codes have been generated. Previous codes are now invalid.";
        return RedirectToAction(nameof(ShowRecoveryCodes));
    }

    private static string twoFactorUserFullName(ApplicationUser u) =>
        string.IsNullOrWhiteSpace(u.FullName) ? "there" : u.FullName;

    // ───── Forgot / reset password ─────
    [HttpGet]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email.Trim());
        if (user != null && user.IsActive)
        {
            var token = await _users.GeneratePasswordResetTokenAsync(user);
            var link = Url.Action("ResetPassword", "Account", new { email = user.Email, token }, Request.Scheme);
            await _email.SendAsync(user.Email!, "Reset your LuxeThread password",
                $"<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
                $"<p>Click the link below to choose a new password. If you did not ask for this, ignore this email.</p>" +
                $"<p><a href=\"{link}\">Reset password</a></p>");
        }

        // Always the same answer, so nobody can probe which emails are registered.
        return RedirectToAction(nameof(ForgotPasswordConfirmation));
    }

    [HttpGet]
    public IActionResult ForgotPasswordConfirmation() => View();

    [HttpGet]
    public IActionResult ResetPassword(string? email, string? token)
    {
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(token)) return BadRequest("Invalid reset link.");
        return View(new ResetPasswordViewModel { Email = email, Token = token });
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email);
        if (user == null) return RedirectToAction(nameof(ResetPasswordConfirmation));

        var result = await _users.ResetPasswordAsync(user, model.Token, model.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        await _log.LogAsync(user.Id, "PasswordReset", nameof(ApplicationUser), user.Id);
        return RedirectToAction(nameof(ResetPasswordConfirmation));
    }

    [HttpGet]
    public IActionResult ResetPasswordConfirmation() => View();

    // ───── Profile ─────
    [HttpGet, Authorize]
    public async Task<IActionResult> Profile()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        return View(new ProfileViewModel
        {
            Email = user.Email,
            FullName = user.FullName,
            Phone = user.PhoneNumber,
            Address = user.Address,
            CurrentAvatar = user.AvatarPath
        });
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Profile(ProfileViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        model.Email = user.Email;
        model.CurrentAvatar = user.AvatarPath;
        if (!ModelState.IsValid) return View(model);

        string? newAvatar = null;
        if (model.AvatarFile is { Length: > 0 })
        {
            var (path, error) = await _images.SaveAsync(model.AvatarFile, "avatars");
            if (error != null)
            {
                ModelState.AddModelError(nameof(model.AvatarFile), error);
                return View(model);
            }
            newAvatar = path;
        }

        var oldAvatar = user.AvatarPath;
        user.FullName = model.FullName.Trim();
        user.PhoneNumber = model.Phone;
        user.Address = model.Address;
        if (newAvatar != null) user.AvatarPath = newAvatar;
        else if (model.RemoveAvatar) user.AvatarPath = null;
        user.UpdatedAt = DateTime.UtcNow;

        var result = await _users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            _images.Delete(newAvatar);
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        if (user.AvatarPath != oldAvatar) _images.Delete(oldAvatar);
        await _signIn.RefreshSignInAsync(user); // refresh name/avatar shown in the navbar

        TempData["Success"] = "Profile updated.";
        return RedirectToAction(nameof(Profile));
    }

    // ───── Change password ─────
    [HttpGet, Authorize]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost, Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var result = await _users.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        await _signIn.RefreshSignInAsync(user); // keeps this browser logged in, other sessions are signed out
        await _log.LogAsync(user.Id, "PasswordChanged", nameof(ApplicationUser), user.Id);
        TempData["Success"] = "Your password was changed.";
        return RedirectToAction(nameof(Profile));
    }

    // ───── Become a vendor (existing buyer opens a shop) ─────
    [HttpGet, Authorize]
    public IActionResult BecomeVendor()
    {
        if (User.IsInRole(Roles.Vendor)) return RedirectToAction("Index", "Home");
        return View(new BecomeVendorViewModel());
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> BecomeVendor(BecomeVendorViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var (ok, error) = await _vendors.BecomeVendorAsync(user, model.BrandName, model.Description, model.ContactEmail);
        if (!ok)
        {
            ModelState.AddModelError("", error ?? "Could not create the shop.");
            return View(model);
        }

        await _signIn.RefreshSignInAsync(user); // put the new Vendor role into the login cookie
        TempData["Success"] = $"Your shop \"{model.BrandName.Trim()}\" is ready. The vendor dashboard arrives in the next step.";
        return RedirectToAction("Index", "Home");
    }
}
