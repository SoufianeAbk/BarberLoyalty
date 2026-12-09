namespace BarberLoyalty.Web.Data;

// A row that belongs to one shop. Queries only find the rows of the current shop (see
// ApplicationDbContext).
public interface IShopData
{
    int ShopId { get; set; }
}
