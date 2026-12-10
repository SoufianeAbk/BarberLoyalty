using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Models;

// What the privacy policy fills in. Operator and OperatorEmail say who runs the platform, and
// are null when the settings do not. Shops are the ones that keep data about whoever reads the
// page: none for a visitor.
public sealed record PrivacyViewModel(
    string? Operator, string? OperatorEmail, IReadOnlyList<ShopContact> Shops);
