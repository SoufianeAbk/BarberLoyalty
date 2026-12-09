namespace BarberLoyalty.Web.Data;

// A date on which no appointments can be made at a shop, whatever the opening hours say: a
// holiday.
public class ClosedDay : IShopData
{
    public int ShopId { get; set; }

    public DateOnly Day { get; set; }
}
