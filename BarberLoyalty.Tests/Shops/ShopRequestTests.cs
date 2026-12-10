using System.Net;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Shops;

// A barbershop that asks to join the platform, over HTTP: the choice when creating an account, the
// form, and the platform admin who approves it or turns it down.
public class ShopRequestTests(RunningApp app) : IClassFixture<RunningApp>
{
    private const string Form = "/ShopRequest";
    private const string RegisterForShop = "/Account/Register?returnUrl=%2FShopRequest";
    private const string Platform = "/Platform";
    private const string Answers = "/Platform/ShopRequests";

    // ---- Creating an account

    [Fact]
    public async Task Creating_an_account_first_asks_whether_it_is_for_a_customer_or_a_barbershop()
    {
        using var visitor = app.NewBrowser();

        var choice = WebUtility.HtmlDecode(await visitor.PageAsync("/Account/Choose"));
        var forCustomer = WebUtility.HtmlDecode(await visitor.PageAsync("/Account/Register"));
        var forShop = WebUtility.HtmlDecode(await visitor.PageAsync(RegisterForShop));

        Assert.Contains("I'm a customer", choice);
        Assert.Contains("href=\"/Account/Register\"", choice);
        Assert.Contains("I have a barbershop", choice);
        Assert.Contains($"href=\"{RegisterForShop}\"", choice);
        // The same account form, which says what it is for and where it leads.
        Assert.DoesNotContain("Add your barbershop", forCustomer);
        Assert.Contains("Add your barbershop", forShop);
        Assert.Contains("name=\"ReturnUrl\" value=\"/ShopRequest\"", forShop);
    }

    [Fact]
    public async Task Someone_who_is_signed_in_is_not_asked_to_create_an_account()
    {
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Al Binnen", RunningApp.NewEmail());

        var response = await customer.GetAsync("/Account/Choose");

        Assert.Equal("/", response.Headers.Location!.ToString());
    }

    // ---- Asking and being approved

    [Fact]
    public async Task A_barbershop_is_a_shop_once_the_platform_admin_approves_it()
    {
        var admin = await app.AdminAsync();
        var email = RunningApp.NewEmail();
        using var owner = app.NewBrowser();
        owner.Speaks("nl-BE,nl;q=0.9");
        var toAdmin = Mails(ShopMail.Received).Count;

        // First an account of their own, which leads on to the form for the shop.
        var account = await owner.PageAsync(RegisterForShop);
        var codePage = await (await owner.PostAsync(
                "/Account/Register", account, ("Name", "Sam Schaar"), ("Email", email), ("ReturnUrl", Form)))
            .Content.ReadAsStringAsync();
        var confirmed = await owner.PostAsync(
            "/Account/Code",
            codePage,
            ("Email", email),
            ("Name", "Sam Schaar"),
            ("ReturnUrl", Form),
            ("Code", app.CodeSentTo(email)!));
        Assert.Equal(Form, confirmed.Headers.Location!.ToString());

        var sent = await SendAsync(owner, "  Knip & Co ", "Kerkstraat 1, 2000 Antwerpen", "03 123 45 67");

        Assert.Equal(Form, sent.Headers.Location!.ToString());
        var waiting = WebUtility.HtmlDecode(await owner.PageAsync(Form));
        Assert.Contains("Wacht op goedkeuring", waiting);
        Assert.Contains("value=\"Knip & Co\"", waiting);
        // Not a shop yet: the screens of a shop stay closed, and the start page says where it stands.
        Assert.Equal("/Account/AccessDenied", (await owner.GetAsync("/Admin/Settings")).Headers.Location!.AbsolutePath);
        Assert.Equal(Form, (await owner.GetAsync("/")).Headers.Location!.ToString());
        Assert.Null(await ShopRunByAsync(email));

        // Whoever runs the platform hears about it, in their own language, and sees it.
        Assert.Equal(toAdmin + 1, Mails(ShopMail.Received).Count);
        Assert.Equal((RunningApp.AdminEmail, "nl"), (Mails(ShopMail.Received)[^1].Email, Mails(ShopMail.Received)[^1].Language));
        var list = WebUtility.HtmlDecode(await admin.PageAsync(Platform));
        foreach (var detail in new[] { "Knip & Co", "Kerkstraat 1, 2000 Antwerpen", "03 123 45 67", "Sam Schaar", email })
        {
            Assert.Contains(detail, list);
        }

        var id = (await RequestOfAsync(email))!.Id;
        var approved = await admin.PostAsync($"{Answers}/Approve/{id}", await admin.PageAsync(Platform));

        var shop = (await ShopRunByAsync(email))!;
        Assert.Equal($"/Platform/Shops/Details/{shop.Id}", approved.Headers.Location!.ToString());
        Assert.Equal(
            ("Knip & Co", "Kerkstraat 1, 2000 Antwerpen", "03 123 45 67", Shop.DefaultPointsNeeded),
            (shop.Name, shop.Address, shop.Phone, shop.PointsNeeded));
        // Their sign-in address is not shown to customers unless they choose to.
        Assert.Null(shop.ContactEmail);
        var details = WebUtility.HtmlDecode(await admin.PageAsync($"/Platform/Shops/Details/{shop.Id}"));
        Assert.Contains($"Knip & Co is approved. {email} gets an email.", details);
        Assert.Contains("Kerkstraat 1, 2000 Antwerpen", details);
        Assert.Contains("href=\"tel:03 123 45 67\"", details);
        var mail = Assert.Single(Mails(ShopMail.Approved), m => m.Email == email);
        Assert.Equal(("Knip & Co", "nl", app.Address), (mail.ShopName, mail.Language, mail.AppAddress));
        Assert.Null(await RequestOfAsync(email));

        // They are in at once, without signing in again.
        Assert.Contains("value=\"Knip & Co\"", WebUtility.HtmlDecode(await owner.PageAsync("/Admin/Settings")));
        Assert.Equal("/Admin", (await owner.GetAsync("/")).Headers.Location!.ToString());
        Assert.Equal("/", (await owner.GetAsync(Form)).Headers.Location!.ToString());
    }

