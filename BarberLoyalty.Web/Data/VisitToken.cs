namespace BarberLoyalty.Web.Data;

// A single-use code that the admin screen of a shop shows for one visit. It holds no personal
// data.
public class VisitToken : IShopData
{
    public int Id { get; set; }

    // The shop that showed the code. A scan joins this shop and records the visit there.
    public int ShopId { get; set; }

    // The content of the QR code. Never a URL. Unique across all shops.
    public required string Code { get; set; }

    // Typed by the customer when the camera does not work. No two codes that can still be used
    // have the same one, whichever shop they are from.
    public required string BackupCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    // Set when a scan is accepted. A concurrency token, so that only one scan can set it.
    public DateTimeOffset? UsedAt { get; set; }
}
