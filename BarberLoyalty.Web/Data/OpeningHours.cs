namespace BarberLoyalty.Web.Data;

// When appointments can be made at a shop on one day of the week. A day without a row is closed.
public class OpeningHours : IShopData
{
    public int ShopId { get; set; }

    public DayOfWeek Day { get; set; }

    public TimeOnly Opens { get; set; }

    public TimeOnly Closes { get; set; }

    // The pause, for example for lunch. Both are filled in, or neither.
    public TimeOnly? BreakStarts { get; set; }

    public TimeOnly? BreakEnds { get; set; }
}
