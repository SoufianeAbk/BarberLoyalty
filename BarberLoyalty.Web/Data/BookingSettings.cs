namespace BarberLoyalty.Web.Data;

// How the agenda of a shop works. A shop has at most one row, which its barber makes by saving
// the opening hours.
public class BookingSettings : IShopData
{
    public int ShopId { get; set; }

    // How long one appointment takes.
    public int AppointmentMinutes { get; set; }
}
