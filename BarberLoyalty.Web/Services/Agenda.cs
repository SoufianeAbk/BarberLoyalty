using BarberLoyalty.Web.Data;

namespace BarberLoyalty.Web.Services;

// The rules of the agenda that need no database: which times a day has, and what customers can
// still choose.
public static class Agenda
{
    // Customers can book from an hour ahead, up to four weeks ahead, and have two appointments
    // waiting at the most.
    public static readonly TimeSpan ShortestNotice = TimeSpan.FromHours(1);
    public const int DaysAhead = 28;
    public const int MaxUpcoming = 2;

    // What the barber can choose from for the length of an appointment, in minutes.
    public static readonly IReadOnlyList<int> Lengths = [15, 20, 30, 45, 60];
    public const int DefaultLength = 30;

    // Where the parts of a day start, in which the free times are shown together.
    public static readonly TimeOnly AfternoonStarts = new(12, 0);
    public static readonly TimeOnly EveningStarts = new(18, 0);

    // The usual opening hours of the shop, every day of the week: they are what a new database starts
    // with (see the migration SetUsualOpeningHours) and what the form fills in for a closed day.
    public static readonly TimeOnly UsualOpens = new(10, 0);
    public static readonly TimeOnly UsualCloses = new(21, 0);

    // The start times of one day. An appointment has to fit before the break or before closing
    // time, and after the break the times start again.
    public static IReadOnlyList<TimeOnly> StartTimes(OpeningHours hours, int minutes)
    {
        var parts = hours is { BreakStarts: { } pause, BreakEnds: { } resume }
            ? new[] { (From: hours.Opens, To: pause), (From: resume, To: hours.Closes) }
            : [(From: hours.Opens, To: hours.Closes)];

        var times = new List<TimeOnly>();
        var length = TimeSpan.FromMinutes(minutes);
        foreach (var (from, to) in parts)
        {
            // As durations, because a time of day wraps around at midnight.
            for (var start = from.ToTimeSpan(); start + length <= to.ToTimeSpan(); start += length)
            {
                times.Add(TimeOnly.FromTimeSpan(start));
            }
        }

        return times;
    }

    // The start times of a day that no appointment is using yet.
    public static IReadOnlyList<TimeOnly> FreeTimes(
        DateOnly day, OpeningHours hours, int minutes, IEnumerable<Appointment> taken)
    {
        var busy = taken.Where(appointment => appointment.Day == day).ToList();

        // Not only the same start: the length or the hours may have changed since.
        return StartTimes(hours, minutes)
            .Where(start => !busy.Any(appointment =>
                appointment.StartsAt < start.AddMinutes(minutes) && start < appointment.EndsAt))
            .ToList();
    }

    // Whether a barber is there on a day: not one of their days off, and not while they are away.
    public static bool IsWorking(Barber barber, DateOnly day, IEnumerable<BarberLeave> leave) =>
        !barber.HasDayOff(day.DayOfWeek)
        && !leave.Any(away => away.BarberId == barber.Id && away.Covers(day));

    // Opening hours that make sense: closing after opening, and a break within them or none.
    public static bool IsValid(OpeningHours hours) =>
        hours.Opens < hours.Closes
        && (hours.BreakStarts, hours.BreakEnds) switch
        {
            (null, null) => true,
            ({ } start, { } end) => hours.Opens <= start && start < end && end <= hours.Closes,
            _ => false,
        };
}
