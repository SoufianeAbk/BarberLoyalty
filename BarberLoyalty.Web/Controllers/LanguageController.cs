using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web.Controllers;

// The language switch in the footer. The choice is kept in a cookie on the phone or computer
// itself, not in the account. The privacy policy mentions that cookie.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public class LanguageController : Controller
{
    [HttpPost]
    public IActionResult Set(string? language, string? returnUrl)
    {
        if (!Languages.IsSupported(language))
        {
            return BadRequest();
        }

        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(language!)),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps,
            });

        // Back to the page the switch was on, and never to another website.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Home");
    }
}
