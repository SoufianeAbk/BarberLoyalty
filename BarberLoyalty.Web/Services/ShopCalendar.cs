namespace BarberLoyalty.Web.Services;

// The shop is in Belgium: "one visit per day" means a calendar day there,
// whatever the time zone of the server or the phone.
public static class ShopCalendar
{
    private static readonly TimeZoneInfo Brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");

    public static DateOnly DayOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(InShopTime(instant).DateTime);

    // The same moment as the clock in the shop shows it.
    public static DateTimeOffset InShopTime(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Brussels);

    // The moment at which the clock in the shop shows this day and time.
    public static DateTimeOffset At(DateOnly day, TimeOnly time)
    {
        var clock = day.ToDateTime(time);
        return new DateTimeOffset(clock, Brussels.GetUtcOffset(clock));
    }
}
