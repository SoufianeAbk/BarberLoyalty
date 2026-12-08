using System.Diagnostics;
using System.Security.Claims;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Controllers;

public class HomeController(
    CustomerService customers,
    BookingService bookings,
    SignInManager<ApplicationUser> signInManager,
    IOptions<ShopOptions> shop) : Controller
{
    // The start page of the app. A customer sees their card, the owner goes to the counter
    // screen, and anyone else is asked to register or sign in. It is personal, so never cached.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return View("Welcome");
        }

        if (User.IsInRole(AdminAccount.Role))
        {
            return RedirectToAction("Index", "Visits", new { area = "Admin" });
        }

        var card = User.FindFirstValue(ClaimTypes.NameIdentifier) is { } id
            ? await customers.FindAsync(id, cancellationToken)
            : null;

        if (card is null)
        {
            // Signed in with an account that is gone, for example because the shop deleted it.
            await signInManager.SignOutAsync();
            return RedirectToAction(nameof(Index));
        }

        // The card also shows the first appointment that is still to come.
        ViewData["NextAppointment"] = (await bookings.GetUpcomingAsync(card.Id, cancellationToken)).FirstOrDefault();
        return View("Card", card);
    }

    // How to put the app on the Home Screen. Open to everyone. The navigation bar differs for
    // people who are signed in, so the page is not kept either.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Install() => View();

    // The privacy policy. The shop's name and contact address come from the settings.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Privacy() =>
        View(new PrivacyViewModel(Clean(shop.Value.Name), Clean(shop.Value.ContactEmail)));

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
