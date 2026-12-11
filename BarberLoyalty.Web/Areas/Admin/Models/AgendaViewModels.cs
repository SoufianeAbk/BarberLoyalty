using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Admin.Models;

// One day of the agenda. IsSetUp is false until the opening hours have been saved once with at
// least one open day.
public sealed record AgendaViewModel(AgendaDay Day, DateOnly Today, bool IsSetUp);

// The lines of a day, or those of one barber.
public sealed record AgendaList(DateOnly Day, IReadOnlyList<AgendaEntry> Entries);

// The page where a barber is changed: who it is, when they are away, and how many appointments
// are still to come on days they are not there.
public sealed record BarberViewModel(Barber Barber, IReadOnlyList<BarberLeave> Leave, int AppointmentsWhileAway);

// The opening hours as the form shows them: all seven days, Monday first.
public sealed class OpeningHoursForm
{
    private static readonly DayOfWeek[] Week =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    public int Minutes { get; set; } = Agenda.DefaultLength;

    public List<DayHoursForm> Days { get; set; } = [];

    public static OpeningHoursForm From(Schedule schedule) => new()
    {
        Minutes = schedule.Minutes,
        Days = Week.Select(day => DayHoursForm.From(day, schedule.Week.GetValueOrDefault(day))).ToList(),
    };
}

public sealed class DayHoursForm
{
    public DayOfWeek Day { get; set; }

    public bool Open { get; set; }

    public TimeOnly? Opens { get; set; }

    public TimeOnly? Closes { get; set; }

    public TimeOnly? BreakStarts { get; set; }

    public TimeOnly? BreakEnds { get; set; }

    // A closed day is filled in with usual hours, so that opening it takes one tick.
    public static DayHoursForm From(DayOfWeek day, OpeningHours? hours) => new()
    {
        Day = day,
        Open = hours is not null,
        Opens = hours?.Opens ?? Agenda.UsualOpens,
        Closes = hours?.Closes ?? Agenda.UsualCloses,
        BreakStarts = hours?.BreakStarts,
        BreakEnds = hours?.BreakEnds,
    };

    // Null while the opening or closing time is missing.
    public OpeningHours? ToOpeningHours() =>
        Opens is { } opens && Closes is { } closes
            ? new OpeningHours
            {
                Day = Day,
                Opens = opens,
                Closes = closes,
                BreakStarts = BreakStarts,
                BreakEnds = BreakEnds,
            }
            : null;
}
