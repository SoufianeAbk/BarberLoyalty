using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Platform.Models;

// The list of shops, with the form for a new one under it.
public sealed record ShopListViewModel(IReadOnlyList<ShopTotals> Shops, NewShopForm New);

public sealed class NewShopForm
{
    public string? Name { get; set; }

    public string? BarberEmail { get; set; }
}
