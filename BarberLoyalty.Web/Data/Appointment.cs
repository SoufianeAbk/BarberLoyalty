using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Data;

// A time in the agenda of a shop, with one of its barbers. Cancelling removes it.
public class Appointment : IShopData
{
    public int Id { get; set; }

    public int ShopId { get; set; }

    // Whose agenda it is in. Null while the shop lists no barbers and has one agenda.
    public int? BarberId { get; set; }

    // Null when the shop keeps the time for itself, for example for someone who walks in.
    public string? CustomerId { get; set; }

    // Day and times as the clock in the shop shows them (Europe/Brussels).
    public DateOnly Day { get; set; }

    public TimeOnly StartsAt { get; set; }

    public TimeOnly EndsAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    // The language the customer booked in, so that every email about it is in that language,
    // also one that follows from something the barber does.
    [MaxLength(8)]
    public string? Language { get; set; }

    public const int MaxAddressLength = 200;

    // For a private visit: the address of the customer, where the barber goes. Null when the
    // customer comes to the shop. Removed with the appointment and with the account.
    [MaxLength(MaxAddressLength)]
    public string? HomeAddress { get; set; }

    public bool IsPrivateVisit => HomeAddress is not null;
}
