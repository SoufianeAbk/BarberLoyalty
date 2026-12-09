using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// A customer's cards: all of them, the card at one shop, and leaving that shop. A barber who is
// a customer of another shop uses the same pages. Personal, so never cached.
[Authorize]
[CustomerSide]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class CardController(
    WalletService wallet,
    CustomerService customers,
    BookingService bookings,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    IStringLocalizer<SharedResource> L) : Controller
{
    // All cards of the signed-in account. Without any yet, an empty one that says how to start.
    [HttpGet("/Cards")]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        if (await users.GetUserAsync(User) is not { } account)
        {
            // Signed in with an account that is gone, for example deleted on another phone.
            await signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }

        var email = account.Email ?? "";
        // Sorted by the name on the screen: a shop without a name of its own goes by the app's.
        var cards = (await wallet.ListAsync(account.Id, cancellationToken))
            .Select(card => card with { ShopName = ShopNames.Shown(card.ShopName, L) })
            .OrderBy(card => card.ShopName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(card => card.ShopId)
            .ToList();
        return View(new CardsViewModel(account.Name.Length > 0 ? account.Name : email, email, cards));
    }

    // The card at one shop.
    [HttpGet("/Shops/{shopId:int}")]
    [CustomerCard]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (await customers.FindAsync(users.GetUserId(User)!, cancellationToken) is not { } card)
        {
            return NotFound();
        }

        // The card also shows the first appointment that is still to come.
        var next = (await bookings.GetUpcomingAsync(card.Id, cancellationToken)).FirstOrDefault();
        return View(new CardViewModel(card, next));
    }

    // Leaving a shop, step 1: a page that says what goes.
    [HttpGet("/Shops/{shopId:int}/Leave")]
    [CustomerCard]
    public IActionResult Leave() => View();

    // Step 2. Only what that shop has about the signed-in customer goes: the account and the
    // cards at other shops stay.
    [HttpPost("/Shops/{shopId:int}/Leave")]
    [CustomerCard]
    [ActionName("Leave")]
    public async Task<IActionResult> LeaveConfirmed()
    {
        await customers.RemoveFromShopAsync(users.GetUserId(User)!);
        TempData["Message"] = L["LeftShop", ViewData["ShopName"]!].Value;
        return RedirectToAction(nameof(List));
    }
}
