using BarberLoyalty.Web.Areas.Admin.Models;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Areas.Admin.Controllers;

// The barber's agenda: one day with its appointments, keeping time for the shop, cancelling,
// closing a date, and the opening hours.
public sealed class AgendaController(
    BookingService bookings, TimeProvider clock, IStringLocalizer<SharedResource> L) : AdminController
{
    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? day, CancellationToken cancellationToken)
    {
        var today = ShopCalendar.DayOf(clock.GetUtcNow());
        // Older appointments are gone, and nobody plans more than a year ahead.
        var shown = day is { } asked && asked >= today.AddDays(-BookingService.KeepDays) && asked <= today.AddYears(1)
            ? asked
            : today;
        var agenda = await bookings.GetDayAsync(shown, cancellationToken);
        var schedule = await bookings.GetScheduleAsync(cancellationToken);

        return View(new AgendaViewModel(agenda, today, schedule.Week.Count > 0));
    }

    // The private visits to come, with the addresses: where the barber has to go.
    [HttpGet]
    public async Task<IActionResult> PrivateVisits(CancellationToken cancellationToken) =>
        View(await bookings.GetPrivateVisitsAsync(cancellationToken));

    // Keeps a free time for the shop, in the agenda of a barber when it has barbers.
    [HttpPost]
    public async Task<IActionResult> Keep(DateOnly day, TimeOnly time, int? barber)
    {
        if (!await bookings.KeepAsync(day, time, barber))
        {
            TempData["Warning"] = L["TimeNotFree"].Value;
        }

        return BackTo(day);
    }

    // Asks first: the customer gets an email when their appointment is cancelled.
    [HttpGet]
    public async Task<IActionResult> Cancel(int id, DateOnly day, CancellationToken cancellationToken)
    {
        var entry = await FindAsync(day, id, cancellationToken);
        if (entry is { Appointment.CustomerId: not null, IsOver: false })
        {
            return View(entry);
        }

        TempData["Warning"] = L["NothingToCancel"].Value;
        return BackTo(day);
    }

    // Cancels an appointment, or gives back a time the shop kept for itself.
    [HttpPost]
    [ActionName(nameof(Cancel))]
    public async Task<IActionResult> CancelConfirmed(int id, DateOnly day)
    {
        var forACustomer = (await FindAsync(day, id))?.Appointment?.CustomerId is not null;
        var result = await bookings.CancelByShopAsync(id);

        if (!result.Cancelled)
        {
            TempData["Warning"] = L["NothingToCancel"].Value;
        }
        else if (!result.Mailed)
        {
            TempData["Warning"] = L["CustomerNotEmailed"].Value;
        }
        else
        {
            TempData["Message"] = forACustomer ? L["CancelledForCustomer"].Value : L["TimeFreeAgain"].Value;
        }

        return BackTo(day);
    }

    // No new appointments on this date, for example a holiday.
    [HttpPost]
    public async Task<IActionResult> Close(DateOnly day)
    {
        await bookings.CloseDayAsync(day);
        return BackTo(day);
    }

    [HttpPost]
    public async Task<IActionResult> Open(DateOnly day)
    {
        await bookings.OpenDayAsync(day);
        return BackTo(day);
    }

    [HttpGet]
    public async Task<IActionResult> Hours(CancellationToken cancellationToken) =>
        View(OpeningHoursForm.From(await bookings.GetScheduleAsync(cancellationToken)));

    [HttpPost]
    public async Task<IActionResult> Hours(OpeningHoursForm form)
    {
        if (!Agenda.Lengths.Contains(form.Minutes) || form.Days.DistinctBy(day => day.Day).Count() != form.Days.Count)
        {
            return BadRequest();
        }

        var week = new List<OpeningHours>();
        for (var index = 0; index < form.Days.Count; index++)
        {
            if (!form.Days[index].Open)
            {
                continue;
            }

            if (form.Days[index].ToOpeningHours() is { } hours && Agenda.IsValid(hours))
            {
                week.Add(hours);
            }
            else
            {
                ModelState.AddModelError($"Days[{index}]", L["OpeningHoursWrong"]);
            }
        }

        if (!ModelState.IsValid)
        {
            return View(form);
        }

        await bookings.SaveScheduleAsync(form.Minutes, week);
        TempData["Message"] = L["OpeningHoursSaved"].Value;
        return RedirectToAction(nameof(Hours));
    }

    private async Task<AgendaEntry?> FindAsync(DateOnly day, int id, CancellationToken cancellationToken = default) =>
        (await bookings.GetDayAsync(day, cancellationToken)).Entries
            .FirstOrDefault(entry => entry.Appointment?.Id == id);

    private RedirectToActionResult BackTo(DateOnly day) =>
        RedirectToAction(nameof(Index), new { day = day.ToString("yyyy-MM-dd") });
}
