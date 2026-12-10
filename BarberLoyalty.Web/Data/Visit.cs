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

    // What this visit did to the card, as it was worked out then: whether it was the free one, the
    // points the card had after it, and how many filled a card at the shop at that time.
    public bool IsFreeVisit { get; set; }

    public int PointsAfter { get; set; }

    public int PointsNeeded { get; set; }
}
