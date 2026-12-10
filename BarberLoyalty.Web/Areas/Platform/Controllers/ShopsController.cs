using BarberLoyalty.Web.Areas.Platform.Models;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Areas.Platform.Controllers;

// The shops on the platform: the list with its totals, adding one, who runs each, switching one
// off and deleting it. Nothing here shows a customer. Barbershops that asked to join are listed
// here too, and answered in ShopRequestsController.
public sealed class ShopsController(
    PlatformShopService shops,
    ShopRequestService requests,
    IInvitationMailer mailer,
    IStringLocalizer<SharedResource> L) : PlatformController
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new ShopListViewModel(
            await shops.ListAsync(cancellationToken),
            new NewShopForm(),
            await requests.ListAsync(cancellationToken)));

    // A new shop, with an invitation for its barber.
    [HttpPost]
    public async Task<IActionResult> Create([Bind(Prefix = nameof(ShopListViewModel.New))] NewShopForm form)
    {
        var name = CustomerName.Clean(form.Name);
        var email = form.BarberEmail?.Trim() ?? "";

        if (name.Length == 0 || name == Shop.PlaceholderName)
        {
            ModelState.AddModelError("New.Name", L["ShopNameRequired"]);
        }
        else if (name.Length > Shop.MaxNameLength)
        {
            ModelState.AddModelError("New.Name", L["ShopNameTooLong", Shop.MaxNameLength]);
        }

        if (!EmailAddresses.IsValid(email))
        {
            ModelState.AddModelError("New.BarberEmail", L["EmailInvalid"]);
        }

        if (ModelState.IsValid)
        {
            var (result, id) = await shops.CreateAsync(name, email);
            if (result == InviteResult.Invited)
            {
                if (await InviteByEmailAsync(email, name))
                {
                    TempData["Message"] = L["ShopCreated", name, email].Value;
                }
                else
                {
                    TempData["Warning"] = L["ShopCreatedNoMail", name, email].Value;
                }

                return RedirectToAction(nameof(Details), new { id });
            }

            ModelState.AddModelError("New.BarberEmail", L["BarberElsewhere"]);
        }

        return View(nameof(Index), new ShopListViewModel(await shops.ListAsync(), form, await requests.ListAsync()));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken) =>
        await shops.FindAsync(id, cancellationToken) is { } shop ? View(shop) : NotFound();

    // One more barber for a shop. Inviting someone who already runs it sends the email again.
    [HttpPost]
    public async Task<IActionResult> Invite(int id, string? email)
    {
        if (await shops.FindAsync(id) is not { } shop)
        {
            return NotFound();
        }

        email = email?.Trim() ?? "";
        if (!EmailAddresses.IsValid(email))
        {
            TempData["Warning"] = L["EmailInvalid"].Value;
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await shops.InviteAsync(id, email);
        if (result == InviteResult.RunsAnotherShop)
        {
            TempData["Warning"] = L["BarberElsewhere"].Value;
        }
        else if (result == InviteResult.ShopDisabled)
        {
            TempData["Warning"] = L["EnableShopFirst"].Value;
        }
        else if (!await InviteByEmailAsync(email, shop.Totals.Name))
        {
            TempData["Warning"] = L["BarberInvitedNoMail", email].Value;
        }
        else
        {
            TempData["Message"] = L[result == InviteResult.AlreadyHere ? "BarberInvitedAgain" : "BarberInvited", email].Value;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    // Their access ends at once, also on the screen they have open. The address is in the form,
    // never in the address of the page.
    [HttpPost]
    public async Task<IActionResult> RemoveAdmin(int id, string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !await shops.RemoveAdminAsync(id, email))
        {
            return NotFound();
        }

        TempData["Message"] = L["BarberRemoved", email.Trim()].Value;
        return RedirectToAction(nameof(Details), new { id });
    }

    // Switches a shop off. The page asks once more before it sends this.
    [HttpPost]
    public async Task<IActionResult> Disable(int id)
    {
        if (await shops.FindAsync(id) is not { } shop)
        {
            return NotFound();
        }

        // Null means it was off already, for example after pressing twice.
        if (await shops.DisableAsync(id) is { } result)
        {
            TempData["Message"] =
                L["ShopDisabledDone", ShopNames.Shown(shop.Totals.Name, L), result.Cancelled].Value;
            if (result.NotMailed > 0)
            {
                TempData["Warning"] = L["ShopDisabledNoMail", result.NotMailed].Value;
            }
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Enable(int id)
    {
        if (await shops.FindAsync(id) is not { } shop)
        {
            return NotFound();
        }

        if (await shops.EnableAsync(id))
        {
            TempData["Message"] = L["ShopEnabledDone", ShopNames.Shown(shop.Totals.Name, L)].Value;
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    // Deleting a shop for good, step 1: a page that says what goes. Only for a shop that is off.
    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        if (await shops.FindAsync(id, cancellationToken) is not { } shop)
        {
            return NotFound();
        }

        return shop.Totals.DisabledAt is null ? RedirectToAction(nameof(Details), new { id }) : View(shop);
    }

    // Step 2. The server checks again that the shop is off.
    [HttpPost]
    [ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        if (await shops.FindAsync(id) is not { } shop)
        {
            return NotFound();
        }

        if (!await shops.DeleteAsync(id))
        {
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Message"] = L["ShopDeleted", ShopNames.Shown(shop.Totals.Name, L)].Value;
        return RedirectToAction(nameof(Index));
    }

    private Task<bool> InviteByEmailAsync(string email, string shopName) =>
        mailer.SendAsync(email, shopName, $"{Request.Scheme}://{Request.Host}{Request.PathBase}");
}
