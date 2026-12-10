using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Web.Areas.Platform.Models;

// The list of shops: above it the barbershops that wait for approval, under it the form to add
// one by hand.
public sealed record ShopListViewModel(
    IReadOnlyList<ShopTotals> Shops, NewShopForm New, IReadOnlyList<OpenShopRequest> Requests);

public sealed class NewShopForm
{
    public string? Name { get; set; }

    public string? BarberEmail { get; set; }
}
