using BarberLoyalty.Web.Areas.Admin.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The barbers of the shop: who customers can choose when they book, their days off and their
// holidays. A barber of another shop is not found.
public sealed class BarbersController(BarberService barbers, IStringLocalizer<SharedResource> L) : AdminController
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await barbers.ListAsync(cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Add(string? name)
    {
        var result = await barbers.AddAsync(name);
        if (result == BarberResult.Saved)
        {
            TempData["Message"] = L["TeamAdded", CustomerName.Clean(name)].Value;
        }
        else
        {
            TempData["Warning"] = WhatIsWrong(result);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken)
    {
        if (await barbers.FindAsync(id, cancellationToken) is not { } barber)
        {
            return NotFound();
        }

        return View(new BarberViewModel(
            barber,
            await barbers.GetLeaveAsync(id, cancellationToken),
            await barbers.CountAppointmentsWhileAwayAsync(id, cancellationToken)));
    }

    // daysOff holds the boxes that are ticked: the days of the week this barber never works.
    [HttpPost]
    public async Task<IActionResult> Edit(int id, string? name, DayOfWeek[] daysOff)
    {
        var result = await barbers.UpdateAsync(id, name, daysOff);
        if (result == BarberResult.NotFound)
        {
            return NotFound();
        }

        if (result == BarberResult.Saved)
        {
            TempData["Message"] = L["TeamSaved"].Value;
        }
        else
        {
            TempData["Warning"] = WhatIsWrong(result);
        }

        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> AddLeave(int id, DateOnly? first, DateOnly? last)
    {
        var result = first is { } from && last is { } to
            ? await barbers.AddLeaveAsync(id, from, to)
            : LeaveResult.BadDates;
        if (result == LeaveResult.NotFound)
        {
            return NotFound();
        }

        if (result == LeaveResult.Added)
        {
            TempData["Message"] = L["AwayAdded"].Value;
        }
        else
        {
            TempData["Warning"] = L["AwayDatesInvalid"].Value;
        }

        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveLeave(int id, int leave)
    {
        await barbers.RemoveLeaveAsync(id, leave);
        return RedirectToAction(nameof(Edit), new { id });
    }

    // Asks first.
    [HttpGet]
    public async Task<IActionResult> Remove(int id, CancellationToken cancellationToken) =>
        await barbers.FindAsync(id, cancellationToken) is { } barber ? View(barber) : NotFound();

    [HttpPost]
    [ActionName(nameof(Remove))]
    public async Task<IActionResult> RemoveConfirmed(int id)
    {
        if (await barbers.FindAsync(id) is not { } barber)
        {
            return NotFound();
        }

        switch (await barbers.RemoveAsync(id))
        {
            case RemoveBarberResult.Removed:
                TempData["Message"] = L["TeamRemoved", barber.Name].Value;
                return RedirectToAction(nameof(Index));
            case RemoveBarberResult.HasAppointments:
                TempData["Warning"] = L["TeamHasAppointments"].Value;
                return RedirectToAction(nameof(Edit), new { id });
            default:
                return NotFound();
        }
    }

    private string WhatIsWrong(BarberResult result) =>
        result == BarberResult.NameTaken
            ? L["TeamNameTaken"].Value
            : L["TeamNameInvalid", Data.Barber.MaxNameLength].Value;
}
