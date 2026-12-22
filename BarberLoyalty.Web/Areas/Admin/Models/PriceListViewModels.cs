using BarberLoyalty.Web.Data;

namespace BarberLoyalty.Web.Areas.Admin.Models;

// One line of the price list as the barber types it. The price is text, because a comma and a
// point are both fine (see Prices).
public sealed class PriceForm
{
    public string? Name { get; set; }

    public string? Price { get; set; }
}

// The list, and the line that is being added: empty, or what was typed when something is wrong
// with it.
public sealed record PriceListViewModel(IReadOnlyList<PriceListItem> Items, PriceForm New);

// One line of the list, to change or remove.
public sealed record PriceViewModel(int Id, PriceForm Form);
