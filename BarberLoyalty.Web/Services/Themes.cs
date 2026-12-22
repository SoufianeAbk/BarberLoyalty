namespace BarberLoyalty.Web.Services;

// Dark (black and red) or light (white and red). The app opens in the dark for everyone, whatever
// the phone or tablet is set to, and turns light only when someone presses the button in the
// header. The colours themselves are in css/site.css.
public static class Themes
{
    public const string Light = "light";
    public const string Dark = "dark";

    // The cookie that holds the choice. js/theme.js reads it too.
    public const string CookieName = "theme";

    public static bool IsSupported(string? theme) => theme is Light or Dark;

    // What was chosen with the button, and dark until then.
    public static string Of(HttpRequest request) =>
        request.Cookies[CookieName] is { } theme && IsSupported(theme) ? theme : Dark;
}
