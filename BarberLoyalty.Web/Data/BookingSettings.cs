namespace BarberLoyalty.Web.Data;

// How the agenda works. There is one row, which the barber makes by saving the opening hours.
public class BookingSettings
{
    public const int TheOnlyId = 1;

    public int Id { get; set; } = TheOnlyId;

    // How long one appointment takes.
    public int AppointmentMinutes { get; set; }
}
