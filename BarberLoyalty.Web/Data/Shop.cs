using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Data;

// A barbershop on the platform. It has its own customers, its own loyalty program and its own
// agenda.
public class Shop
{
    // The shop that the app started with: everything from before there were shops belongs to it.
    public const int FirstId = 1;

    // What shop 1 is called until its barber gives it a name.
    public const string PlaceholderName = "Shop 1";

    // The number of points every shop starts with.
    public const int DefaultPointsNeeded = 7;

    // What a barber can choose: from a free visit every other time to a card of 20 stamps.
    public const int MinPointsNeeded = 1;

    public const int MaxPointsNeeded = 20;

    public const int MaxNameLength = 100;

    public const int MaxContactEmailLength = 256;

    public const int MaxRewardLength = 100;

    public const int MaxAddressLength = 200;

    public const int MaxPhoneLength = 30;

    // How long a shop that stopped using the platform is kept before the platform admin deletes
    // it. The privacy policy and the agreement with each shop say so.
    public const int DaysKeptAfterStopping = 30;

    public int Id { get; set; }

    [MaxLength(MaxNameLength)]
    public required string Name { get; set; }

    [MaxLength(MaxContactEmailLength)]
    public string? ContactEmail { get; set; }

    // Where the shop is and its phone number. Null when it never said, as for a shop that the
    // platform admin added by hand.
    [MaxLength(MaxAddressLength)]
    public string? Address { get; set; }

    [MaxLength(MaxPhoneLength)]
    public string? Phone { get; set; }

    // How many points fill a card. The visit after that is the free one.
    public int PointsNeeded { get; set; } = DefaultPointsNeeded;

    // What the free visit gives, in the barber's own words. Null for the usual free haircut and
    // gift, which the app says in the language of whoever reads it (see Rewards).
    [MaxLength(MaxRewardLength)]
    public string? Reward { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    // Set while the platform admin has switched the shop off: its barbers have no access, and
    // customers cannot scan or book there. Everything is kept, so switching it on again brings it
    // back. Only a shop that is off can be deleted. In a query, ask for DisabledAt: the property
    // below only exists in the app.
    public DateTimeOffset? DisabledAt { get; set; }

    public bool IsDisabled => DisabledAt is not null;
}
