using System.Diagnostics;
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
    ShopAccess shops,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IOptions<ShopOptions> shop) : Controller
{
    // The start page of the app. A customer sees their card, a barber goes to the counter
    // screen, and anyone else is asked to register or sign in. It is personal, so never cached.
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return View("Welcome");
        }

        if (await shops.UseShopOfAdminAsync(User) is not null)
        {
            return RedirectToAction("Index", "Visits", new { area = "Admin" });
        }

        if (await users.GetUserAsync(User) is not { } account)
        {
            // Signed in with an account that is gone, for example deleted on another phone.
            await signInManager.SignOutAsync();
            return RedirectToAction(nameof(Index));
        }

        // An account that has not joined a shop yet has no card: the first scan makes one.
        if (await shops.UseShopOfCustomerAsync(account.Id, cancellationToken) is null
            || await customers.FindAsync(account.Id, cancellationToken) is not { } card)
        {
            var email = account.Email ?? "";
            return View("NoCard", new NoCardViewModel(account.Name.Length > 0 ? account.Name : email, email));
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
