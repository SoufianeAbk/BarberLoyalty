using BarberLoyalty.Web.Areas.Admin.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The customers of the shop: their cards, manual changes and removal.
public sealed class CustomersController(
    CustomerService customers,
    CardService cards,
    IAuthorizationService authorization,
    IWebHostEnvironment environment,
    IStringLocalizer<SharedResource> L) : AdminController
{
    [HttpGet]
    public async Task<IActionResult> Index(string? search, CancellationToken cancellationToken)
    {
        var testTools = environment.IsDevelopment();
        return View(new CustomerListViewModel(
            search,
            await customers.ListAsync(search, cancellationToken),
            await cards.GetPointsNeededAsync(cancellationToken),
            testTools,
            testTools && (await authorization.AuthorizeAsync(User, Policies.PlatformAdmin)).Succeeded));
    }

    [HttpGet]
    public async Task<IActionResult> Details(string? id, CancellationToken cancellationToken) =>
        await FindAsync(id, cancellationToken) is { } customer ? View(customer) : NotFound();

    // Adds or removes one point to fix a mistake.
    [HttpPost]
    public async Task<IActionResult> Correct(string? id, int change, CancellationToken cancellationToken)
    {
        if (change is not (1 or -1))
        {
            return BadRequest();
        }

        if (await FindAsync(id, cancellationToken) is not { } customer)
        {
            return NotFound();
        }

        if (await cards.TryCorrectAsync(customer.Id, change, cancellationToken))
        {
            TempData["Message"] = L["PointsChanged"].Value;
        }
        else
        {
            TempData["Warning"] = L["PointsOutOfRange", customer.PointsNeeded].Value;
        }

        return RedirectToAction(nameof(Details), new { id = customer.Id });
    }

    // Sets the points when a paper card moves into the app.
    [HttpPost]
    public async Task<IActionResult> PaperCard(string? id, int? points, CancellationToken cancellationToken)
    {
        if (await FindAsync(id, cancellationToken) is not { } customer)
        {
            return NotFound();
        }

        if (points is not { } entered || entered < 0 || entered > customer.PointsNeeded)
        {
            return BadRequest();
        }

        await cards.SetFromPaperCardAsync(customer.Id, entered, cancellationToken);
        TempData["Message"] = L["PaperCardSaved"].Value;
        return RedirectToAction(nameof(Details), new { id = customer.Id });
    }

    // Removing a customer from the shop. Asks first: it cannot be undone.
    [HttpGet]
    public async Task<IActionResult> Delete(string? id, CancellationToken cancellationToken) =>
        await FindAsync(id, cancellationToken) is { } customer ? View(customer) : NotFound();

    // Their card at this shop goes. Their account stays: that is theirs, not the shop's.
    [HttpPost, ActionName(nameof(Delete))]
    public async Task<IActionResult> DeleteConfirmed(string? id)
    {
        if (id is null || !await customers.RemoveFromShopAsync(id))
        {
            return NotFound();
        }

        TempData["Message"] = L["CustomerDeleted"].Value;
        return RedirectToAction(nameof(Index));
    }

    private async Task<CustomerDetails?> FindAsync(string? id, CancellationToken cancellationToken) =>
        id is null ? null : await customers.FindAsync(id, cancellationToken);
}
