using System.ComponentModel.DataAnnotations;
using BarberLoyalty.Web.Areas.Admin.Models;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The shop itself: what it is called, where questions go, where it is, its phone number and its
// loyalty card. Always the shop of whoever is signed in: nothing in a request says which one.
public sealed class SettingsController(ShopSettingsService settings, IStringLocalizer<SharedResource> L) : AdminController
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var shop = await settings.GetAsync(cancellationToken);

        return View(new ShopSettingsForm
        {
            // Shop 1 may not have a name of its own yet: there is nothing to show then.
            Name = shop.Name == Shop.PlaceholderName ? "" : shop.Name,
            ContactEmail = shop.ContactEmail,
            Address = shop.Address,
            Phone = shop.Phone,
            PointsNeeded = shop.PointsNeeded,
            Reward = shop.Reward,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Index(ShopSettingsForm form)
    {
        var name = CustomerName.Clean(form.Name);
        var contact = form.ContactEmail?.Trim() ?? "";
        var address = CustomerName.Clean(form.Address);
        var phone = CustomerName.Clean(form.Phone);
        var reward = CustomerName.Clean(form.Reward);

        if (name.Length == 0 || name == Shop.PlaceholderName)
        {
            ModelState.AddModelError(nameof(form.Name), L["ShopNameRequired"]);
        }
        else if (name.Length > Shop.MaxNameLength)
        {
            ModelState.AddModelError(nameof(form.Name), L["ShopNameTooLong", Shop.MaxNameLength]);
        }

        // No contact address is fine.
        if (contact.Length > Shop.MaxContactEmailLength
            || (contact.Length > 0 && !new EmailAddressAttribute().IsValid(contact)))
        {
            ModelState.AddModelError(nameof(form.ContactEmail), L["EmailInvalid"]);
        }

        // No address or phone number is fine too.
        if (address.Length > Shop.MaxAddressLength)
        {
            ModelState.AddModelError(nameof(form.Address), L["ShopAddressTooLong", Shop.MaxAddressLength]);
        }

        if (phone.Length > 0 && !PhoneNumber.IsValid(phone))
        {
            ModelState.AddModelError(nameof(form.Phone), L["PhoneInvalid"]);
        }

        if (form.PointsNeeded is < Shop.MinPointsNeeded or > Shop.MaxPointsNeeded)
        {
            ModelState.AddModelError(
                nameof(form.PointsNeeded), L["PointsNeededWrong", Shop.MinPointsNeeded, Shop.MaxPointsNeeded]);
        }

        if (reward.Length > Shop.MaxRewardLength)
        {
            ModelState.AddModelError(nameof(form.Reward), L["RewardTooLong", Shop.MaxRewardLength]);
        }

        if (!ModelState.IsValid)
        {
            return View(form);
        }

        await settings.SaveAsync(new ShopSettings(
            name,
            contact.Length > 0 ? contact : null,
            form.PointsNeeded,
            reward.Length > 0 ? reward : null,
            address.Length > 0 ? address : null,
            phone.Length > 0 ? phone : null));
        TempData["Message"] = L["SettingsSaved"].Value;
        return RedirectToAction(nameof(Index));
    }
}
