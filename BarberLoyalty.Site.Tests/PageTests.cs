using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BarberLoyalty.Site;

namespace BarberLoyalty.Site.Tests;

public sealed class PageTests(RunningSite site) : IClassFixture<RunningSite>
{
    [Theory]
    [MemberData(nameof(RunningSite.Pages), MemberType = typeof(RunningSite))]
    public async Task Every_page_opens_in_the_language_of_its_address(string address, string language)
    {
        // The address decides, not the browser.
        var page = await site.NewBrowser(language == "nl" ? "fr" : "nl").ReadPageAsync(address);

        Assert.Contains($"<html lang=\"{language}\"", page);
        Assert.Single(Regex.Matches(page, "<h1"));
        Assert.Matches("<title>[^<]*Barber Loyalty[^<]*</title>", page);
        Assert.Matches("<meta name=\"description\" content=\"[^\"]{20,}\"", page);
        Assert.Contains($"hreflang=\"{language}\" lang=\"{language}\"", page);
    }

    [Theory]
    [MemberData(nameof(RunningSite.Pages), MemberType = typeof(RunningSite))]
    public async Task Every_page_works_with_only_files_of_the_website(string address, string language)
    {
        _ = language;
        using var answer = await site.NewBrowser().GetAsync(address);
        var page = await answer.Content.ReadAsStringAsync();

        // The browser refuses these because of the policy, so a page may not need them.
        Assert.DoesNotMatch("<style|\\sstyle=|<script(?![^>]*\\ssrc=)|\\son[a-z]+=\"", page);
        Assert.DoesNotMatch("(src|srcset)=\"(https?:)?//", page);

        var policy = Assert.Single(answer.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", policy);
        Assert.DoesNotContain("unsafe", policy);
        Assert.DoesNotContain("localhost", policy);
        Assert.Equal("nosniff", Assert.Single(answer.Headers.GetValues("X-Content-Type-Options")));
    }

    [Theory]
    [MemberData(nameof(RunningSite.Pages), MemberType = typeof(RunningSite))]
    public async Task Every_file_and_every_page_a_page_points_to_exists(string address, string language)
    {
        _ = language;
        var browser = site.NewBrowser();
        var page = await browser.ReadPageAsync(address);

        var targets = Regex.Matches(page, "(?:href|src)=\"(/[^\"#]*)").Select(match => match.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(targets);
        foreach (var target in targets)
        {
            using var answer = await browser.GetAsync(target);
            Assert.True(answer.StatusCode == HttpStatusCode.OK, $"{address} points to {target}: {answer.StatusCode}");
        }
    }

    [Theory]
    [InlineData("nl-BE,nl;q=0.9,en;q=0.5", "/nl")]
    [InlineData("fr-BE", "/fr")]
    [InlineData("en-US", "/en")]
    [InlineData("de-DE", "/en")]
    [InlineData(null, "/en")]
    public async Task The_bare_address_goes_to_the_language_of_the_browser(string? languages, string expected)
    {
        using var answer = await site.NewBrowser(languages).GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal(expected, answer.Headers.Location?.ToString());
        Assert.Contains("Accept-Language", answer.Headers.Vary);
    }

    [Fact]
    public async Task The_language_switch_stays_on_the_same_page()
    {
        var page = await site.NewBrowser().ReadPageAsync("/nl/functies");

        Assert.Contains("href=\"/nl/functies\" hreflang=\"nl\"", page);
        Assert.Contains("href=\"/fr/fonctionnalites\" hreflang=\"fr\"", page);
        Assert.Contains("href=\"/en/features\" hreflang=\"en\"", page);
    }

    [Theory]
    [InlineData("/nl/bestaat-niet", "Deze pagina bestaat niet")]
    [InlineData("/fr/features", "Cette page n’existe pas")]
    [InlineData("/en/nothing", "This page does not exist")]
    [InlineData("/nothing", "This page does not exist")]
    [InlineData("/error/404", "This page does not exist")]
    [InlineData("/error", "This page does not exist")]
    public async Task An_unknown_address_gets_a_page_that_says_so(string address, string title)
    {
        using var answer = await site.NewBrowser().GetAsync(address);
        var page = WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        Assert.Contains(title, page);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", page);
    }

    [Fact]
    public async Task Search_engines_get_a_list_of_every_page_in_every_language()
    {
        await using var published = await StartAsync("--Site:Url=https://www.example.test/");
        var browser = published.Site.NewBrowser();

        XNamespace map = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var addresses = XDocument.Parse(await browser.GetStringAsync("/sitemap.xml"))
            .Descendants(map + "loc").Select(place => place.Value).ToList();
        var expected = RunningSite.Pages().Select(row => "https://www.example.test" + ((object[])row)[0]).ToList();

        Assert.Equal(expected, addresses);
        Assert.Contains("Sitemap: https://www.example.test/sitemap.xml", await browser.GetStringAsync("/robots.txt"));
    }

    [Fact]
    public async Task A_shared_link_shows_a_picture_and_a_text_in_its_own_language()
    {
        await using var published = await StartAsync("--Site:Url=https://www.example.test");
        var page = await published.Site.NewBrowser().ReadPageAsync("/fr/contact");

        Assert.Contains("<link rel=\"canonical\" href=\"https://www.example.test/fr/contact\"", page);
        Assert.Contains("<meta property=\"og:url\" content=\"https://www.example.test/fr/contact\"", page);
        Assert.Contains("<meta property=\"og:title\" content=\"Contactez-nous\"", page);
        Assert.Contains("<meta property=\"og:image\" content=\"https://www.example.test/images/share/share-fr.jpg\"", page);
    }

    [Fact]
    public async Task There_are_no_links_to_an_app_or_an_address_that_is_not_filled_in()
    {
        foreach (var address in new[] { "/nl", "/nl/contact", "/nl/privacy" })
        {
            var page = await site.NewBrowser().ReadPageAsync(address);

            Assert.DoesNotContain("ShopRequest", page);
            Assert.DoesNotContain("mailto:", page);
            Assert.DoesNotContain("Open de app", page);
        }
    }

    [Fact]
    public async Task What_is_filled_in_is_shown()
    {
        await using var published = await StartAsync(
            "--Site:AppUrl=https://app.example.test/",
            "--Site:ContactEmail=hello@example.test",
            "--Site:InstagramUrl=https://www.instagram.com/example",
            // Not a web address, so never a link.
            "--Site:FacebookUrl=javascript:alert(1)");
        var page = await published.Site.NewBrowser().ReadPageAsync("/nl/contact");

        Assert.Contains("href=\"https://app.example.test/Account/Register?returnUrl=%2FShopRequest\"", page);
        Assert.Contains("href=\"mailto:hello@example.test\"", page);
        Assert.Contains("href=\"https://www.instagram.com/example\"", page);
        Assert.DoesNotContain("javascript:", page);
        Assert.DoesNotContain(">Facebook<", page);
    }

    // The menu at the top and the links at the bottom lead to the same place.
    [Theory]
    [InlineData("/nl", "Open de app")]
    [InlineData("/fr/a-propos", "Ouvrir l’application")]
    [InlineData("/en/contact", "Open the app")]
    public async Task The_menu_ends_with_the_same_link_to_the_app_as_the_bottom_of_the_page(string address, string name)
    {
        await using var published = await StartAsync("--Site:AppUrl=https://app.example.test/");
        var page = WebUtility.HtmlDecode(await published.Site.NewBrowser().ReadPageAsync(address));

        var menu = Regex.Match(page, "<nav class=\"menu\".*?</nav>", RegexOptions.Singleline).Value;
        var bottom = Regex.Match(page, "<footer.*?</footer>", RegexOptions.Singleline).Value;
        var links = Regex.Matches(menu, "<a [^>]*href=\"([^\"]*)\"[^>]*>([^<]*)</a>");
        Assert.Equal(5, links.Count);
        Assert.Equal(("https://app.example.test", name), (links[4].Groups[1].Value, links[4].Groups[2].Value));
        Assert.Contains($"<a href=\"https://app.example.test\">{name}</a>", bottom);
    }

    [Theory]
    [InlineData("dark", "dark")]
    [InlineData("light", "light")]
    public async Task The_chosen_colours_are_there_at_once_and_stay_for_a_year(string cookie, string expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/nl");
        request.Headers.Add("Cookie", $"theme={cookie}");
        using var answer = await site.NewBrowser().SendAsync(request);

        Assert.Contains($"data-theme=\"{expected}\"", await answer.Content.ReadAsStringAsync());
        var kept = Assert.Single(answer.Headers.GetValues("Set-Cookie"), value => value.StartsWith("theme=", StringComparison.Ordinal));
        Assert.Contains($"theme={expected}; max-age=31536000; path=/; samesite=lax", kept);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("theme=\"><script>")]
    [InlineData("theme=blue")]
    public async Task Without_a_choice_no_cookie_is_set(string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/nl");
        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        using var answer = await site.NewBrowser().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.False(answer.Headers.Contains("Set-Cookie"));
        Assert.Contains("data-theme=\"light\"", await answer.Content.ReadAsStringAsync());
    }

    private static async Task<Started> StartAsync(params string[] settings)
    {
        var started = new Started(new RunningSite("Production", settings));
        await started.Site.InitializeAsync();
        return started;
    }

    private sealed record Started(RunningSite Site) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await Site.DisposeAsync();
    }
}
