using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// Test tools for a developer's computer: made-up customers to try the counter screen with.
// Everywhere else these actions do not exist.
[DevelopmentOnly]
public sealed class DevToolsController(UserManager<ApplicationUser> users, CardService cards) : AdminController
{
    // Made-up people, with an empty, a started and a full card.
    private static readonly (string Name, string Email, int Points)[] TestCustomers =
    [
        ("Test Anna", "anna@example.test", 0),
        ("Test Bram", "bram@example.test", 3),
        ("Test Chloë", "chloe@example.test", 7),
    ];

    [HttpPost]
    public async Task<IActionResult> AddTestCustomers(string? returnUrl, CancellationToken cancellationToken)
    {
        foreach (var (name, email, points) in TestCustomers)
        {
            if (await users.FindByEmailAsync(email) is not null)
            {
                continue;
            }

            var customer = new ApplicationUser { Name = name, UserName = email, Email = email, EmailConfirmed = true };
            var result = await users.CreateAsync(customer);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    "The test customer could not be made: " + string.Join(" ", result.Errors.Select(e => e.Description)));
            }

            if (points > 0)
            {
                await cards.SetFromPaperCardAsync(customer.Id, points, cancellationToken);
            }
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Visits");
    }
}
