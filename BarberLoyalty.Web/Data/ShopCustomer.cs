namespace BarberLoyalty.Web.Data;

// A customer who joined a shop, which gives them a card there. Their first scan at the shop makes
// it. A shop only sees the customers who joined it.
public class ShopCustomer : IShopData
{
    public int ShopId { get; set; }

    public required string CustomerId { get; set; }

    public DateTimeOffset JoinedAt { get; set; }

    // Goes up with every visit and manual change on the card. Two of them at the same moment cannot
    // both build on the same points: the database refuses the second one, which is then worked out
    // again.
    public int CardVersion { get; set; }
}
