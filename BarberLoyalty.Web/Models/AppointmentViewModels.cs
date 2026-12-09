using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Models;

public sealed record UpcomingAppointment(Appointment Appointment, bool CanCancel);

// What a customer has and what they can choose. Selected is the day whose times are shown.
// PrivateVisit is true while the customer is choosing a time for a visit at home, where the
// barber comes to them.
public sealed record AppointmentsViewModel(
    IReadOnlyList<UpcomingAppointment> Upcoming,
    IReadOnlyList<BookableDay> Days,
    BookableDay? Selected,
    bool AtLimit,
    bool PrivateVisit);

// A time to confirm before it is booked. For a private visit the customer also gives the address,
// which stays filled in when it has to be asked again.
public sealed record ChosenTimeViewModel(
    DateOnly Day, TimeOnly Time, int Minutes, bool PrivateVisit = false, string? Address = null);
