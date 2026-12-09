namespace BarberLoyalty.Web.Data;

// One accepted scan. Refused scans are not stored.
public class Visit : IShopData
{
    public int Id { get; set; }

    public int ShopId { get; set; }

    public required string CustomerId { get; set; }

    public DateTimeOffset VisitedAt { get; set; }

    // The calendar day in Europe/Brussels. The database allows one visit per customer per shop per day.
    public DateOnly Day { get; set; }

    // The code that was scanned. The database allows one visit per code.
    public int VisitTokenId { get; set; }
}
