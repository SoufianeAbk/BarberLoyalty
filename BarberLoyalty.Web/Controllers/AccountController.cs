using System.ComponentModel.DataAnnotations;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// Registering and signing in with a code sent by email. These pages are never cached.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public class AccountController(
    SignInService signIn,
    SignInManager<ApplicationUser> signInManager,
    AdminAccount admin,
    IStringLocalizer<SharedResource> L) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpGet]
    public IActionResult Register(string? returnUrl = null) =>
        User.Identity?.IsAuthenticated == true
            ? RedirectToAction("Index", "Home")
            : View(new RegisterViewModel { ReturnUrl = returnUrl });

    // Step 1 of registering: name and email address. Nothing is stored until the code is right.
    [HttpPost]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        var name = CustomerName.Clean(model.Name);
        var email = model.Email?.Trim() ?? "";

        if (name.Length == 0)
        {
            ModelState.AddModelError(nameof(model.Name), L["NameRequired"]);
        }
        else if (name.Length > CustomerName.MaxLength)
        {
            ModelState.AddModelError(nameof(model.Name), L["NameTooLong", CustomerName.MaxLength]);
        }

        if (email.Length > 256 || !new EmailAddressAttribute().IsValid(email))
        {
            ModelState.AddModelError(nameof(model.Email), L["EmailInvalid"]);
        }

        if (ModelState.IsValid && !await signIn.RegisterAsync(name, email))
        {
            ModelState.AddModelError(nameof(model.Email), L["TooManyCodes"]);
        }

        return ModelState.IsValid
            ? View("Code", new CodeViewModel { Email = email, Name = name, ReturnUrl = model.ReturnUrl })
            : View(model);
    }

    // Step 1: send a code. The next page is the same whether the address is known or not.
    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        var email = model.Email?.Trim() ?? "";
        if (email.Length > 256 || !new EmailAddressAttribute().IsValid(email))
        {
            ModelState.AddModelError(nameof(model.Email), L["EmailInvalid"]);
            return View(model);
        }

        await signIn.RequestCodeAsync(email);
        return View("Code", new CodeViewModel { Email = email, ReturnUrl = model.ReturnUrl });
    }

    // Step 2: the code from the email.
    [HttpPost]
    public async Task<IActionResult> Code(CodeViewModel model)
    {
        var user = await signIn.VerifyAsync(model.Email ?? "", model.Code ?? "");
        if (user is null)
        {
            ModelState.AddModelError(nameof(model.Code), L["CodeNotValid"]);
            return View(model);
        }

        // A lasting cookie, so that people stay signed in after closing the app.
        await signInManager.SignInAsync(user, isPersistent: true);

        if (Url.IsLocalUrl(model.ReturnUrl))
        {
            return LocalRedirect(model.ReturnUrl);
        }

        return admin.Matches(user.Email)
            ? RedirectToAction("Index", "Visits", new { area = "Admin" })
            : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    public IActionResult AccessDenied() => View();
}
