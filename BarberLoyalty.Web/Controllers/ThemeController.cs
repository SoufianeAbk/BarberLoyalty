using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Controllers;

// The button for light or dark in the header. js/theme.js changes the page at once and calls this
// in the background, so that nothing on screen is lost. Like the language, the choice is kept in a
// cookie on the phone or computer itself, and the privacy policy mentions it. The script could
// write that cookie alone, but an iPhone then forgets it after a week.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public class ThemeController : Controller
{
    [HttpPost]
    public IActionResult Set(string? theme, string? returnUrl)
    {
        if (!Themes.IsSupported(theme))
        {
            return BadRequest();
        }

        Response.Cookies.Append(
            Themes.CookieName,
            theme!,
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                // The script reads it before the page is drawn. It says nothing about anyone.
                HttpOnly = false,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps,
            });

        // Back to the page the button was on, and never to another website.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");
    }
}
