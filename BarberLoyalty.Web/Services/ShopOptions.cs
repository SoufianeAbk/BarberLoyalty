namespace BarberLoyalty.Web.Services;

// The "Shop" section of the settings: who the shop is, for the privacy policy.
// Both are optional. Without them the policy sends people to the barber in the shop.
// Keep them out of the code: they are settings (user secrets locally, app settings in Azure).
public sealed class ShopOptions
{
    // The name of the barbershop.
    public string? Name { get; set; }

    // Where customers can send questions about their data.
    public string? ContactEmail { get; set; }
}
