using System.Diagnostics;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Controllers;

public class HomeController(
    ShopAccess shops,
    ShopRequestService requests,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IAuthorizationService authorization,
    IOptions<PlatformOptions> platform) : Controller
{
    // The start page of the app. A customer goes to their card, or to the list when they do not
    // have exactly one. A barber goes to the counter screen, or, while their shop is switched off,
    // to the page that says so. The platform admin without a shop of their own goes to the shops.
    // Someone whose barbershop waits for approval, and who has no card, sees that. Anyone else is
    // asked to register or sign in. It is personal, so never cached.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return View("Welcome");
        }

        if (await shops.FindShopOfAdminAsync(User) is not null)
        {
            return RedirectToAction("Index", "Visits", new { area = "Admin" });
        }

        if ((await authorization.AuthorizeAsync(User, Policies.PlatformAdmin)).Succeeded)
        {
            return RedirectToAction("Index", "Shops", new { area = "Platform" });
        }

        if (await shops.FindDisabledShopOfAdminAsync(User) is not null)
        {
            return RedirectToAction("AccessDenied", "Account");
        }

        if (await users.GetUserAsync(User) is not { } account)
        {
            // Signed in with an account that is gone, for example deleted on another phone.
            await signInManager.SignOutAsync();
            return RedirectToAction(nameof(Index));
        }

        var cards = await shops.FindCardShopsAsync(account.Id, cancellationToken);
        if (cards.Count == 0 && await requests.FindOfAsync(account.Id, cancellationToken) is not null)
        {
            return RedirectToAction("Index", "ShopRequest");
        }

        return cards is [var only]
            ? RedirectToAction("Index", "Card", new { shopId = only })
            : RedirectToAction("List", "Card");
    }

    // How to put the app on the Home Screen. Open to everyone. The navigation bar differs for
    // people who are signed in, so the page is not kept either.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Install() => View();

    // The privacy policy, open to everyone. Who runs the platform comes from the settings. A
    // customer who is signed in also sees which shops keep data about them, so it is not kept.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Privacy(CancellationToken cancellationToken)
    {
        var theirs = users.GetUserId(User) is { } userId
            ? await shops.FindCardShopContactsAsync(userId, cancellationToken)
            : [];

        return View(new PrivacyViewModel(
            Clean(platform.Value.Name), Clean(platform.Value.ContactEmail), theirs));
    }

    // Shown by the service worker (wwwroot/sw.js) when the app is opened without a connection.
    // It holds nothing personal and differs only by language, so the phone may keep a copy.
    public IActionResult Offline()
    {
        return View();
    }

    // Also shows when a form post failed, whatever came with that post.
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    // Takes the place of the empty screen when a browser opens an address that does not work
    // (see BarberLoyaltyApp). The answer keeps the status code that brought us here.
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int code) =>
        code == StatusCodes.Status404NotFound
            ? View("NotFound")
            : View("Error", new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });

    private static string? Clean(string? setting) =>
        string.IsNullOrWhiteSpace(setting) ? null : setting.Trim();
}
