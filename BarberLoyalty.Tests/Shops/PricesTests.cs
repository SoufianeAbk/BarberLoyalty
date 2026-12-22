using System.Globalization;
using BarberLoyalty.Tests.Helpers;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Shops;

public class PricesTests
{
    [Theory]
    [InlineData("20", "20")]
    [InlineData(" 20 ", "20")]
    [InlineData("20,5", "20.5")]
    [InlineData("20,50", "20.5")]
    [InlineData("20.05", "20.05")]
    [InlineData("€ 12,95", "12.95")]
    [InlineData("12,95 €", "12.95")]
    [InlineData("12,95\u00A0€", "12.95")]
    [InlineData("0,50", "0.5")]
    [InlineData("9999,99", "9999.99")]
    public void A_price_is_read_with_a_comma_or_a_point(string typed, string price)
    {
        // The language of the app makes no difference.
        foreach (var language in new[] { "en", "nl", "fr" })
        {
            using var spoken = new SpokenLanguage(language);
            Assert.Equal(decimal.Parse(price, CultureInfo.InvariantCulture), Prices.Read(typed));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("0,00")]
    [InlineData("-5")]
    [InlineData("10000")]
    // A thousand, or one euro? Better to ask.
    [InlineData("1.000")]
    [InlineData("1.000,00")]
    [InlineData("20,")]
    [InlineData("1e3")]
    [InlineData("twintig")]
    [InlineData("20 30")]
    [InlineData("٢٠")]
    public void Anything_else_is_no_price(string? typed) => Assert.Null(Prices.Read(typed));

    [Theory]
    [InlineData("en", "20", "20.50")]
    [InlineData("nl", "20", "20,50")]
    [InlineData("fr", "20", "20,50")]
    public void Cents_are_shown_when_there_are_any_and_can_be_read_again(string language, string whole, string half)
    {
        using var spoken = new SpokenLanguage(language);

        Assert.Equal(whole, Prices.Number(20.00m));
        Assert.Equal(half, Prices.Number(20.5m));
        Assert.Equal(20.5m, Prices.Read(Prices.Number(20.5m)));
    }
}
