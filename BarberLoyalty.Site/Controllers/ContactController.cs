using BarberLoyalty.Site.Models;
using BarberLoyalty.Site.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Site.Controllers;

// The contact page. A message is mailed and not kept: the website has nowhere to store it.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ContactController(
    IContactMailer mailer, ContactLimiter limiter, IStringLocalizer<SiteTexts> L) : Controller
{
    // The same address shows the form and takes it.
    [AcceptVerbs("GET", "HEAD", "POST")]
    public async Task<IActionResult> Contact(ContactForm form, bool sent = false)
    {
        if (!HttpMethods.IsPost(Request.Method))
        {
            // Nothing in the address may fill in the form.
            ModelState.Clear();
            ViewData["Sent"] = sent;
            return View(new ContactForm());
        }

        var thanks = $"{SitePages.Path(SitePages.Contact)}?sent=true";

        // A program that fills in every field gets the same answer, and nothing is sent.
        if (!string.IsNullOrEmpty(form.Website))
        {
            return LocalRedirect(thanks);
        }

        if (!ModelState.IsValid)
        {
            return View(form);
        }

        if (!limiter.TryUse(HttpContext.Connection.RemoteIpAddress))
        {
            ModelState.AddModelError("", L["TooManyMessages"]);
            return View(form);
        }

        var message = new ContactMessage(
            form.Name!.Trim(),
            string.IsNullOrWhiteSpace(form.Shop) ? null : form.Shop.Trim(),
            form.Email!.Trim(),
            form.Message!.Trim());
        if (!await mailer.SendAsync(message))
        {
            ModelState.AddModelError("", L["SendFailed"]);
            return View(form);
        }

        return LocalRedirect(thanks);
    }
}
