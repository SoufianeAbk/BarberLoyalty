using System.Net;
using System.Text.RegularExpressions;

namespace BarberLoyalty.Tests.Website;

// Light or dark: the button in the header, what it remembers, and the colours of both.
public class ThemeTests(RunningApp app) : IClassFixture<RunningApp>
{
    private static readonly string Styles = File.ReadAllText(Path.Combine(TestPaths.WebRoot, "css", "site.css"));

    [Fact]
    public async Task Every_page_has_the_button_and_follows_the_phone_until_it_is_pressed()
    {
        using var visitor = app.NewBrowser();
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Nele", $"{Guid.NewGuid():N}@example.test");

        foreach (var page in new[]
        {
            await visitor.PageAsync("/"), await visitor.PageAsync("/Account/Login"), await visitor.PageAsync("/Home/Privacy"),
            await customer.PageAsync("/Cards"), await customer.PageAsync("/Scan"),
        })
        {
            Assert.Single(Regex.Matches(page, "action=\"/Theme/Set\""));
            Assert.Contains("aria-label=\"Dark mode\"", page);
            // Nothing chosen: the script asks the phone.
            Assert.DoesNotContain("data-bs-theme", page);
        }
    }

    [Fact]
    public async Task The_script_decides_before_the_page_is_drawn()
    {
        using var visitor = app.NewBrowser();

        var page = await visitor.PageAsync("/");

        // In the head, and without "defer" or "async": otherwise a dark page flashes white.
        var script = Regex.Match(page, "<script src=\"/js/theme\\.js\\?v=[^\"]+\"></script>");
        Assert.True(script.Success);
        Assert.True(script.Index < page.IndexOf("</head>", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public async Task The_choice_is_kept_for_a_year_and_every_next_page_has_it(string theme)
    {
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        var answer = await visitor.PostAsync("/Theme/Set", login, ("theme", theme), ("returnUrl", "/Account/Login"));

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("/Account/Login", answer.Headers.Location!.OriginalString);
        var cookie = Assert.Single(
            answer.Headers.GetValues("Set-Cookie"), header => header.StartsWith("theme=", StringComparison.Ordinal));
        Assert.StartsWith($"theme={theme};", cookie);
        Assert.Contains("path=/", cookie);
        Assert.Contains("samesite=lax", cookie);
        var until = DateTimeOffset.Parse(Regex.Match(cookie, "expires=([^;]+)").Groups[1].Value);
        Assert.InRange(until, DateTimeOffset.UtcNow.AddDays(360), DateTimeOffset.UtcNow.AddDays(370));
        // The script reads this one, to draw a page from the memory of the browser the right way.
        Assert.DoesNotContain("httponly", cookie);
        Assert.Contains($"<html lang=\"en\" data-bs-theme=\"{theme}\">", await visitor.PageAsync("/Home/Install"));
    }

    [Fact]
    public async Task The_button_takes_only_light_and_dark_and_only_from_a_page_of_the_app()
    {
        using var visitor = app.NewBrowser();
        var page = await visitor.PageAsync("/Account/Login");

        var other = await visitor.PostAsync("/Theme/Set", page, ("theme", "purple"), ("returnUrl", "/"));
        var withoutToken = await visitor.PostWithoutTokenAsync("/Theme/Set", ("theme", "dark"), ("returnUrl", "/"));
        var elsewhere = await visitor.PostAsync("/Theme/Set", page, ("theme", "dark"), ("returnUrl", "https://example.com/"));

        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
        Assert.Equal("/", elsewhere.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_page_that_asks_for_the_code_has_the_button_but_never_goes_back_to_that_form()
    {
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        var codePage = await (await visitor.PostAsync("/Account/Login", login, ("Email", "iemand@example.test")))
            .Content.ReadAsStringAsync();

        Assert.Contains("action=\"/Theme/Set\"", codePage);
        Assert.Contains("name=\"returnUrl\" value=\"/\"", codePage);
    }

    [Fact]
    public async Task The_offline_page_is_dark_when_that_was_chosen_and_otherwise_asks_the_phone()
    {
        using var visitor = app.NewBrowser();
        const string asksThePhone = "@media (prefers-color-scheme: dark)";
        const string darkSheet = "--sheet: rgba(20, 10, 12, .7)";

        var nothingChosen = await visitor.PageAsync("/Home/Offline");
        var page = await visitor.PageAsync("/Account/Login");
        await visitor.PostAsync("/Theme/Set", page, ("theme", "dark"), ("returnUrl", "/"));
        var dark = await visitor.PageAsync("/Home/Offline");
        await visitor.PostAsync("/Theme/Set", page, ("theme", "light"), ("returnUrl", "/"));
        var light = await visitor.PageAsync("/Home/Offline");

        Assert.Contains(asksThePhone, nothingChosen);
        Assert.Contains(darkSheet, nothingChosen);
        Assert.DoesNotContain(asksThePhone, dark);
        Assert.Contains(darkSheet, dark);
        Assert.DoesNotContain(darkSheet, light);
    }

    // A colour with only a light value would be a white pane or dark letters on a black page.
    [Fact]
    public void Every_colour_of_the_light_theme_has_a_dark_value()
    {
        // The same in both: the reds themselves, the letters, sizes, and what is made of the others.
        string[] shared = ["red-", "display", "pad", "bs-"];

        var light = Names(Block(":root {")).Where(name => !shared.Any(name.StartsWith)).ToList();
        var dark = Names(Block("[data-bs-theme=\"dark\"] {"));

        Assert.NotEmpty(light);
        Assert.Empty(light.Except(dark));
    }

    [Fact]
    public void A_code_to_scan_stays_black_on_white_in_the_dark()
    {
        var frame = Regex.Match(Styles, @"\n\.visit-qr \{(?<rule>[^}]*)\}").Groups["rule"].Value;

        Assert.Contains("background: #fff;", frame);
    }

    private static string Block(string start)
    {
        var from = Styles.IndexOf("\n" + start, StringComparison.Ordinal);
        Assert.True(from >= 0, start);
        return Styles[from..Styles.IndexOf("\n}", from, StringComparison.Ordinal)];
    }

    private static List<string> Names(string block) =>
        Regex.Matches(block, @"^\s*--(?<name>[a-z-]+[0-9]*):", RegexOptions.Multiline).Select(match => match.Groups["name"].Value).ToList();
}
