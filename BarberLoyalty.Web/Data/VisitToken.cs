namespace BarberLoyalty.Web.Data;

// A single-use code that the admin screen shows for one visit. It holds no personal data.
public class VisitToken
{
    public int Id { get; set; }

    // The content of the QR code. Never a URL.
    public required string Code { get; set; }

    // Typed by the customer when the camera does not work.
    public required string BackupCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    // Set when a scan is accepted. A concurrency token, so that only one scan can set it.
    public DateTimeOffset? UsedAt { get; set; }
}
