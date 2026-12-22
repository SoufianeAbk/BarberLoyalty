namespace BarberLoyalty.Site.Models;

// A picture of the app on a phone or a tablet. There is one in every language, light and dark:
// wwwroot/images/app/{picture}-{language}-{light|dark}.webp.
public sealed record Device(string Picture, string Alt, string Look = "")
{
    public bool IsPhone => Picture.StartsWith("phone-", StringComparison.Ordinal);

    public (int Width, int Height) Size => IsPhone ? (585, 1266) : (1475, 1025);
}
