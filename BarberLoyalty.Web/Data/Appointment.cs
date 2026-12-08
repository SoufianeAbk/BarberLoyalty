using System.ComponentModel.DataAnnotations;

namespace BarberLoyalty.Web.Data;

// A time in the agenda of the one barber. Cancelling removes it.
public class Appointment
{
    public int Id { get; set; }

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
}
