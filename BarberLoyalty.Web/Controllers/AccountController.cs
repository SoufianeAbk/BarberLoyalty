using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// Registering and signing in with a code sent by email, and deleting your own account.
// These pages are never cached.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public class AccountController(
    SignInService signIn,
    CodeRequestLimiter codeRequests,
    SignInManager<ApplicationUser> signInManager,
    CustomerService customers,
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

        if (ModelState.IsValid && !MayAskForACode())
        {
            ModelState.AddModelError(nameof(model.Email), L["TooManyCodesNetwork"]);
        }

        if (ModelState.IsValid)
        {
            switch (await signIn.RegisterAsync(name, email))
            {
                case CodeRequestResult.TooMany:
                    ModelState.AddModelError(nameof(model.Email), L["TooManyCodes"]);
                    break;
                case CodeRequestResult.NotSent:
                    ModelState.AddModelError(nameof(model.Email), L["CodeNotSent"]);
                    break;
            }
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

        if (!MayAskForACode())
        {
            ModelState.AddModelError(nameof(model.Email), L["TooManyCodesNetwork"]);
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

    // Deleting your own account, step 1: a page that says what goes. The owner has no card, and
    // their account is not one a customer page can delete, so they are sent to the start page.
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        if (User.IsInRole(AdminAccount.Role))
        {
            return RedirectToAction("Index", "Home");
        }

        var customer = User.FindFirstValue(ClaimTypes.NameIdentifier) is { } id
            ? await customers.FindAsync(id, cancellationToken)
            : null;

        // The account is already gone, for example because the shop deleted it: the start page
        // signs this phone out.
        return customer is null ? RedirectToAction("Index", "Home") : View(customer);
    }

    // Step 2: delete it. The account is the one that is signed in, never one the request names,
    // so nobody can delete the account of someone else. The visits and manual changes go with it.
    [Authorize]
    [HttpPost]
    [ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed()
    {
        if (User.IsInRole(AdminAccount.Role))
        {
            return RedirectToAction("Index", "Home");
        }

        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is { } id)
        {
            // False when the account was already gone: the result for the customer is the same.
            await customers.DeleteAsync(id);
        }

        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Deleted));
    }

    // Step 3: the account is gone, so this page is open to everyone.
    [HttpGet]
    public IActionResult Deleted() =>
        User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Home") : View();

    // Counts this request for a code against the internet connection it comes from.
    private bool MayAskForACode() => codeRequests.TryUse(HttpContext.Connection.RemoteIpAddress);
}
