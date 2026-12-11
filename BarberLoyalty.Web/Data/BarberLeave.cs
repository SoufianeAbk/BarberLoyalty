namespace BarberLoyalty.Web.Data;

// Days on which a barber is away, such as a holiday: from FirstDay up to and including LastDay.
public class BarberLeave : IShopData
{
    public int Id { get; set; }

    public int ShopId { get; set; }

    public int BarberId { get; set; }

    public DateOnly FirstDay { get; set; }

    public DateOnly LastDay { get; set; }

    public bool Covers(DateOnly day) => FirstDay <= day && day <= LastDay;
}
