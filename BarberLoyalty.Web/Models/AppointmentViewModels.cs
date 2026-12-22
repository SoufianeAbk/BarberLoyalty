using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Models;

// Barber is who the appointment is with, when the shop lists its barbers.
public sealed record UpcomingAppointment(Appointment Appointment, bool CanCancel, string? Barber = null);

// What a customer has and what they can choose. Selected is the day whose times are shown.
// PrivateVisit is true while the customer is choosing a time for a visit at home, where the
// barber comes to them. Barbers are those to choose from, when there is more than one, and
// BarberId the one chosen: null for no preference. Minutes is how long an appointment takes.
public sealed record AppointmentsViewModel(
    IReadOnlyList<UpcomingAppointment> Upcoming,
    IReadOnlyList<BookableDay> Days,
    BookableDay? Selected,
    bool AtLimit,
    bool PrivateVisit,
    IReadOnlyList<Barber> Barbers,
    int? BarberId,
    int Minutes)
{
    // What the address says for no preference, once the customer has said so. Without any barber in
    // the address they still have to choose. No barber has this number.
    public const int AnyBarber = 0;

    // True while the customer still has to say with whom: the step before the days and times.
    public bool ChoosingBarber { get; init; }

    public DateOnly Today { get; init; }

    // What the shop does and what that costs, to read while booking. Empty when it lists nothing.
    public IReadOnlyList<PriceListItem> Prices { get; init; } = [];

    // The first free time of each barber, by their number. Only filled while choosing one.
    public IReadOnlyDictionary<int, FirstFreeTime> FirstFree { get; init; } =
        new Dictionary<int, FirstFreeTime>();

    // The appointment that was made a moment ago, to show as a ticket.
    public UpcomingAppointment? JustBooked { get; init; }

    // The barber as a link to the next step names them. Null in a shop without a choice, and as long
    // as the customer has not chosen.
    public int? BarberRoute => Barbers.Count > 0 && !ChoosingBarber ? BarberId ?? AnyBarber : null;
}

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
    string? Barber = null)
{
    // The barber as a link back to the times names them. Null in a shop without a choice.
    public int? BarberRoute => CanChoose ? BarberId ?? AppointmentsViewModel.AnyBarber : null;
}
