using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Appointments;

// The address of a private visit, as a customer may type it.
public class HomeAddressTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   \t\n ", null)]
    [InlineData("Kerkstraat 1, 9000 Gent", "Kerkstraat 1, 9000 Gent")]
    [InlineData("  Kerkstraat   1,\r\n9000\tGent  ", "Kerkstraat 1, 9000 Gent")]
    [InlineData("Kerk\u0000straat 1", "Kerkstraat 1")]
    public void An_address_is_one_tidy_line_or_nothing(string? typed, string? expected) =>
        Assert.Equal(expected, HomeAddress.Clean(typed));

    [Fact]
    public void An_address_may_be_as_long_as_the_database_allows_and_not_longer()
    {
        Assert.Equal(200, Appointment.MaxAddressLength);
        Assert.NotNull(HomeAddress.Clean(new string('a', Appointment.MaxAddressLength)));
        Assert.Null(HomeAddress.Clean(new string('a', Appointment.MaxAddressLength + 1)));
    }

    // The length is that of the tidy line: spaces that are taken out do not count.
    [Fact]
    public void Spaces_that_are_taken_out_do_not_count_towards_the_length()
    {
        var padded = new string(' ', 50) + new string('a', Appointment.MaxAddressLength) + new string(' ', 50);

        Assert.Equal(new string('a', Appointment.MaxAddressLength), HomeAddress.Clean(padded));
    }
}
