namespace BarberLoyalty.Web.Data;

// A date on which no appointments can be made, whatever the opening hours say: a holiday.
public class ClosedDay
{
    public DateOnly Day { get; set; }
}
