using System.Globalization;
using System.Text.RegularExpressions;
using BarberLoyalty.Web.Data;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Services;

// A price in euros, as a barber types it and as a customer reads it.
public static partial class Prices
{
    // "20", "20,5" and "20.50", with or without a euro sign. With a comma or a point, whatever the
    // language of the app is. Three digits after it could mean a thousand, so that is refused.
    [GeneratedRegex(@"^€?\s*(?<euros>[0-9]{1,4})(?:[.,](?<cents>[0-9]{1,2}))?\s*€?$")]
    private static partial Regex Typed();

    // Null when it is not a price, or nothing at all.
    public static decimal? Read(string? typed)
    {
        var match = Typed().Match(typed?.Trim() ?? "");
        if (!match.Success)
        {
            return null;
        }

        var euros = int.Parse(match.Groups["euros"].Value, CultureInfo.InvariantCulture);
        // One digit is tenths: 20,5 is 20 euros and 50 cents.
        var cents = int.Parse(match.Groups["cents"].Value.PadRight(2, '0'), CultureInfo.InvariantCulture);
        var price = euros + (cents / 100m);
        return price is > 0 and <= PriceListItem.MaxPrice ? price : null;
    }

    // Without the euro sign, as in a field to type in. Cents only when there are any.
    public static string Number(decimal price) =>
        price.ToString(price == decimal.Truncate(price) ? "0" : "0.00", CultureInfo.CurrentCulture);

    public static string Show(decimal price, IStringLocalizer L) => L["PriceInEuros", Number(price)].Value;
}
