using System.Net;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests;

// The pages that explain things: how to install the app, the privacy policy, the footer that
// links to them, and what shows when something goes wrong. HTML writes some characters as
// entities (a curly quote as &#x201C;), so the pages are decoded before they are compared.
public class InformationPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    // ---- Installing the app

    [Fact]
    public async Task Everyone_can_open_the_steps_to_install_the_app_on_iPhone_and_Android()
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync("/Home/Install");
        var page = Decode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Install the app", page);
        // iPhone: Safari, Share, Add to Home Screen, and keep Open as Web App on.
        Assert.Contains("iPhone", page);
        Assert.Contains("Open this website in Safari.", page);
        Assert.Contains("Share button", page);
        Assert.Contains("Add to Home Screen", page);
        Assert.Contains("Open as Web App” switched on", page);
        // Android: Chrome, Install app.
        Assert.Contains("Android", page);
        Assert.Contains("Open this website in Chrome.", page);
        Assert.Contains("Install app", page);
    }

    [Fact]
    public async Task The_steps_tell_people_to_create_their_account_inside_the_installed_app()
    {
        using var visitor = app.NewBrowser();

        var page = Decode(await visitor.PageAsync("/Home/Install"));

        Assert.Contains("Create your account inside the installed app", page);
        // On an iPhone the installed app and Safari keep their own storage.
        Assert.Contains("On an iPhone, the installed app and Safari do not share their sign-in", page);
        Assert.Contains("Already have an account? Open the app and sign in with the same email address.", page);
    }

    [Fact]
    public async Task The_installed_app_swaps_the_steps_for_a_note_and_keeps_the_camera_advice()
    {
        using var visitor = app.NewBrowser();

        var page = Decode(await visitor.PageAsync("/Home/Install"));

        // site.js hides what is marked data-install-hint in the installed app, and shows the note.
        Assert.Matches(@"<p class=""alert alert-success"" data-installed-only hidden>You are using the installed app", page);
        Assert.Matches(
            @"<div data-install-hint>[\s\S]*Open this website in Safari[\s\S]*Open this website in Chrome[\s\S]*"
            + @"Create your account inside the installed app[\s\S]*</div>\s*<p>The first time you scan",
            page);
    }

    [Fact]
    public async Task The_installation_page_offers_visitors_a_way_in_and_customers_a_way_back()
    {
        using var visitor = app.NewBrowser();
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Terug Naar Start", $"{Guid.NewGuid():N}@example.test");

        var forVisitor = await visitor.PageAsync("/Home/Install");
        var forCustomer = await customer.PageAsync("/Home/Install");

        // "Create an account" is the button of the page itself; the navigation bar says "Register".
        Assert.Contains("Create an account", forVisitor);
        Assert.Contains("href=\"/Account/Login\"", forVisitor);
        Assert.DoesNotContain("Back to the start", forVisitor);
        Assert.Contains("Back to the start", forCustomer);
        Assert.DoesNotContain("Create an account", forCustomer);
        Assert.DoesNotContain("href=\"/Account/Register\"", forCustomer);
    }

    [Fact]
    public async Task The_start_and_register_pages_point_to_the_steps_and_the_register_page_to_the_policy()
    {
        using var visitor = app.NewBrowser();

        var welcome = Decode(await visitor.PageAsync("/"));
        var register = Decode(await visitor.PageAsync("/Account/Register"));

        Assert.Contains("How to install the app", welcome);
        Assert.Contains("href=\"/Home/Install\"", welcome);
        Assert.Contains("How to install the app", register);
        Assert.Contains(
            "We only keep what your loyalty card and appointments need: your name, email address, visits and appointments.",
            register);
        // Two links to the policy: this one and the one in the footer.
        Assert.Equal(2, CountOf("href=\"/Home/Privacy\"", register));
    }

    // ---- The footer

    [Fact]
    public async Task Every_page_has_a_footer_with_the_installation_steps_and_the_privacy_policy()
    {
        using var visitor = app.NewBrowser();
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Voet Tekst", $"{Guid.NewGuid():N}@example.test");
        var admin = await app.AdminAsync();

        var pages = new[]
        {
            await visitor.PageAsync("/"),
            await visitor.PageAsync("/Account/Login"),
            await visitor.PageAsync("/Home/Privacy"),
            await customer.PageAsync("/Cards"),
            await customer.PageAsync("/Scan"),
            await admin.PageAsync("/Admin"),
            await admin.PageAsync("/Admin/Customers"),
        };

        foreach (var page in pages)
        {
            var footer = page[page.IndexOf("<footer", StringComparison.Ordinal)..];
            Assert.Contains("href=\"/Home/Install\"", footer);
            Assert.Contains("href=\"/Home/Privacy\"", footer);
            Assert.Contains("Install the app", footer);
            Assert.Contains("Privacy policy", footer);
        }
    }

    // ---- The privacy policy

    [Fact]
    public async Task Everyone_can_read_what_the_app_keeps_why_and_how_to_delete_it()
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync("/Home/Privacy");
        var page = Decode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Privacy policy", page);
        // What is stored: name, email address, visit records (and the shop's manual changes)
        // and appointments.
        Assert.Contains("your name", page);
        Assert.Contains("your email address", page);
        Assert.Contains("your visits: the date and time of each visit", page);
        Assert.Contains("changes the shop made to your points", page);
        Assert.Contains("your appointments: the date, the time and the language you booked in", page);
        // The address of a private visit is kept, and the policy says so and why.
        Assert.Contains("for a private visit, the address you give, so that the barber knows where to come", page);
        Assert.Contains("The address of a private visit tells the barber where to go.", page);
        Assert.Contains("A cancelled appointment is removed at once, and a past one after about a month.", page);
        Assert.Contains("The emails with your sign-in code and about your appointments are sent by Brevo", page);
        // What is not: the address only for a private visit, and no other personal details.
        Assert.Contains("does not ask for a password, phone number, date of birth, location or payment details, and it asks for your address only when you book a private visit", page);
        Assert.DoesNotContain("phone number, home address", page);
        Assert.Contains("no picture or video leaves your phone", page);
        // Why, who sees it, cookies, how long.
        Assert.Contains("Why the app keeps it", page);
        Assert.Contains("Who can see it", page);
        Assert.Contains("no advertising cookies, no tracking and no analytics", page);
        Assert.Contains("Until you delete your account. When the shop removes you, your card there goes, with its visits, point changes and appointments.", page);
        // The customer can delete their own data in the app. The shop owner can remove them from
        // the shop, but not delete the account.
        Assert.Contains("open My card and choose “Delete my account”", page);
        Assert.Contains("The shop owner can see your name, email address, visits, point changes and appointments (including the address of a private visit), and can fix your points, cancel an appointment or remove you from the shop.", page);
        // It is not the empty text of the project template any more.
        Assert.DoesNotContain("Use this page to detail", page);
    }

    [Fact]
    public async Task Without_shop_settings_the_policy_sends_people_to_the_barber_and_shows_no_address()
    {
        using var visitor = app.NewBrowser();

        var page = Decode(await visitor.PageAsync("/Home/Privacy"));

        Assert.Contains("The barbershop that gave you this app is responsible for the data in it.", page);
        Assert.Contains("Questions about your data? Ask the barber in the shop.", page);
        Assert.DoesNotContain("mailto:", page);
        // The owner's sign-in address is the owner's, and nothing for a policy page.
        Assert.DoesNotContain(RunningApp.AdminEmail, page);
    }

    [Fact]
    public async Task The_policy_names_the_shop_and_its_contact_address_from_the_settings()
    {
        await WithSettingsAsync(
            async browser =>
            {
                var raw = await browser.PageAsync("/Home/Privacy");
                var page = Decode(raw);

                // The settings are trimmed, and whatever is in them is shown as text, never as markup.
                Assert.Contains("Knip & <i>Co</i> is responsible for the data in this app.", page);
                Assert.Contains("Knip &amp; &lt;i&gt;Co&lt;/i&gt; is responsible", raw);
                Assert.DoesNotContain("<i>Co</i>", raw);
                Assert.Contains("Questions about your data? Email", page);
                Assert.Contains("<a href=\"mailto:vragen@knip.example\">vragen@knip.example</a>.", page);
                Assert.DoesNotContain("The barbershop that gave you this app", page);
                Assert.DoesNotContain("Ask the barber in the shop", page);
            },
            "--Shop:Name=  Knip & <i>Co</i>  ",
            "--Shop:ContactEmail= vragen@knip.example ");
    }

    [Fact]
    public async Task Blank_shop_settings_count_as_not_set()
    {
        await WithSettingsAsync(
            async browser =>
            {
                var page = Decode(await browser.PageAsync("/Home/Privacy"));

                Assert.Contains("The barbershop that gave you this app is responsible for the data in it.", page);
                Assert.Contains("Ask the barber in the shop.", page);
                Assert.DoesNotContain("mailto:", page);
            },
            "--Shop:Name=   ",
            "--Shop:ContactEmail=");
    }

    // ---- When something goes wrong

    [Fact]
    public async Task The_error_page_is_in_plain_words_with_a_code_to_mention_and_a_way_back()
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync("/Home/Error");
        var page = Decode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("Something went wrong", page);
        Assert.Contains("If it keeps happening, tell the shop.", page);
        Assert.Matches(@"If you ask for help, mention this code: <code>[^<]+</code>", page);
        Assert.Contains("Back to the start", page);
        // Nothing of the project template is left, and nothing that is only for developers.
        Assert.DoesNotContain("Development Mode", page);
        Assert.DoesNotContain("ASPNETCORE_ENVIRONMENT", page);
        Assert.DoesNotContain("An error occurred while processing your request", page);
    }

    [Fact]
    public async Task When_a_form_post_fails_a_customer_sees_the_error_page_and_nothing_of_the_failure()
    {
        // Outside development the app answers a failure with its own page, never with the details.
        var production = new RunningApp("Production")
        {
            ReplaceServices = services => services.AddSingleton<ISignInCodeSender, FailingSender>(),
        };
        await production.InitializeAsync();
        try
        {
            using var visitor = production.NewBrowser();
            var form = await visitor.PageAsync("/Account/Register");

            // Registering waits for the email, and sending it blows up.
            var response = await visitor.PostAsync(
                "/Account/Register", form, ("Name", "Nina"), ("Email", "nina@example.test"));
            var page = Decode(await response.Content.ReadAsStringAsync());

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.True(response.Headers.CacheControl!.NoStore);
            Assert.Contains("Something went wrong", page);
            Assert.Matches(@"mention this code: <code>[^<]+</code>", page);
            Assert.Contains("Back to the start", page);
            Assert.DoesNotContain("exploded", page);
            Assert.DoesNotContain("InvalidOperationException", page);
            Assert.DoesNotContain("   at ", page);
        }
        finally
        {
            await production.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_browser_that_opens_an_address_that_does_not_exist_gets_a_page_of_the_app()
    {
        using var visitor = app.NewBrowser();

        var response = await OpenAsync(visitor, "/this/page/does/not/exist", "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8");
        var page = Decode(await response.Content.ReadAsStringAsync());

        // Still a 404 for browsers, search engines and anything else that looks at the status.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("Page not found", page);
        Assert.Contains("Back to the start", page);
        Assert.Contains("href=\"/Home/Privacy\"", page);
    }

    [Fact]
    public async Task The_customer_pages_that_say_not_found_use_the_same_page()
    {
        var admin = await app.AdminAsync();

        var response = await OpenAsync(admin, $"/Admin/Customers/Details/{Guid.NewGuid()}", "text/html");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Page not found", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("image/avif,image/webp,*/*")]
    public async Task A_script_or_a_file_request_keeps_its_plain_answer(string accept)
    {
        using var visitor = app.NewBrowser();

        var missing = await OpenAsync(visitor, "/this/page/does/not/exist", accept);
        var plain = await visitor.GetAsync("/this/page/does/not/exist");

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("", await missing.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, plain.StatusCode);
        Assert.Equal("", await plain.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_scanner_still_gets_a_plain_401_and_a_failed_form_post_still_gets_a_plain_400()
    {
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        var scan = await visitor.PostAsync("/Scan/Redeem", login, ("code", "ABC"));
        var withoutToken = await visitor.PostWithoutTokenAsync("/Account/Login", ("Email", "iemand@example.test"));

        Assert.Equal(HttpStatusCode.Unauthorized, scan.StatusCode);
        Assert.Equal("", await scan.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
        Assert.Equal("", await withoutToken.Content.ReadAsStringAsync());
    }

    // ---- Helpers

    // A mail service that is down.
    private sealed class FailingSender : ISignInCodeSender
    {
        public Task<bool> SendAsync(string email, string code) =>
            throw new InvalidOperationException("The mail server exploded: secret details of the failure.");
    }

    private static string Decode(string html) => WebUtility.HtmlDecode(html);

    private static int CountOf(string text, string page) =>
        page.Split(text).Length - 1;

    // Opens an address like a browser does, which tells the server what it wants to see.
    private static Task<HttpResponseMessage> OpenAsync(Browser browser, string path, string accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd(accept);
        return browser.SendAsync(request);
    }

    // A visitor of an app that was started with these settings, for example "--Shop:Name=Knip".
    private static async Task WithSettingsAsync(Func<Browser, Task> check, params string[] settings)
    {
        var configured = new RunningApp("Development", settings);
        await configured.InitializeAsync();
        try
        {
            using var visitor = configured.NewBrowser();
            await check(visitor);
        }
        finally
        {
            await configured.DisposeAsync();
        }
    }
}
