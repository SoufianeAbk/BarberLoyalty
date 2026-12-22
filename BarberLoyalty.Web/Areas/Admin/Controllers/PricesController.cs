using BarberLoyalty.Web.Areas.Admin.Models;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The price list of the shop, which its customers see when they book. A line of another shop is
// not found.
public sealed class PricesController(PriceListService prices, IStringLocalizer<SharedResource> L) : AdminController
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new PriceListViewModel(await prices.ListAsync(cancellationToken), new PriceForm()));

    // Adds a line.
    [HttpPost]
    public async Task<IActionResult> Index(PriceForm form)
    {
        if (Read(form) is { } line && Accept(await prices.AddAsync(line.Name, line.Price)))
        {
            TempData["Message"] = L["PriceAdded", line.Name].Value;
            return RedirectToAction(nameof(Index));
        }

        return View(new PriceListViewModel(await prices.ListAsync(), form));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken) =>
        await prices.FindAsync(id, cancellationToken) is { } item
            ? View(new PriceViewModel(id, new PriceForm { Name = item.Name, Price = Prices.Number(item.Price) }))
            : NotFound();

    [HttpPost]
    public async Task<IActionResult> Edit(int id, PriceForm form)
    {
        if (await prices.FindAsync(id) is null)
        {
            return NotFound();
        }

        if (Read(form) is { } line)
        {
            var result = await prices.UpdateAsync(id, line.Name, line.Price);
            if (result == PriceResult.NotFound)
            {
                return NotFound();
            }

            if (Accept(result))
            {
                TempData["Message"] = L["PriceSaved", line.Name].Value;
                return RedirectToAction(nameof(Index));
            }
        }

        return View(new PriceViewModel(id, form));
    }

    [HttpPost]
    public async Task<IActionResult> Remove(int id)
    {
        if (await prices.FindAsync(id) is not { } item)
        {
            return NotFound();
        }

        await prices.RemoveAsync(id);
        TempData["Message"] = L["PriceRemoved", item.Name].Value;
        return RedirectToAction(nameof(Index));
    }

    // What was typed, or null with what is wrong with it in the model state.
    private (string Name, decimal Price)? Read(PriceForm form)
    {
        var name = CustomerName.Clean(form.Name);
        if (name.Length is 0 or > PriceListItem.MaxNameLength)
        {
            ModelState.AddModelError(nameof(form.Name), L["PriceNameInvalid", PriceListItem.MaxNameLength]);
        }

        var price = Prices.Read(form.Price);
        if (price is null)
        {
            ModelState.AddModelError(nameof(form.Price), L["PriceInvalid"]);
        }

        return ModelState.IsValid ? (name, price!.Value) : null;
    }

    // True when it is saved. Otherwise the model state says why not.
    private bool Accept(PriceResult result)
    {
        if (result != PriceResult.Saved)
        {
            ModelState.AddModelError(
                nameof(PriceForm.Name),
                result == PriceResult.ListFull
                    ? L["PriceListFull", PriceListService.MaxItems]
                    : L["PriceNameTaken"]);
        }

        return result == PriceResult.Saved;
    }
}
