using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web.Data;

// One line of the price list of a shop: something it does, and what that costs. Customers see the
// list when they book. It is only there to read: an appointment does not say what it is for.
public class PriceListItem : IShopData
{
    public const int MaxNameLength = 60;

    // In euros.
    public const decimal MaxPrice = 9999.99m;

    public int Id { get; set; }

    public int ShopId { get; set; }

    [MaxLength(MaxNameLength)]
    public required string Name { get; set; }

    [Precision(6, 2)]
    public decimal Price { get; set; }
}
