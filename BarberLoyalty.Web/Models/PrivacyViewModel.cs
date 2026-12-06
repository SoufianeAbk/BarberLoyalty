namespace BarberLoyalty.Web.Models;

// What the privacy policy says about the shop. Both are null when the shop did not set them.
public sealed record PrivacyViewModel(string? ShopName, string? ContactEmail);
