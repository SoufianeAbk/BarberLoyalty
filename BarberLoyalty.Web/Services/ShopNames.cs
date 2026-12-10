using BarberLoyalty.Web.Data;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Services;

// The name of a shop as people read it.
public static class ShopNames
{
    // Shop 1 has no name of its own until its barber gives it one: until then it goes by the name
    // of the app.
    public static string Shown(string name, IStringLocalizer<SharedResource> texts) =>
        string.IsNullOrWhiteSpace(name) || name == Shop.PlaceholderName ? texts["AppName"].Value : name.Trim();
}
