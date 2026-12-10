using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Appointments;

// The rules of the agenda that need no database.
public class AgendaTests
{
    private static readonly DateOnly Day = new(2026, 6, 16);

    private static OpeningHours Hours(string opens, string closes, string? pause = null, string? resume = null) =>
        new()
        {
            Day = Day.DayOfWeek,
            Opens = Time(opens),
            Closes = Time(closes),
            BreakStarts = pause is null ? null : Time(pause),
            BreakEnds = resume is null ? null : Time(resume),
        };

    private static TimeOnly Time(string text) => TimeOnly.ParseExact(text, "HH:mm");

    private static string[] Written(IEnumerable<TimeOnly> times) => times.Select(time => time.ToString("HH:mm")).ToArray();

    [Fact]
    public void Appointments_follow_each_other_from_opening_to_closing_time()
    {
        Assert.Equal(["09:00", "09:30", "10:00", "10:30"], Written(Agenda.StartTimes(Hours("09:00", "11:00"), 30)));
    }

    [Fact]
    public void An_appointment_that_would_end_after_closing_time_is_not_offered()
    {
        Assert.Equal(["09:00", "09:45"], Written(Agenda.StartTimes(Hours("09:00", "11:00"), 45)));
    }

    [Fact]
    public void Nothing_runs_into_the_break_and_the_times_start_again_after_it()
    {
        var hours = Hours("09:00", "14:30", "11:00", "13:00");

        Assert.Equal(["09:00", "09:45", "13:00", "13:45"], Written(Agenda.StartTimes(hours, 45)));
    }

    [Fact]
    public void A_day_that_closes_late_does_not_run_past_midnight()
    {
        // 23:30 would end at midnight, after closing time.
        Assert.Equal(["22:00", "22:30", "23:00"], Written(Agenda.StartTimes(Hours("22:00", "23:59"), 30)));
    }

    [Fact]
    public void A_time_that_overlaps_an_appointment_is_not_free()
    {
        // Booked while appointments still took 45 minutes: 09:45 to 10:30.
        var booked = new Appointment { Day = Day, StartsAt = Time("09:45"), EndsAt = Time("10:30") };
        var otherDay = new Appointment { Day = Day.AddDays(1), StartsAt = Time("09:00"), EndsAt = Time("12:00") };

        var free = Agenda.FreeTimes(Day, Hours("09:00", "12:00"), 30, [booked, otherDay]);

        Assert.Equal(["09:00", "10:30", "11:00", "11:30"], Written(free));
    }

    [Theory]
    [InlineData("09:00", "18:00", null, null, true)]
    [InlineData("09:00", "18:00", "12:00", "13:00", true)]
    [InlineData("18:00", "09:00", null, null, false)]
    [InlineData("09:00", "09:00", null, null, false)]
    [InlineData("09:00", "18:00", "12:00", null, false)]
    [InlineData("09:00", "18:00", null, "13:00", false)]
    [InlineData("09:00", "18:00", "13:00", "12:00", false)]
    [InlineData("09:00", "18:00", "08:00", "12:00", false)]
    [InlineData("09:00", "18:00", "17:00", "19:00", false)]
    public void Opening_hours_have_to_make_sense(
        string opens, string closes, string? pause, string? resume, bool expected)
    {
        Assert.Equal(expected, Agenda.IsValid(Hours(opens, closes, pause, resume)));
    }

    [Theory]
    // Winter time: Brussels is one hour ahead of UTC.
    [InlineData("2026-01-15", "09:00", "2026-01-15T08:00:00+00:00")]
    // Summer time: two hours.
    [InlineData("2026-06-15", "09:00", "2026-06-15T07:00:00+00:00")]
    // The night the clocks go forward: 02:30 does not exist, and asking for it does not fail.
    [InlineData("2026-03-29", "02:30", "2026-03-29T01:30:00+00:00")]
    public void A_time_in_the_shop_is_a_moment_for_the_whole_world(string day, string time, string moment)
    {
        Assert.Equal(DateTimeOffset.Parse(moment), ShopCalendar.At(DateOnly.Parse(day), Time(time)));
    }
}
