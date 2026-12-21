using System.Net;
using System.Text.RegularExpressions;

namespace BarberLoyalty.Tests.Website;

// The letters of the titles come from this app, not from a CDN and not from the device.
public class FontTests(RunningApp app) : IClassFixture<RunningApp>
{
    // Fails when a file is missing or renamed: run "npm run vendor" in BarberLoyalty.Web.
    [Fact]
    public async Task Every_font_and_picture_of_the_styles_comes_from_this_app()
    {
        using var visitor = app.NewBrowser();
        var styles = await visitor.PageAsync("/css/site.css");
        var files = Regex.Matches(styles, "url\\(\"?([^\")]+)\"?\\)")
            .Select(file => file.Groups[1].Value)
            .Where(file => !file.StartsWith("data:"))
            .ToList();

        Assert.Equal(2, files.Count(file => file.EndsWith(".woff2")));
        foreach (var file in files)
        {
            Assert.StartsWith("../", file);
            var response = await visitor.GetAsync(file[2..]);
            Assert.True(response.StatusCode == HttpStatusCode.OK, file);
            if (file.EndsWith(".woff2"))
            {
                Assert.Equal("font/woff2", response.Content.Headers.ContentType!.MediaType);
            }
        }
    }

    // A preload with another address than the one in the styles would fetch the file twice.
    [Fact]
    public async Task A_page_asks_for_the_font_at_the_address_in_the_styles()
    {
        using var visitor = app.NewBrowser();
        var styles = await visitor.PageAsync("/css/site.css");

        var page = await visitor.PageAsync("/Account/Login");

        var preload = Regex.Match(page, "<link rel=\"preload\" href=\"([^\"]+)\" as=\"font\"").Groups[1].Value;
        Assert.NotEmpty(preload);
        Assert.Contains($"url(\"..{preload}\")", styles);
    }
}
