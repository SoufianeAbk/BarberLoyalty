using System.Net;
using System.Text.RegularExpressions;

namespace BarberLoyalty.Tests.Website;

// The rule: sign-in pages, admin pages and scan requests are never cached. The service worker
// keeps the offline page and nothing else, and these tests fail when that changes.
public class ServiceWorkerTests(RunningApp app) : IClassFixture<RunningApp>
{
    private static readonly string Script = File.ReadAllText(Path.Combine(TestPaths.WebRoot, "sw.js"));

    private static readonly string SiteScript = File.ReadAllText(Path.Combine(TestPaths.WebRoot, "js", "site.js"));

    [Fact]
    public void The_worker_stores_the_offline_page_and_nothing_else()
    {
        // One file goes into the cache, when the worker is installed. No response is ever put in.
        Assert.Single(Regex.Matches(Script, @"\.add\("));
        Assert.Contains("cache.add(new Request(OFFLINE_URL", Script);
        Assert.DoesNotContain(".put(", Script);
        Assert.DoesNotContain("addAll", Script);
    }

    [Fact]
    public void The_worker_only_steps_in_when_a_page_is_opened_and_the_network_fails()
    {
        // Scans, forms and the files of a page do not pass through the worker's answer.
        Assert.Contains("event.request.mode !== \"navigate\"", Script);
        Assert.Contains("event.request.method !== \"GET\"", Script);
        // The page always comes from the server; the offline page is only the fallback.
        Assert.Contains("fetch(event.request).catch(() => caches.match(OFFLINE_URL))", Script);
    }

    [Fact]
    public async Task The_worker_is_served_from_the_root_so_that_it_covers_the_whole_app()
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync("/sw.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Script.ReplaceLineEndings("\n"), (await response.Content.ReadAsStringAsync()).ReplaceLineEndings("\n"));
        // A copy that may be kept for long would leave an old worker on a phone.
        var cache = response.Headers.CacheControl;
        Assert.True(cache is null || cache.NoCache || cache.MaxAge < TimeSpan.FromHours(1), $"Cache-Control: {cache}");
    }

    [Fact]
    public async Task The_offline_page_is_the_same_for_everyone_and_needs_no_other_file()
    {
        var url = Regex.Match(Script, "const OFFLINE_URL = \"(?<url>[^\"]+)\";").Groups["url"].Value;
        using var visitor = app.NewBrowser();
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Privé Persoon", $"{Guid.NewGuid():N}@example.test");

        var response = await visitor.GetAsync(url);
        var forVisitor = await response.Content.ReadAsStringAsync();
        var forCustomer = await customer.PageAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Nothing personal, so a copy kept on a phone can be shown to anyone who opens the app.
        Assert.Equal(forVisitor, forCustomer);
        Assert.DoesNotContain("Privé", forCustomer);
        Assert.Contains("You are offline", forVisitor);
        Assert.Contains("<a href=\"/\">Try again</a>", forVisitor);
        // Without a connection no other file would load, so the page has none.
        Assert.DoesNotContain("<link", forVisitor);
        Assert.DoesNotContain("<script", forVisitor);
        Assert.DoesNotContain("<img", forVisitor);
    }

    [Fact]
    public async Task Every_page_starts_the_worker_and_the_script_that_does_it_is_the_one_in_the_project()
    {
        using var visitor = app.NewBrowser();

        var page = await visitor.PageAsync("/Account/Login");

        Assert.Matches("<script src=\"/js/site\\.js\\?v=[^\"]+\"></script>", page);
        Assert.Contains("navigator.serviceWorker", SiteScript);
        Assert.Contains(".register(`/sw.js?lang=${language}&theme=${theme}`", SiteScript);
        Assert.Contains("encodeURIComponent(document.documentElement.lang)", SiteScript);
        Assert.Contains("encodeURIComponent(document.documentElement.dataset.bsTheme)", SiteScript);
        // Again when someone chooses light or dark, because the offline page has that too.
        Assert.Contains("addEventListener(\"theme-chosen\", start)", SiteScript);
    }

    [Fact]
    public async Task Each_language_gets_the_worker_again_and_with_it_the_offline_page_in_that_language()
    {
        using var visitor = app.NewBrowser();
        visitor.Speaks("nl-BE");

        var worker = await visitor.PageAsync("/sw.js?lang=nl");
        var offline = await visitor.PageAsync("/Home/Offline");

        // The same script under another address, and the page it then stores is in Dutch.
        Assert.Equal(Script.ReplaceLineEndings("\n"), worker.ReplaceLineEndings("\n"));
        Assert.Contains("<html lang=\"nl\">", offline);
        Assert.Contains("<h1>Je bent offline</h1>", offline);
        Assert.Contains("<a href=\"/\">Opnieuw proberen</a>", offline);
    }

    [Fact]
    public void The_installation_advice_goes_away_in_the_installed_app()
    {
        // The pages that give the advice mark it, and the script hides what is marked.
        Assert.Contains("[data-install-hint]", SiteScript);
        // The installation page swaps its steps for a note that is only for the installed app.
        Assert.Contains("[data-installed-only]", SiteScript);
        Assert.Contains("(display-mode: standalone)", SiteScript);
        Assert.Contains("navigator.standalone", SiteScript);
    }
}
