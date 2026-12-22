namespace BarberLoyalty.Web.Services;

// Light (white and red) or dark (black and red). Until someone presses the button in the header,
// the app does what the phone or tablet does. The colours themselves are in css/site.css.
public static class Themes
{
    public const string Light = "light";
    public const string Dark = "dark";

    // The cookie that holds the choice. js/theme.js reads it too.
    public const string CookieName = "theme";

    public static bool IsSupported(string? theme) => theme is Light or Dark;

    // What was chosen with the button, or null to follow the phone.
    public static string? Chosen(HttpRequest request) =>
        request.Cookies[CookieName] is { } theme && IsSupported(theme) ? theme : null;
}
