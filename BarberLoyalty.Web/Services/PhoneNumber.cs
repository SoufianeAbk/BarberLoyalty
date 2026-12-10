using System.Text.RegularExpressions;
using BarberLoyalty.Web.Data;

namespace BarberLoyalty.Web.Services;

// A phone number as people write one: digits, maybe with a + in front, and spaces, dashes, dots,
// slashes or brackets in between. For example 03 123 45 67 or +32 (0)470 12.34.56.
public static partial class PhoneNumber
{
    [GeneratedRegex(@"^\+?[0-9 ().\/-]+$")]
    private static partial Regex Shape();

    public static bool IsValid(string phone) =>
        phone.Length <= Shop.MaxPhoneLength
        && Shape().IsMatch(phone)
        // Shorter is no phone number, and longer than 15 digits does not exist.
        && phone.Count(char.IsAsciiDigit) is >= 8 and <= 15;
}
