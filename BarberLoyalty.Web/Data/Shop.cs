using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Data;

// A barbershop on the platform. It has its own customers, its own loyalty program and its own
// agenda.
public class Shop
{
    // The shop that the app started with: everything from before there were shops belongs to it.
    public const int FirstId = 1;

    // What shop 1 is called until it gets the name from the settings (see FirstShop).
    public const string PlaceholderName = "Shop 1";

    // The number of points every shop starts with.
    public const int DefaultPointsNeeded = 7;

    public const int MaxNameLength = 100;

    public const int MaxContactEmailLength = 256;

    public int Id { get; set; }

    [MaxLength(MaxNameLength)]
    public required string Name { get; set; }

    [MaxLength(MaxContactEmailLength)]
    public string? ContactEmail { get; set; }

    // How many points fill a card. The visit after that is the free one.
    public int PointsNeeded { get; set; } = DefaultPointsNeeded;

    public DateTimeOffset CreatedAt { get; set; }
}
