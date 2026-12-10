using System.Globalization;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Controllers;

// A barbershop that asks to join the platform. Whoever owns it signs in with their own account and
// fills in the shop, and it becomes a shop once the platform admin approves it. Always about the
// account that is signed in. Personal, so never cached.
[Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ShopRequestController(
    ShopRequestService requests,
    ShopAccess shops,
    PlatformAdminAccount platformAdmin,
    IOptions<PlatformOptions> platform,
    UserManager<ApplicationUser> users,
    IShopRequestMailer mailer,
    IStringLocalizer<SharedResource> L) : Controller
{
    // The form, with what was sent already while that waits for approval.
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (await FindApplicantAsync() is not { } account)
        {
            return RedirectToAction("Index", "Home");
        }

        var request = await requests.FindOfAsync(account.Id, cancellationToken);
        return View(new ShopRequestViewModel
        {
            Name = request?.Name,
            Address = request?.Address,
            Phone = request?.Phone,
            Email = account.Email ?? "",
            Waiting = request is not null,
        });
    }

    // Sends the request, or changes the one that waits.
    [HttpPost]
    public async Task<IActionResult> Index(ShopRequestViewModel form)
    {
        if (await FindApplicantAsync() is not { } account)
        {
            return RedirectToAction("Index", "Home");
        }

        var shop = new ShopDetails(
            CustomerName.Clean(form.Name), CustomerName.Clean(form.Address), CustomerName.Clean(form.Phone));

        if (shop.Name.Length == 0 || shop.Name == Shop.PlaceholderName)
        {
            ModelState.AddModelError(nameof(form.Name), L["ShopNameRequired"]);
        }
        else if (shop.Name.Length > Shop.MaxNameLength)
        {
            ModelState.AddModelError(nameof(form.Name), L["ShopNameTooLong", Shop.MaxNameLength]);
        }

        if (shop.Address.Length == 0)
        {
            ModelState.AddModelError(nameof(form.Address), L["ShopAddressRequired"]);
        }
        else if (shop.Address.Length > Shop.MaxAddressLength)
        {
            ModelState.AddModelError(nameof(form.Address), L["ShopAddressTooLong", Shop.MaxAddressLength]);
        }

        if (!PhoneNumber.IsValid(shop.Phone))
        {
            ModelState.AddModelError(nameof(form.Phone), L["PhoneInvalid"]);
        }

        if (!ModelState.IsValid)
        {
            form.Email = account.Email ?? "";
            form.Waiting = await requests.FindOfAsync(account.Id) is not null;
            return View(form);
        }

        var isNew = await requests.SendAsync(account.Id, shop, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        // One email for each new request. Changing it sends none.
        if (isNew && platformAdmin.Email is { } adminEmail)
        {
            await mailer.ReceivedAsync(adminEmail, platform.Value.Language);
        }

        TempData["Message"] = L[isNew ? "ShopRequestSent" : "ShopRequestSaved"].Value;
        return RedirectToAction(nameof(Index));
    }

    // The account that is signed in, if it can ask. Null when it is gone, or runs a shop or the
    // platform already: the start page knows where each of those goes.
    private async Task<ApplicationUser?> FindApplicantAsync() =>
        await users.GetUserAsync(User) is { } account
        && !platformAdmin.Matches(account.Email)
        && !await shops.RunsAShopAsync(account.Email)
            ? account
            : null;
}