    [Fact]
    public async Task A_request_that_is_turned_down_is_deleted_and_makes_no_shop()
    {
        var admin = await app.AdminAsync();
        using var owner = await ApplyAsync("Liever Niet", "fr-BE");
        var shops = await CountShopsAsync();

        var answer = await admin.PostAsync($"{Answers}/TurnDown/{owner.RequestId}", await admin.PageAsync(Platform));

        Assert.Equal(Platform, answer.Headers.Location!.ToString());
        Assert.Contains(
            $"The request for Liever Niet is turned down. {owner.Email} gets an email.",
            WebUtility.HtmlDecode(await admin.PageAsync(Platform)));
        Assert.Equal(shops, await CountShopsAsync());
        Assert.Null(await RequestOfAsync(owner.Email));
        var mail = Assert.Single(Mails(ShopMail.TurnedDown), m => m.Email == owner.Email);
        Assert.Equal(("Liever Niet", "fr"), (mail.ShopName, mail.Language));
        // The account stays, as a customer's, and they can ask again.
        Assert.Equal("/Cards", (await owner.Browser.GetAsync("/")).Headers.Location!.ToString());
        await owner.Browser.PageAsync(Form);
    }

    [Fact]
    public async Task A_shop_is_approved_also_when_the_email_does_not_go_out()
    {
        var admin = await app.AdminAsync();
        using var owner = await ApplyAsync("Geen Mail");

        app.ShopMails.Works = false;
        try
        {
            var answer = await admin.PostAsync($"{Answers}/Approve/{owner.RequestId}", await admin.PageAsync(Platform));

            var details = WebUtility.HtmlDecode(await admin.PageAsync(answer.Headers.Location!.ToString()));
            Assert.Contains($"Geen Mail is approved, but the email to {owner.Email} could not be sent.", details);
        }
        finally
        {
            app.ShopMails.Works = true;
        }

        Assert.NotNull(await ShopRunByAsync(owner.Email));
    }

    // ---- Who may do what

    [Fact]
    public async Task Only_the_platform_admin_sees_the_requests_and_answers_them()
    {
        var admin = await app.AdminAsync();
        using var owner = await ApplyAsync("Wacht Even");
        using var other = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(other.Id, "Gewoon Een Klant");
        using var visitor = app.NewBrowser();
        var shops = await CountShopsAsync();

        // Not the barber of another shop, not a customer and not whoever sent it.
        foreach (var someone in new[] { other.Barber, customer.Phone, owner.Browser })
        {
            var page = await someone.PageAsync("/Scan");
            HttpResponseMessage[] answers =
            [
                await someone.GetAsync(Platform),
                await someone.PostAsync($"{Answers}/Approve/{owner.RequestId}", page),
                await someone.PostAsync($"{Answers}/TurnDown/{owner.RequestId}", page),
            ];

            Assert.All(answers, answer => Assert.Equal("/Account/AccessDenied", answer.Headers.Location!.AbsolutePath));
        }

        var asVisitor = await visitor.PostAsync(
            $"{Answers}/Approve/{owner.RequestId}", await visitor.PageAsync("/Account/Login"));
        Assert.Equal("/Account/Login", asVisitor.Headers.Location!.AbsolutePath);
        // Nor a form on another site, which has no token of this one.
        var forged = await admin.PostWithoutTokenAsync($"{Answers}/Approve/{owner.RequestId}");
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);

