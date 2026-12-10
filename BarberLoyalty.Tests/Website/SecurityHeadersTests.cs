using System.Net;
using System.Net.Http.Headers;

namespace BarberLoyalty.Tests.Website;

// What every answer tells the browser (see SecurityHeaders), and that the pages keep to it.
public class SecurityHeadersTests(RunningApp app) : IClassFixture<RunningApp>
{
    [Theory]
    [InlineData("/", HttpStatusCode.OK)]
    [InlineData("/Account/Login", HttpStatusCode.OK)]
    [InlineData("/Home/Offline", HttpStatusCode.OK)]
    [InlineData("/css/site.css", HttpStatusCode.OK)]
    [InlineData("/sw.js", HttpStatusCode.OK)]
    [InlineData("/lib/zxing-wasm/zxing_reader.wasm", HttpStatusCode.OK)]
    [InlineData("/Nergens", HttpStatusCode.NotFound)]
    public async Task Every_answer_tells_the_browser_what_it_may_do(string path, HttpStatusCode status)
    {
        using var visitor = app.NewBrowser();
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        var response = await visitor.SendAsync(request);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("same-origin", Header(response, "Referrer-Policy"));
        var policy = Header(response, "Content-Security-Policy");
        Assert.Contains("default-src 'self'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.False(response.Headers.Contains("Server"));
    }

    // A page with a form would otherwise be given a weaker X-Frame-Options by the antiforgery.
    [Fact]
    public async Task A_page_with_a_form_cannot_be_shown_inside_another_page_either()
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync("/Account/Register");

        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
    }

    [Fact]
    public async Task On_a_server_only_the_scripts_of_the_app_run()
    {
        var server = new RunningApp("Production");
        await server.InitializeAsync();
        try
        {
            using var visitor = server.NewBrowser();

            var policy = Header(await visitor.GetAsync("/Account/Login"), "Content-Security-Policy");

            Assert.Contains("script-src 'self' 'wasm-unsafe-eval';", policy);
            Assert.Contains("connect-src 'self';", policy);
            Assert.DoesNotContain("localhost", policy);
        }
        finally
        {
            await server.DisposeAsync();
        }
    }

    // The browser refuses a script that is written into a page, so no page may have one. It
    // would work in these tests and fail on a phone.
    [Fact]
    public void No_page_has_a_script_written_into_it()
    {
        string[] folders = ["Views", "Areas"];
        var pages = folders
            .SelectMany(folder => Directory.GetFiles(
                Path.Combine(TestPaths.WebProject, folder), "*.cshtml", SearchOption.AllDirectories))
            .ToList();

        Assert.NotEmpty(pages);
        Assert.All(pages, page =>
        {
            var html = File.ReadAllText(page);
            // Every <script> loads a file, and nothing runs from an attribute such as onclick.
            Assert.DoesNotMatch("""<script(?![^>]*\ssrc=)[^>]*>""", html);
            Assert.DoesNotMatch("""\son[a-z]+\s*=\s*["']""", html);
            Assert.DoesNotMatch("""javascript:""", html);
        });
    }

    private static string Header(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.GetValues(name));
}
