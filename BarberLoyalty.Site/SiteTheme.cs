using Microsoft.AspNetCore.Mvc.Filters;

namespace BarberLoyalty.Site;

// Light or dark. The button writes the choice in a cookie (js/theme.js), and until someone presses
// it the website follows the device.
public static class SiteTheme
{
    public const string Cookie = "theme";

    // Null when nothing was chosen.
    public static string? Chosen(HttpRequest request) => request.Cookies[Cookie] is "light" or "dark"
        ? request.Cookies[Cookie]
        : null;
}

// An iPhone keeps a cookie from a script for a week only. Every page writes it again from the
// server, so that the choice stays until a year after the last visit.
public sealed class KeepThemeFilter : IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        var request = context.HttpContext.Request;
        if (SiteTheme.Chosen(request) is { } theme)
        {
            context.HttpContext.Response.Cookies.Append(SiteTheme.Cookie, theme, new CookieOptions
            {
                MaxAge = TimeSpan.FromDays(365),
                Path = "/",
                SameSite = SameSiteMode.Lax,
                Secure = request.IsHttps,
                HttpOnly = false,
                IsEssential = true,
            });
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
