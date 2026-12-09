namespace BarberLoyalty.Web.Services;

// The shop that the work at hand is about. Queries on shop data only find the rows of this shop
// (see ApplicationDbContext). Which one it is depends on who asks: the shop an admin runs or the
// shop a customer joined (ShopAccess), or the shop of the code that was scanned (VisitService).
public interface ICurrentShop
{
    // Null while there is none. Queries then find no shop data at all.
    int? ShopId { get; }

    // Chooses the shop for the rest of this request.
    void Use(int shopId);
}

// One per request.
public sealed class CurrentShop : ICurrentShop
{
    public int? ShopId { get; private set; }

    public void Use(int shopId)
    {
        // One request is about one shop. Changing it halfway would mix the data of two.
        if (ShopId is { } current && current != shopId)
        {
            throw new InvalidOperationException($"This request is about shop {current}, not shop {shopId}.");
        }

        ShopId = shopId;
    }
}

public static class CurrentShopExtensions
{
    // For work that only makes sense for one shop.
    public static int Require(this ICurrentShop currentShop) =>
        currentShop.ShopId ?? throw new InvalidOperationException("There is no current shop.");
}
