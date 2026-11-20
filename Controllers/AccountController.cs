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

    public AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        IVendorOnboardingService vendors, IAppEmailSender email, IActivityLogger log, IImageStorage images)
    {
        _images = images;
        _users = users;
        _signIn = signIn;
        _vendors = vendors;
        _email = email;
        _log = log;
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
                if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                    return Redirect(model.ReturnUrl);
                return RedirectToAction("Index", "Home");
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
        await _signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied() => View();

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
