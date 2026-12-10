using System.Globalization;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// A customer's appointments at the shop in the address: what they have there, booking a free
// time and cancelling. The customer is the signed-in account, never one the request names, and
// [CustomerCard] makes sure they have a card at that shop. Personal, so never cached.
[Authorize]
[CustomerSide]
[CustomerCard]
[Route("Shops/{shopId:int}/Appointments")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AppointmentsController(
    BookingService bookings,
    UserManager<ApplicationUser> users,
    TimeProvider clock,
    IStringLocalizer<SharedResource> L) : Controller
{
    private string CustomerId => users.GetUserId(User)!;

    // privateVisit is for a visit at home: the same times, and the address is asked for on the way.
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? day, bool privateVisit, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var upcoming = (await bookings.GetUpcomingAsync(CustomerId, cancellationToken))
            .Select(appointment => new UpcomingAppointment(
                appointment, ShopCalendar.At(appointment.Day, appointment.StartsAt) > now))
            .ToList();
        var atLimit = upcoming.Count(entry => entry.CanCancel) >= Agenda.MaxUpcoming;
        var days = atLimit ? [] : await bookings.GetBookableDaysAsync(cancellationToken);

        return View(new AppointmentsViewModel(
            upcoming,
            days,
            days.FirstOrDefault(free => free.Day == day) ?? days.FirstOrDefault(),
            atLimit,
            privateVisit));
    }

    // Booking, step 1: the chosen time, to confirm.
    [HttpGet("Book")]
    public async Task<IActionResult> Book(
        int shopId, DateOnly? day, TimeOnly? time, bool privateVisit, CancellationToken cancellationToken)
    {
        // The list of appointments says why nothing can be booked.
        if ((bool)ViewData["ShopDisabled"]!)
        {
            return RedirectToAction(nameof(Index), new { shopId });
        }

        var free = await bookings.GetBookableDaysAsync(cancellationToken);
        if (day is not { } chosenDay || time is not { } chosenTime
            || !free.Any(bookable => bookable.Day == chosenDay && bookable.Times.Contains(chosenTime)))
        {
            TempData["Warning"] = L["TimeNotFree"].Value;
            return RedirectToAction(
                nameof(Index),
                new { shopId, day = day?.ToString("yyyy-MM-dd"), privateVisit = AsRoute(privateVisit) });
        }

        var schedule = await bookings.GetScheduleAsync(cancellationToken);
        return View(new ChosenTimeViewModel(chosenDay, chosenTime, schedule.Minutes, privateVisit));
    }

    // Step 2: book it. The server checks again that the time is still free, and for a private
    // visit that there is an address.
    [HttpPost("Book")]
    [ActionName("Book")]
    public async Task<IActionResult> BookConfirmed(
        int shopId, DateOnly? day, TimeOnly? time, bool privateVisit, string? address)
    {
        if (day is not { } chosenDay || time is not { } chosenTime)
        {
            return BadRequest();
        }

        var result = await bookings.BookAsync(
            CustomerId,
            chosenDay,
            chosenTime,
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            privateVisit ? address ?? "" : null);

        if (result.Status == BookingStatus.BadAddress)
        {
            // Back to the same page, with what was typed, to ask again.
            ModelState.AddModelError("address", L["PrivateVisitAddressRequired"].Value);
            var schedule = await bookings.GetScheduleAsync();
            return View("Book", new ChosenTimeViewModel(chosenDay, chosenTime, schedule.Minutes, true, address));
        }

        if (result.Status is BookingStatus.Booked or BookingStatus.AlreadyYours)
        {
            var date = chosenDay.ToString(L["AppointmentDayFormat"].Value);
            var at = chosenTime.ToString("HH:mm");
            TempData["Message"] = privateVisit
                ? L["PrivateVisitBooked", date, at].Value
                : L["AppointmentBooked", date, at].Value;
            if (!result.Mailed)
            {
                TempData["Warning"] = L["ConfirmationNotSent"].Value;
            }
        }
        // For a shop that is switched off, the page that follows says so itself.
        else if (result.Status != BookingStatus.ShopDisabled)
        {
            TempData["Warning"] = result.Status == BookingStatus.TooMany
                ? L["TooManyAppointments", Agenda.MaxUpcoming].Value
                : L["TimeNotFree"].Value;
        }

        return RedirectToAction(nameof(Index), new { shopId });
    }

    // Cancelling, step 1: asks first.
    [HttpGet("Cancel/{id:int}")]
    public async Task<IActionResult> Cancel(int shopId, int id, CancellationToken cancellationToken)
    {
        var appointment = (await bookings.GetUpcomingAsync(CustomerId, cancellationToken))
            .FirstOrDefault(upcoming => upcoming.Id == id);
        if (appointment is null || ShopCalendar.At(appointment.Day, appointment.StartsAt) <= clock.GetUtcNow())
        {
            TempData["Warning"] = L["CannotCancel"].Value;
            return RedirectToAction(nameof(Index), new { shopId });
        }

        return View(appointment);
    }

    // Step 2. Only an appointment of the signed-in customer at this shop can go this way.
    [HttpPost("Cancel/{id:int}")]
    [ActionName("Cancel")]
    public async Task<IActionResult> CancelConfirmed(int shopId, int id)
    {
        var result = await bookings.CancelAsync(CustomerId, id);
        if (!result.Cancelled)
        {
            TempData["Warning"] = L["CannotCancel"].Value;
        }
        else
        {
            TempData["Message"] = L["AppointmentCancelled"].Value;
            if (!result.Mailed)
            {
                TempData["Warning"] = L["CancellationNotSent"].Value;
            }
        }

        return RedirectToAction(nameof(Index), new { shopId });
    }

    // A route value that is left out of the address when it is not needed, so that an ordinary visit
    // keeps its short address.
    private static string? AsRoute(bool privateVisit) => privateVisit ? "true" : null;
}
