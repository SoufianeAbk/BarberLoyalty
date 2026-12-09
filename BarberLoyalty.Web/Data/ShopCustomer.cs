namespace BarberLoyalty.Web.Data;

// A customer who joined a shop, which gives them a card there. Their first scan at the shop makes
// it. A shop only sees the customers who joined it.
public class ShopCustomer : IShopData
{
    public int ShopId { get; set; }

    public required string CustomerId { get; set; }

    public DateTimeOffset JoinedAt { get; set; }
}
