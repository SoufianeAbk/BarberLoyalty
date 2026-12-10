namespace BarberLoyalty.Web.Data;

// A change the admin made by hand. Every change is kept, so it is the log of manual changes.
public class PointAdjustment : IShopData
{
    public int Id { get; set; }

    public int ShopId { get; set; }

    public required string CustomerId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public PointAdjustmentKind Kind { get; set; }

    // Correction: the number of points added (negative: removed).
    // PaperCard: the number of points the card was set to.
    public int Value { get; set; }

    // The points the card had after this change, and how many filled a card at the shop at that
    // time.
    public int PointsAfter { get; set; }

    public int PointsNeeded { get; set; }
}

public enum PointAdjustmentKind
{
    // Fixes a mistake.
    Correction = 1,

    // Moves the points of a paper card into the app.
    PaperCard = 2,
}
