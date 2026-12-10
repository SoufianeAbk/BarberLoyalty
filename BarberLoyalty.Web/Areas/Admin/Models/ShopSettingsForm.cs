namespace BarberLoyalty.Web.Areas.Admin.Models;

// The settings of a shop, as its barber types them.
public sealed class ShopSettingsForm
{
    public string? Name { get; set; }

    public string? ContactEmail { get; set; }

    public string? Address { get; set; }

    public string? Phone { get; set; }

    public int PointsNeeded { get; set; }

    public string? Reward { get; set; }
}
