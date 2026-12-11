using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Models;

// Barber is who the appointment is with, when the shop lists its barbers.
public sealed record UpcomingAppointment(Appointment Appointment, bool CanCancel, string? Barber = null);

// What a customer has and what they can choose. Selected is the day whose times are shown.
// PrivateVisit is true while the customer is choosing a time for a visit at home, where the
// barber comes to them. Barbers are those to choose from, when there is more than one, and
// BarberId the one chosen: null for no preference.
public sealed record AppointmentsViewModel(
    IReadOnlyList<UpcomingAppointment> Upcoming,
    IReadOnlyList<BookableDay> Days,
    BookableDay? Selected,
    bool AtLimit,
    bool PrivateVisit,
    IReadOnlyList<Barber> Barbers,
    int? BarberId);

// A time to confirm before it is booked. For a private visit the customer also gives the address,
// which stays filled in when it has to be asked again. CanChoose says whether the shop has more
// than one barber; BarberId and Barber are the one the customer chose, if they did.
public sealed record ChosenTimeViewModel(
    DateOnly Day,
    TimeOnly Time,
    int Minutes,
    bool PrivateVisit = false,
    string? Address = null,
    bool CanChoose = false,
    int? BarberId = null,
    string? Barber = null);
