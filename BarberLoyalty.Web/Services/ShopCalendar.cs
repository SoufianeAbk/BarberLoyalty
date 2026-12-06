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
}
