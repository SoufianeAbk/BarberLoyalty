using System.Net;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Website;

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

        Assert.Contains("Create an account", forVisitor);
        Assert.Contains("href=\"/Account/Login\"", forVisitor);
        Assert.DoesNotContain("Back to the start", forVisitor);
        Assert.Contains("Back to the start", forCustomer);
        Assert.DoesNotContain("Create an account", forCustomer);
        Assert.Contains("href=\"/Account/Choose\"", forVisitor);
        Assert.DoesNotContain("href=\"/Account/Choose\"", forCustomer);
    }

    // Signing in and creating an account are on the pages themselves, not in the bar at the top.
    [Fact]
    public async Task The_top_of_a_page_has_only_the_name_until_someone_signs_in()
    {
        using var visitor = app.NewBrowser();
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Boven Aan", $"{Guid.NewGuid():N}@example.test");

        foreach (var address in new[] { "/", "/Home/Install", "/Home/Privacy", "/Account/Login", "/Account/Choose", "/Account/Register" })
        {
            var top = Top(await visitor.PageAsync(address));
            Assert.Contains("navbar-brand", top);
            Assert.DoesNotContain("nav-link", top);
        }

        Assert.Contains("action=\"/Account/Logout\"", Top(await customer.PageAsync("/Home/Privacy")));
    }

    private static string Top(string page) => page[
        page.IndexOf("<header", StringComparison.Ordinal)..page.IndexOf("</header>", StringComparison.Ordinal)];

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
        Assert.Contains("which barbershops you have a card at", page);
        Assert.Contains("your visits: the date and time of each visit", page);
        Assert.Contains("changes the shop made to your points", page);
        Assert.Contains("your appointments: the date, the time, the barber and the language you booked in", page);
        Assert.Contains("A shop can also list the names of its barbers, which its customers see when they book, and the days they are away.", page);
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
        Assert.Contains("What a barbershop keeps about you goes when you leave that shop, when the shop removes you, or when you delete your account.", page);
        Assert.Contains("When a barbershop stops using BarberLoyalty, it is switched off at once, and after 30 days everything it kept is deleted.", page);
        // The customer can leave one shop or delete the whole account in the app.
        Assert.Contains("open your card there and choose “Leave this shop”", page);
        Assert.Contains("choose “Delete my account” at the bottom of your card", page);
        // It is not the empty text of the project template any more.
        Assert.DoesNotContain("Use this page to detail", page);
    }

    [Fact]
    public async Task The_policy_says_what_a_shop_and_the_platform_are_each_responsible_for()
    {
        using var visitor = app.NewBrowser();

        var page = Decode(await visitor.PageAsync("/Home/Privacy"));

        Assert.Contains("The people who run BarberLoyalty are responsible for your account", page);
        Assert.Contains("Each barbershop where you have a card is responsible for what it keeps about you", page);
        Assert.Contains("A barbershop sees only its own customers", page);
        Assert.Contains("It cannot see your cards at other shops.", page);
        Assert.Contains("how many customers and visits each shop has, not who they are", page);
        // A barber's own address is kept too, to sign in with.
        Assert.Contains("the app also keeps the email address you were invited with", page);
        // And what a barbershop that asks to join fills in, and who sees it.
        Assert.Contains("the app keeps the name, address and phone number of the shop", page);
        Assert.Contains("A request that is turned down is deleted", page);
    }

    [Fact]
    public async Task A_customer_sees_the_shops_that_keep_data_about_them_and_no_other()
    {
        var theirs = await app.AddShopAsync(RunningApp.NewEmail());
        var another = await app.AddShopAsync(RunningApp.NewEmail());
        await SetContactAsync(theirs, "Kapper Hier", "hier@example.test");
        await SetContactAsync(another, "Kapper Elders", "elders@example.test");
        using var customer = app.NewBrowser();
        var email = RunningApp.NewEmail();
        await customer.RegisterAsync("Wie Leest Dit", email);

        // Without a card there is no shop to list.
        Assert.DoesNotContain("Your barbershops", Decode(await customer.PageAsync("/Home/Privacy")));

        await app.JoinAsync(email, theirs);
        var page = Decode(await customer.PageAsync("/Home/Privacy"));

        Assert.Contains("Your barbershops", page);
        Assert.Contains("Kapper Hier", page);
        Assert.Contains("<a class=\"small\" href=\"mailto:hier@example.test\">hier@example.test</a>", page);
        Assert.DoesNotContain("Kapper Elders", page);
        Assert.DoesNotContain("elders@example.test", page);

        // Nor does a visitor see it.
        using var visitor = app.NewBrowser();
        var forVisitor = Decode(await visitor.PageAsync("/Home/Privacy"));
        Assert.DoesNotContain("Your barbershops", forVisitor);
        Assert.DoesNotContain("hier@example.test", forVisitor);
    }

    [Fact]
    public async Task A_shop_without_a_contact_address_is_listed_with_the_way_to_reach_it()
    {
        var shop = await app.AddShopAsync(RunningApp.NewEmail());
        await SetContactAsync(shop, "Kapper Zonder Mail", null);
        using var customer = app.NewBrowser();
        var email = RunningApp.NewEmail();
        await customer.RegisterAsync("Vraagt Het Ter Plaatse", email);
        await app.JoinAsync(email, shop);

        var page = Decode(await customer.PageAsync("/Home/Privacy"));

        Assert.Contains("Kapper Zonder Mail", page);
        Assert.Contains("No email address: ask in the shop.", page);
    }

    [Fact]
    public async Task Without_platform_settings_the_policy_sends_people_to_their_barber_and_shows_no_address()
    {
        using var visitor = app.NewBrowser();

        var page = Decode(await visitor.PageAsync("/Home/Privacy"));

        Assert.Contains("The people who run BarberLoyalty are responsible for your account", page);
        Assert.Contains("Questions about your account? Ask your barber, who can pass them on.", page);
        Assert.DoesNotContain("mailto:", page);
        // The owner's sign-in address is the owner's, and nothing for a policy page.
        Assert.DoesNotContain(RunningApp.AdminEmail, page);
    }

    [Fact]
    public async Task The_policy_names_who_runs_the_platform_from_the_settings()
    {
        await WithSettingsAsync(
            async browser =>
            {
                var raw = await browser.PageAsync("/Home/Privacy");
                var page = Decode(raw);

                // The settings are trimmed, and whatever is in them is shown as text, never as markup.
                Assert.Contains("Knip & <i>Co</i> runs BarberLoyalty and is responsible for your account", page);
                Assert.Contains("Knip &amp; &lt;i&gt;Co&lt;/i&gt; runs BarberLoyalty", raw);
                Assert.DoesNotContain("<i>Co</i>", raw);
                Assert.Contains("Questions about your account? Email", page);
                Assert.Contains("<a href=\"mailto:vragen@knip.example\">vragen@knip.example</a>.", page);
                Assert.DoesNotContain("The people who run BarberLoyalty are responsible", page);
                Assert.DoesNotContain("Ask your barber, who can pass them on", page);
            },
            "--Platform:Name=  Knip & <i>Co</i>  ",
            "--Platform:ContactEmail= vragen@knip.example ");
    }

    [Fact]
    public async Task Blank_platform_settings_count_as_not_set()
    {
        await WithSettingsAsync(
            async browser =>
            {
                var page = Decode(await browser.PageAsync("/Home/Privacy"));

                Assert.Contains("The people who run BarberLoyalty are responsible for your account", page);
                Assert.Contains("Ask your barber, who can pass them on.", page);
                Assert.DoesNotContain("mailto:", page);
            },
            "--Platform:Name=   ",
            "--Platform:ContactEmail=");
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

    // What a barber does on their settings page.
    private async Task SetContactAsync(int shopId, string name, string? contactEmail)
    {
        using var scope = app.CreateScope(shopId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Shops.Where(shop => shop.Id == shopId).ExecuteUpdateAsync(set => set
            .SetProperty(shop => shop.Name, name)
            .SetProperty(shop => shop.ContactEmail, contactEmail));
    }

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

    // A visitor of an app that was started with these settings, for example "--Platform:Name=Knip".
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
