using System.Globalization;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Controllers;

// A customer's appointments at their shop: what they have, booking a free time and cancelling.
// The customer is the signed-in account, never one the request names. Personal, so never cached.
[Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AppointmentsController(
    BookingService bookings,
    ShopAccess shops,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signInManager,
    TimeProvider clock,
    IStringLocalizer<SharedResource> L) : Controller
{
    // privateVisit is for a visit at home: the same times, and the address is asked for on the way.
    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? day, bool privateVisit, CancellationToken cancellationToken)
    {
        if (await CustomerAsync() is not { } customer)
        {
            return await NotACustomerAsync(withoutShop: View("NoShop"));
        }

        var now = clock.GetUtcNow();
        var upcoming = (await bookings.GetUpcomingAsync(customer.Id, cancellationToken))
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
    [HttpGet]
    public async Task<IActionResult> Book(
        DateOnly? day, TimeOnly? time, bool privateVisit, CancellationToken cancellationToken)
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
            return RedirectToAction(
                nameof(Index), new { day = day?.ToString("yyyy-MM-dd"), privateVisit = AsRoute(privateVisit) });
        }

        var schedule = await bookings.GetScheduleAsync(cancellationToken);
        return View(new ChosenTimeViewModel(chosenDay, chosenTime, schedule.Minutes, privateVisit));
    }

    // Step 2: book it. The server checks again that the time is still free, and for a private
    // visit that there is an address.
    [HttpPost]
    [ActionName("Book")]
    public async Task<IActionResult> BookConfirmed(DateOnly? day, TimeOnly? time, bool privateVisit, string? address)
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
            customer.Id,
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

    // A route value that is left out of the address when it is not needed, so that an ordinary visit
    // keeps its short address.
    private static string? AsRoute(bool privateVisit) => privateVisit ? "true" : null;

    // The signed-in customer, with the shop they book at as the current one. Null for the barber,
    // who has the agenda instead, for an account that is gone, and for one that has not joined a
    // shop yet.
    private async Task<ApplicationUser?> CustomerAsync()
    {
        if (await shops.UseShopOfAdminAsync(User) is not null || await users.GetUserAsync(User) is not { } user)
        {
            return null;
        }

        return await shops.UseShopOfCustomerAsync(user.Id) is null ? null : user;
    }

    // What to answer when CustomerAsync found nobody to book for. withoutShop is the answer for an
    // account that has not joined a shop yet; without it, such an account goes to the page that
    // says so.
    private async Task<IActionResult> NotACustomerAsync(IActionResult? withoutShop = null)
    {
        if (await shops.UseShopOfAdminAsync(User) is not null)
        {
            return RedirectToAction("Index", "Agenda", new { area = "Admin" });
        }

        if (await users.GetUserAsync(User) is null)
        {
            // Signed in with an account that is gone, for example deleted on another phone.
            await signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }

        return withoutShop ?? RedirectToAction(nameof(Index));
    }
}