        Assert.NotNull(await RequestOfAsync(owner.Email));
        Assert.Equal(shops, await CountShopsAsync());
    }

    [Fact]
    public async Task Everyone_sees_and_changes_their_own_request_only()
    {
        using var first = await ApplyAsync("Eerste Zaak");
        using var second = await ApplyAsync("Tweede Zaak");

        var page = await second.Browser.PageAsync(Form);
        // A number in the request means nothing: it is always about whoever is signed in.
        await second.Browser.PostAsync(
            $"{Form}?id={first.RequestId}",
            page,
            ("Id", $"{first.RequestId}"),
            ("Name", "Veranderd"),
            ("Address", "Straat 9"),
            ("Phone", "02 987 65 43"));

        Assert.DoesNotContain("Eerste Zaak", page);
        Assert.Equal("Eerste Zaak", (await RequestOfAsync(first.Email))!.Name);
        Assert.Equal("Veranderd", (await RequestOfAsync(second.Email))!.Name);
    }

    [Fact]
    public async Task The_form_needs_an_account()
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync(Form);

        Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task Whoever_runs_a_shop_or_the_platform_cannot_ask_for_one()
    {
        var admin = await app.AdminAsync();
        using var shop = await app.OpenShopAsync();

        foreach (var (someone, email) in new[] { (admin, RunningApp.AdminEmail), (shop.Barber, shop.Email) })
        {
            var look = await someone.GetAsync(Form);
            var send = await someone.PostAsync(
                Form,
                await someone.PageAsync("/Scan"),
                ("Name", "Nog Een"),
                ("Address", "Straat 1"),
                ("Phone", "03 123 45 67"));

            Assert.Equal("/", look.Headers.Location!.ToString());
            Assert.Equal("/", send.Headers.Location!.ToString());
            Assert.Null(await RequestOfAsync(email));
        }
    }

    // The database keeps one shop per barber, so the request cannot be approved. It stays, so
    // that it can be turned down.
    [Fact]
    public async Task Someone_who_runs_a_shop_by_now_gets_no_second_one()
    {
        var admin = await app.AdminAsync();
        using var owner = await ApplyAsync("Al Bezet");
        await app.AddShopAsync(owner.Email);
        var shops = await CountShopsAsync();

        var answer = await admin.PostAsync($"{Answers}/Approve/{owner.RequestId}", await admin.PageAsync(Platform));

        Assert.Equal(Platform, answer.Headers.Location!.ToString());
        Assert.Contains(
            $"{owner.Email} already runs a shop", WebUtility.HtmlDecode(await admin.PageAsync(Platform)));
        Assert.Equal(shops, await CountShopsAsync());
        Assert.NotNull(await RequestOfAsync(owner.Email));
    }

    [Fact]
    public async Task Approving_the_same_request_several_times_at_once_makes_one_shop()
    {
        using var owner = await ApplyAsync("Een Keer");
        var shops = await CountShopsAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(ApproveAsync)));

        Assert.Single(results, result => result.Result == ApprovalResult.Approved);
        Assert.Equal(shops + 1, await CountShopsAsync());

        async Task<Approval> ApproveAsync()
        {
            using var scope = app.CreateScope(shopId: null);
            return await scope.ServiceProvider.GetRequiredService<ShopRequestService>().ApproveAsync(owner.RequestId);
        }
    }

    // ---- The form

    [Fact]
    public async Task A_request_needs_a_name_an_address_and_a_phone_number()
    {
        var email = RunningApp.NewEmail();
        using var owner = app.NewBrowser();
        await owner.RegisterAsync("Slordig", email);
        (string Name, string Address, string Phone, string Message)[] wrong =
        [
            ("", "Straat 1", "03 123 45 67", "Enter the name of the shop."),
            (Shop.PlaceholderName, "Straat 1", "03 123 45 67", "Enter the name of the shop."),
            (new string('a', 101), "Straat 1", "03 123 45 67", "The name has at most 100 characters."),
            ("Zaak", "   ", "03 123 45 67", "Enter the address of the shop."),
            ("Zaak", new string('a', 201), "03 123 45 67", "The address has at most 200 characters."),
            ("Zaak", "Straat 1", "", "Enter a phone number"),
            ("Zaak", "Straat 1", "bel maar", "Enter a phone number"),
        ];

        foreach (var (name, address, phone, message) in wrong)
        {
            var answer = await SendAsync(owner, name, address, phone);

            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            Assert.Contains(message, WebUtility.HtmlDecode(await answer.Content.ReadAsStringAsync()));
        }

        Assert.Null(await RequestOfAsync(email));
    }

    [Theory]
    [InlineData("03 123 45 67", true)]
    [InlineData("+32 470 12 34 56", true)]
    [InlineData("+32 (0)470/12.34.56", true)]
    [InlineData("0470-123456", true)]
    [InlineData("", false)]
    [InlineData("123 45 67", false)]
    [InlineData("0470 12 34 56 78 90 12", false)]
    [InlineData("0470 12 34 56 na 18u", false)]
    [InlineData("32+470123456", false)]
    public void A_phone_number_is_digits_with_the_usual_signs_between_them(string phone, bool valid) =>
        Assert.Equal(valid, PhoneNumber.IsValid(phone));

    [Fact]
    public async Task Sending_it_again_changes_the_request_and_sends_no_second_email()
    {
        using var owner = await ApplyAsync("Oude Naam");
        var toAdmin = Mails(ShopMail.Received).Count;

        var changed = await SendAsync(owner.Browser, "Nieuwe Naam", "Nieuwstraat 2, 9000 Gent", "0470 12 34 56");

        Assert.Equal(Form, changed.Headers.Location!.ToString());
        Assert.Contains("Your changes are saved.", WebUtility.HtmlDecode(await owner.Browser.PageAsync(Form)));
        var request = (await RequestOfAsync(owner.Email))!;
        Assert.Equal(
            (owner.RequestId, "Nieuwe Naam", "Nieuwstraat 2, 9000 Gent", "0470 12 34 56"),
            (request.Id, request.Name, request.Address, request.Phone));
        Assert.Equal(toAdmin, Mails(ShopMail.Received).Count);
    }

    [Fact]
    public async Task Deleting_the_account_deletes_its_request()
    {
        using var owner = await ApplyAsync("Weg Ermee");

        await owner.Browser.PostAsync("/Account/Delete", await owner.Browser.PageAsync("/Account/Delete"));

        using var scope = app.CreateScope(shopId: null);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.ShopRequests.AnyAsync(request => request.Id == owner.RequestId));
    }

    // ---- Finding the form again

    [Fact]
    public async Task An_account_without_a_card_is_pointed_to_the_form_and_a_barber_is_not()
    {
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Nog Niets", RunningApp.NewEmail());
        using var shop = await app.OpenShopAsync();

        Assert.Contains("href=\"/ShopRequest\"", await customer.PageAsync("/Cards"));
        Assert.DoesNotContain("href=\"/ShopRequest\"", await shop.Barber.PageAsync("/Cards"));
    }

    [Fact]
    public async Task A_customer_with_a_card_still_starts_there_while_their_request_waits()
    {
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Klant En Kapper");

        await SendAsync(customer.Phone, "Eigen Zaak", "Straat 3", "03 123 45 67");

        Assert.NotNull(await RequestOfAsync(customer.Email));
        Assert.Equal($"/Shops/{shop.Id}", (await customer.Phone.GetAsync("/")).Headers.Location!.ToString());
    }

    // ---- Helpers

    // A new account that sent a request, with the language its phone asks for.
    private async Task<Applicant> ApplyAsync(string shopName, string? language = null)
    {
        var email = RunningApp.NewEmail();
        var browser = app.NewBrowser();
        if (language is not null)
        {
            browser.Speaks(language);
        }

        await browser.RegisterAsync("Aanvrager", email);
        var sent = await SendAsync(browser, shopName, "Straat 1, 1000 Brussel", "02 123 45 67");
        Assert.Equal(HttpStatusCode.Redirect, sent.StatusCode);
        return new Applicant(email, (await RequestOfAsync(email))!.Id, browser);
    }

    private static async Task<HttpResponseMessage> SendAsync(Browser browser, string name, string address, string phone) =>
        await browser.PostAsync(
            Form, await browser.PageAsync(Form), ("Name", name), ("Address", address), ("Phone", phone));

    private List<SentShopMail> Mails(ShopMail kind) => app.ShopMails.Sent.Where(mail => mail.Kind == kind).ToList();

    private async Task<ShopRequest?> RequestOfAsync(string email)
    {
        using var scope = app.CreateScope(shopId: null);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.ShopRequests
            .AsNoTracking()
            .SingleOrDefaultAsync(request => db.Users.Any(user => user.Id == request.AccountId && user.Email == email));
    }

    private async Task<Shop?> ShopRunByAsync(string email)
    {
        using var scope = app.CreateScope(shopId: null);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var address = email.ToUpperInvariant();
        return await db.Shops
            .AsNoTracking()
            .SingleOrDefaultAsync(shop => db.ShopAdmins.Any(a => a.ShopId == shop.Id && a.NormalizedEmail == address));
    }

    private async Task<int> CountShopsAsync()
    {
        using var scope = app.CreateScope(shopId: null);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Shops.CountAsync();
    }

    private sealed record Applicant(string Email, int RequestId, Browser Browser) : IDisposable
    {
        public void Dispose() => Browser.Dispose();
    }
}
