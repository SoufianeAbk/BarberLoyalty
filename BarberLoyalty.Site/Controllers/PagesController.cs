using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Site.Controllers;

// The pages with only text and pictures. Their addresses are in SitePages.
public sealed class PagesController(IOptions<SiteOptions> site) : Controller
{
    public IActionResult Home() => View();

    public IActionResult Features() => View();

    public IActionResult About() => View();

    public IActionResult Privacy() => View();

    // The bare address goes to the language of the browser.
    [HttpGet("/")]
    public IActionResult Start()
    {
        Response.Headers.Vary = "Accept-Language";
        Response.Headers.CacheControl = "no-cache";
        return Redirect(SitePages.Path(SitePages.Home));
    }

    // Every page in every language, for search engines.
    [HttpGet("/sitemap.xml")]
    public IActionResult Sitemap()
    {
        XNamespace map = "http://www.sitemaps.org/schemas/sitemap/0.9";
        XNamespace html = "http://www.w3.org/1999/xhtml";
        var root = site.Value.Address(Request);

        var document = new XElement(
            map + "urlset",
            new XAttribute(XNamespace.Xmlns + "xhtml", html),
            from page in SitePages.All
            from language in SiteLanguages.All
            select new XElement(
                map + "url",
                new XElement(map + "loc", root + SitePages.Path(page, language.Code)),
                from other in SiteLanguages.All
                select new XElement(
                    html + "link",
                    new XAttribute("rel", "alternate"),
                    new XAttribute("hreflang", other.Code),
                    new XAttribute("href", root + SitePages.Path(page, other.Code)))));

        return Content($"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n{document}", "application/xml", Encoding.UTF8);
    }

    [HttpGet("/robots.txt")]
    public IActionResult Robots() =>
        Content($"User-agent: *\nAllow: /\n\nSitemap: {site.Value.Address(Request)}/sitemap.xml\n", "text/plain", Encoding.UTF8);

    // An address that does not exist, or something that went wrong. For every kind of request.
    [Route("/error/{code:int?}")]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? code)
    {
        // Opened by hand, it is a page that does not exist.
        Response.StatusCode = code is >= 400 and < 600 ? code.Value : HttpContext.Features
            .Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>() is null ? 404 : 500;
        return View(Response.StatusCode);
    }
}
