using System.Diagnostics;
using System.Security.Claims;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Controllers;

public class HomeController(CustomerService customers, SignInManager<ApplicationUser> signInManager) : Controller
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

        return View("Card", card);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    // Shown by the service worker (wwwroot/sw.js) when the app is opened without a connection.
    // It is the same for everyone and holds nothing personal, so the phone may keep a copy.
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
}
