using System.Globalization;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// A customer's appointments: what they have, booking a free time and cancelling. The customer is
// the signed-in account, never one the request names. Personal, so never cached.
[Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AppointmentsController(
    BookingService bookings,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    TimeProvider clock,
    IStringLocalizer<SharedResource> L) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? day, CancellationToken cancellationToken)
    {
        if (await CustomerAsync() is not { } customer)
        {
            return await NotACustomerAsync();
        }

        var now = clock.GetUtcNow();
        var upcoming = (await bookings.GetUpcomingAsync(customer.Id, cancellationToken))
            .Select(appointment => new UpcomingAppointment(
                appointment, ShopCalendar.At(appointment.Day, appointment.StartsAt) > now))
            .ToList();
        var atLimit = upcoming.Count(entry => entry.CanCancel) >= Agenda.MaxUpcoming;
        var days = atLimit ? [] : await bookings.GetBookableDaysAsync(cancellationToken);

        return View(new AppointmentsViewModel(
            upcoming, days, days.FirstOrDefault(free => free.Day == day) ?? days.FirstOrDefault(), atLimit));
    }

    // Booking, step 1: the chosen time, to confirm.
    [HttpGet]
    public async Task<IActionResult> Book(DateOnly? day, TimeOnly? time, CancellationToken cancellationToken)
    {
        if (await CustomerAsync() is null)
        {
            return await NotACustomerAsync();
        }

        var free = await bookings.GetBookableDaysAsync(cancellationToken);
        if (day is not { } chosenDay || time is not { } chosenTime
            || !free.Any(bookable => bookable.Day == chosenDay && bookable.Times.Contains(chosenTime)))
        {
            TempData["Warning"] = L["TimeNotFree"].Value;
            return RedirectToAction(nameof(Index), new { day = day?.ToString("yyyy-MM-dd") });
        }

        var schedule = await bookings.GetScheduleAsync(cancellationToken);
        return View(new ChosenTimeViewModel(chosenDay, chosenTime, schedule.Minutes));
    }

    // Step 2: book it. The server checks again that the time is still free.
    [HttpPost]
    [ActionName("Book")]
    public async Task<IActionResult> BookConfirmed(DateOnly? day, TimeOnly? time)
    {
        if (await CustomerAsync() is not { } customer)
        {
            return await NotACustomerAsync();
        }

        if (day is not { } chosenDay || time is not { } chosenTime)
        {
            return BadRequest();
        }

        var result = await bookings.BookAsync(
            customer.Id, chosenDay, chosenTime, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        if (result.Status is BookingStatus.Booked or BookingStatus.AlreadyYours)
        {
            var date = chosenDay.ToString(L["AppointmentDayFormat"].Value);
            TempData["Message"] = L["AppointmentBooked", date, chosenTime.ToString("HH:mm")].Value;
            if (!result.Mailed)
            {
                TempData["Warning"] = L["ConfirmationNotSent"].Value;
            }
        }
        else
        {
            TempData["Warning"] = result.Status == BookingStatus.TooMany
                ? L["TooManyAppointments", Agenda.MaxUpcoming].Value
                : L["TimeNotFree"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    // Cancelling, step 1: asks first.
    [HttpGet]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        if (await CustomerAsync() is not { } customer)
        {
            return await NotACustomerAsync();
        }

        var appointment = (await bookings.GetUpcomingAsync(customer.Id, cancellationToken))
            .FirstOrDefault(upcoming => upcoming.Id == id);
        if (appointment is null || ShopCalendar.At(appointment.Day, appointment.StartsAt) <= clock.GetUtcNow())
        {
            TempData["Warning"] = L["CannotCancel"].Value;
            return RedirectToAction(nameof(Index));
        }

        return View(appointment);
    }

    // Step 2. Only an appointment of the signed-in customer can go this way.
    [HttpPost]
    [ActionName("Cancel")]
    public async Task<IActionResult> CancelConfirmed(int id)
    {
        if (await CustomerAsync() is not { } customer)
        {
            return await NotACustomerAsync();
        }

        var result = await bookings.CancelAsync(customer.Id, id);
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

        return RedirectToAction(nameof(Index));
    }

    // Null for the barber, who has the agenda instead, and for an account that is gone.
    private async Task<ApplicationUser?> CustomerAsync() =>
        User.IsInRole(AdminAccount.Role) ? null : await users.GetUserAsync(User);

    private async Task<IActionResult> NotACustomerAsync()
    {
        if (User.IsInRole(AdminAccount.Role))
        {
            return RedirectToAction("Index", "Agenda", new { area = "Admin" });
        }

        // Signed in with an account that is gone, for example because the shop deleted it.
        await signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }
}
