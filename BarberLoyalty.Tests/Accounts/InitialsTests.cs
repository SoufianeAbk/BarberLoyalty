using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Accounts;

// The letters in the round picture of a customer, a barber or a shop.
public class InitialsTests
{
    [Theory]
    [InlineData("Amir", "A")]
    [InlineData("anna de vries", "AV")]
    [InlineData("  Zoë   Élise ", "ZÉ")]
    [InlineData("😀 Smile", "😀S")]
    [InlineData("", "?")]
    [InlineData("   ", "?")]
    [InlineData(null, "?")]
    public void A_name_becomes_one_or_two_letters(string? name, string expected)
    {
        Assert.Equal(expected, Initials.Of(name));
    }
}
