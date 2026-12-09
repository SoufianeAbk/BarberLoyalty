using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Data;

// Someone who runs a shop, known by email address, so that an invitation works before that person
// has an account. It is read on every request: removing the row ends their access at once.
public class ShopAdmin
{
    public int ShopId { get; set; }

    // Normalized the way Identity normalizes addresses.
    [MaxLength(256)]
    public required string NormalizedEmail { get; set; }
}
