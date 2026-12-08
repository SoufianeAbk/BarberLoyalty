using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Models;

public sealed record UpcomingAppointment(Appointment Appointment, bool CanCancel);

// What a customer has and what they can choose. Selected is the day whose times are shown.
public sealed record AppointmentsViewModel(
    IReadOnlyList<UpcomingAppointment> Upcoming,
    IReadOnlyList<BookableDay> Days,
    BookableDay? Selected,
    bool AtLimit);

// A time to confirm before it is booked.
public sealed record ChosenTimeViewModel(DateOnly Day, TimeOnly Time, int Minutes);
