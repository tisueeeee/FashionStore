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

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IVendorOnboardingService _vendors;
    private readonly IAppEmailSender _email;
    private readonly IActivityLogger _log;
    private readonly IImageStorage _images;
    private readonly ISecurityTokenService _securityTokens;
    private readonly ITurnstileService _turnstile;
    private readonly IDocumentStorage _documents;
    private readonly AppDbContext _db;

    public AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        IVendorOnboardingService vendors, IAppEmailSender email, IActivityLogger log, IImageStorage images,
        ISecurityTokenService securityTokens, ITurnstileService turnstile,
        IDocumentStorage documents, AppDbContext db)
    {
        _images = images;
        _users = users;
        _signIn = signIn;
        _vendors = vendors;
        _email = email;
        _log = log;
        _securityTokens = securityTokens;
        _turnstile = turnstile;
        _documents = documents;
        _db = db;
    }

    // ───── Register ─────
    [HttpGet]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        var turnstileToken = Request.Form["cf-turnstile-response"].FirstOrDefault();
        if (!await _turnstile.VerifyTokenAsync(turnstileToken, HttpContext.Connection.RemoteIpAddress?.ToString()))
        {
            ModelState.AddModelError("", "Bot verification failed. Please complete the security check and try again.");
            return View(model);
        }

        string? ssmDocPath = null;
        if (model.RegisterAsVendor)
        {
            if (string.IsNullOrWhiteSpace(model.BrandName))
                ModelState.AddModelError(nameof(model.BrandName), "Brand name is required to register as a vendor.");
            else if (await _vendors.IsBrandNameTakenAsync(model.BrandName))
                ModelState.AddModelError(nameof(model.BrandName), "That brand name is already taken.");

            if (string.IsNullOrWhiteSpace(model.BusinessRegistrationName))
                ModelState.AddModelError(nameof(model.BusinessRegistrationName), "Registered business / company name is required.");

            if (string.IsNullOrWhiteSpace(model.SsmNumber))
                ModelState.AddModelError(nameof(model.SsmNumber), "SSM registration number is required.");

            if (!model.AgreeToVendorTerms)
                ModelState.AddModelError(nameof(model.AgreeToVendorTerms), "You must agree to the Vendor Terms & Conditions to register as a vendor.");

            if (model.SsmDocument == null || model.SsmDocument.Length == 0)
            {
                ModelState.AddModelError(nameof(model.SsmDocument), "Please upload your SSM Certificate or Business Registration document (PDF, JPG, PNG up to 10MB).");
            }
            else
            {
                var (docPath, docError) = await _documents.SaveSsmDocumentAsync(model.SsmDocument);
                if (!string.IsNullOrEmpty(docError))
                    ModelState.AddModelError(nameof(model.SsmDocument), docError);
                else
                    ssmDocPath = docPath;
            }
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
            var (ok, error) = await _vendors.BecomeVendorAsync(
                user,
                model.BrandName!,
                model.BusinessRegistrationName,
                model.SsmNumber,
                ssmDocPath,
                null,
                null);

            if (!ok)
                TempData["Error"] = $"Your account was created, but the shop registration could not be submitted: {error} You can re-apply from \"Become a vendor\".";
            else
                TempData["Success"] = "Your vendor registration has been submitted and is pending admin approval.";
        }

        // Send Email Confirmation Token
        var token = await _users.GenerateEmailConfirmationTokenAsync(user);
        var confirmUrl = Url.Action(nameof(ConfirmEmail), "Account", new { userId = user.Id, token }, Request.Scheme);
        await _email.SendAsync(user.Email!, "Confirm your LuxeThread account",
            $"<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
            $"<p>Thank you for joining LuxeThread! Please confirm your email address to activate your account by clicking the link below:</p>" +
            $"<p style='margin:1.5rem 0;'><a href=\"{confirmUrl}\" style='display:inline-block;padding:12px 24px;background:#c5a880;color:#111;text-decoration:none;border-radius:6px;font-weight:bold;'>Confirm My Email</a></p>" +
            $"<p>If the button doesn't work, copy and paste this link into your browser:<br/><a href=\"{confirmUrl}\">{confirmUrl}</a></p>" +
            $"<p>If you did not register for an account, please ignore this email.</p>");

        return RedirectToAction(nameof(RegisterConfirmation), new { email = user.Email });
    }

    // ───── Email Confirmation ─────
    [HttpGet]
    public IActionResult RegisterConfirmation(string? email)
    {
        ViewBag.Email = email ?? "";
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> ConfirmEmail(int? userId, string? token)
    {
        if (userId == null || string.IsNullOrWhiteSpace(token))
            return View(false);

        var user = await _users.FindByIdAsync(userId.Value.ToString());
        if (user == null) return View(false);

        if (user.EmailConfirmed)
        {
            ViewBag.AlreadyConfirmed = true;
            return View(true);
        }

        var result = await _users.ConfirmEmailAsync(user, token);
        if (result.Succeeded)
        {
            await _log.LogAsync(user.Id, "EmailConfirmed", nameof(ApplicationUser), user.Id);
            return View(true);
        }

        return View(false);
    }

    [HttpGet]
    public IActionResult ResendEmailConfirmation(string? email = null) =>
        View(new ResendEmailConfirmationViewModel { Email = email ?? "" });

    [HttpPost]
    public async Task<IActionResult> ResendEmailConfirmation(ResendEmailConfirmationViewModel model)
    {
        var turnstileToken = Request.Form["cf-turnstile-response"].FirstOrDefault();
        if (!await _turnstile.VerifyTokenAsync(turnstileToken, HttpContext.Connection.RemoteIpAddress?.ToString()))
        {
            ModelState.AddModelError("", "Bot verification failed. Please complete the security check and try again.");
            return View(model);
        }

        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email.Trim());
        if (user != null && !user.EmailConfirmed)
        {
            var token = await _users.GenerateEmailConfirmationTokenAsync(user);
            var confirmUrl = Url.Action(nameof(ConfirmEmail), "Account", new { userId = user.Id, token }, Request.Scheme);
            await _email.SendAsync(user.Email!, "Confirm your LuxeThread account",
                $"<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
                $"<p>Here is your confirmation link to activate your LuxeThread account:</p>" +
                $"<p style='margin:1.5rem 0;'><a href=\"{confirmUrl}\" style='display:inline-block;padding:12px 24px;background:#c5a880;color:#111;text-decoration:none;border-radius:6px;font-weight:bold;'>Confirm My Email</a></p>" +
                $"<p>If the button doesn't work, copy and paste this link into your browser:<br/><a href=\"{confirmUrl}\">{confirmUrl}</a></p>");
        }

        TempData["Success"] = "If an unconfirmed account exists with that email address, a new confirmation link was sent. Please check your inbox.";
        return RedirectToAction(nameof(Login));
    }

    // ───── Login / Logout ─────
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        var turnstileToken = Request.Form["cf-turnstile-response"].FirstOrDefault();
        if (!await _turnstile.VerifyTokenAsync(turnstileToken, HttpContext.Connection.RemoteIpAddress?.ToString()))
        {
            ModelState.AddModelError("", "Bot verification failed. Please complete the security check and try again.");
            return View(model);
        }

        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email.Trim());
        if (user != null)
        {
            if (!user.IsActive)
            {
                ModelState.AddModelError("", "This account has been disabled. Please contact support.");
                return View(model);
            }

            if (!user.EmailConfirmed)
            {
                ModelState.AddModelError("", "Your email address has not been confirmed yet. Please check your inbox for the confirmation email before logging in.");
                ViewBag.UnconfirmedEmail = user.Email;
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
        var turnstileToken = Request.Form["cf-turnstile-response"].FirstOrDefault();
        if (!await _turnstile.VerifyTokenAsync(turnstileToken, HttpContext.Connection.RemoteIpAddress?.ToString()))
        {
            ModelState.AddModelError("", "Bot verification failed. Please complete the security check and try again.");
            return View(model);
        }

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

    // ───── Change password (with email verification) ─────
    [HttpGet, Authorize]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost, Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var isCorrect = await _users.CheckPasswordAsync(user, model.CurrentPassword);
        if (!isCorrect)
        {
            ModelState.AddModelError(nameof(model.CurrentPassword), "Current password is incorrect.");
            return View(model);
        }

        // Generate 6-digit email verification code for authorizing password change
        var (otp, _) = await _securityTokens.GenerateTokenAsync(
            user.Id,
            SecurityTokenType.PasswordResetToken,
            "ChangePassword",
            TimeSpan.FromMinutes(10),
            digitLength: 6,
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: Request.Headers.UserAgent.ToString());

        HttpContext.Session.SetString("Pending_CurrentPassword", model.CurrentPassword);
        HttpContext.Session.SetString("Pending_NewPassword", model.NewPassword);

        await _email.SendAsync(user.Email!, "Authorize password change on LuxeThread",
            $"<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
            $"<p>A request was submitted to change your LuxeThread account password.</p>" +
            $"<p>Please enter the following 6-digit verification code to confirm this change:</p>" +
            $"<p><strong style='font-size:1.5em;letter-spacing:3px;'>{otp}</strong></p>" +
            $"<p>This code expires in 10 minutes. If you did not request this change, please ignore this email and check your account security.</p>");

        return RedirectToAction(nameof(ConfirmChangePassword));
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> ConfirmChangePassword()
    {
        var pending = HttpContext.Session.GetString("Pending_NewPassword");
        if (string.IsNullOrEmpty(pending))
        {
            TempData["Error"] = "Password change session expired. Please start over.";
            return RedirectToAction(nameof(ChangePassword));
        }

        var user = await _users.GetUserAsync(User);
        ViewBag.UserEmail = user?.Email ?? "";
        return View(new ConfirmChangePasswordViewModel());
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> ConfirmChangePassword(ConfirmChangePasswordViewModel model)
    {
        var currentPwd = HttpContext.Session.GetString("Pending_CurrentPassword");
        var newPwd = HttpContext.Session.GetString("Pending_NewPassword");
        if (string.IsNullOrEmpty(currentPwd) || string.IsNullOrEmpty(newPwd))
        {
            TempData["Error"] = "Password change session expired. Please start over.";
            return RedirectToAction(nameof(ChangePassword));
        }

        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();
        ViewBag.UserEmail = user.Email ?? "";

        if (!ModelState.IsValid) return View(model);

        var (ok, error) = await _securityTokens.ValidateAndConsumeTokenAsync(
            user.Id, SecurityTokenType.PasswordResetToken, model.Code, "ChangePassword");

        if (!ok)
        {
            ModelState.AddModelError(nameof(model.Code), error ?? "Invalid or expired verification code.");
            return View(model);
        }

        var result = await _users.ChangePasswordAsync(user, currentPwd, newPwd);
        HttpContext.Session.Remove("Pending_CurrentPassword");
        HttpContext.Session.Remove("Pending_NewPassword");

        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        await _signIn.RefreshSignInAsync(user);
        await _log.LogAsync(user.Id, "PasswordChanged", nameof(ApplicationUser), user.Id, "Verified with email code");

        await _email.SendAsync(user.Email!, "Your LuxeThread password was changed",
            $"<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
            $"<p>This is a confirmation that your LuxeThread account password was successfully updated on {DateTime.UtcNow:dd MMM yyyy HH:mm} UTC.</p>" +
            $"<p>If you did not perform this change, please contact support immediately.</p>");

        TempData["Success"] = "Your password has been changed successfully!";
        return RedirectToAction(nameof(Profile));
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> ResendChangePasswordCode()
    {
        var pending = HttpContext.Session.GetString("Pending_NewPassword");
        if (string.IsNullOrEmpty(pending))
        {
            TempData["Error"] = "Password change session expired. Please start over.";
            return RedirectToAction(nameof(ChangePassword));
        }

        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var (otp, _) = await _securityTokens.GenerateTokenAsync(
            user.Id,
            SecurityTokenType.PasswordResetToken,
            "ChangePassword",
            TimeSpan.FromMinutes(10),
            digitLength: 6,
            ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: Request.Headers.UserAgent.ToString());

        await _email.SendAsync(user.Email!, "Authorize password change on LuxeThread",
            $"<p>Hi {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
            $"<p>Here is your new 6-digit verification code to confirm your password change:</p>" +
            $"<p><strong style='font-size:1.5em;letter-spacing:3px;'>{otp}</strong></p>" +
            $"<p>This code expires in 10 minutes.</p>");

        TempData["Success"] = "A new verification code has been sent to your email.";
        return RedirectToAction(nameof(ConfirmChangePassword));
    }

    // ───── Become a vendor (existing buyer opens a shop) ─────
    [HttpGet, Authorize]
    public async Task<IActionResult> BecomeVendor()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var existingVendor = await _db.Vendors.FirstOrDefaultAsync(v => v.UserId == user.Id);
        if (existingVendor != null)
        {
            if (existingVendor.Status == VendorStatus.Pending)
                return View("~/Views/Shared/VendorPending.cshtml", existingVendor);
            if (existingVendor.Status == VendorStatus.Rejected)
                return View("~/Views/Shared/VendorRejected.cshtml", existingVendor);
            if (existingVendor.Status == VendorStatus.Active)
                return RedirectToAction("Index", "Vendor");
            if (existingVendor.Status == VendorStatus.Suspended)
                return View("~/Views/Shared/VendorSuspended.cshtml");
        }

        return View(new BecomeVendorViewModel
        {
            ContactEmail = user.Email
        });
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> BecomeVendor(BecomeVendorViewModel model)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Challenge();

        var existingVendor = await _db.Vendors.FirstOrDefaultAsync(v => v.UserId == user.Id);
        if (existingVendor != null)
        {
            if (existingVendor.Status == VendorStatus.Pending)
                return View("~/Views/Shared/VendorPending.cshtml", existingVendor);
            if (existingVendor.Status == VendorStatus.Rejected)
                return View("~/Views/Shared/VendorRejected.cshtml", existingVendor);
            if (existingVendor.Status == VendorStatus.Active)
                return RedirectToAction("Index", "Vendor");
        }

        if (!model.AgreeToVendorTerms)
            ModelState.AddModelError(nameof(model.AgreeToVendorTerms), "You must accept the Vendor Terms & Conditions to apply.");

        string? ssmDocPath = null;
        if (model.SsmDocument == null || model.SsmDocument.Length == 0)
        {
            ModelState.AddModelError(nameof(model.SsmDocument), "Please upload your SSM Certificate or Business Registration document (PDF, JPG, PNG up to 10MB).");
        }
        else
        {
            var (docPath, docError) = await _documents.SaveSsmDocumentAsync(model.SsmDocument);
            if (!string.IsNullOrEmpty(docError))
                ModelState.AddModelError(nameof(model.SsmDocument), docError);
            else
                ssmDocPath = docPath;
        }

        if (!ModelState.IsValid) return View(model);

        var (ok, error) = await _vendors.BecomeVendorAsync(
            user,
            model.BrandName,
            model.BusinessRegistrationName,
            model.SsmNumber,
            ssmDocPath,
            model.Description,
            model.ContactEmail);

        if (!ok)
        {
            ModelState.AddModelError("", error ?? "Could not submit vendor application.");
            return View(model);
        }

        TempData["Success"] = $"Your shop application for \"{model.BrandName.Trim()}\" has been submitted successfully and is pending admin review. You will receive an email once approved.";
        return RedirectToAction(nameof(BecomeVendor));
    }
}
