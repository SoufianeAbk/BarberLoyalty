using System.Net;
using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Shops;

// The pages of the platform admin, over HTTP.
public class PlatformPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    private const string Shops = "/Platform/Shops";

    [Fact]
    public async Task Only_the_platform_admin_gets_to_the_platform()
    {
        var admin = await app.AdminAsync();
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Geen Beheerder");
        using var visitor = app.NewBrowser();
        var shops = await CountShopsAsync();

        foreach (var someone in new[] { shop.Barber, customer.Phone })
        {
            var page = await someone.PageAsync("/Scan");
            HttpResponseMessage[] answers =
            [
                await someone.GetAsync("/Platform"),
                await someone.GetAsync(Shops),
                await someone.GetAsync($"{Shops}/Details/{shop.Id}"),
                await someone.PostAsync(
                    $"{Shops}/Create", page, ("New.Name", "Stiekem"), ("New.BarberEmail", RunningApp.NewEmail())),
                await someone.PostAsync($"{Shops}/Invite/{Shop.FirstId}", page, ("email", shop.Email)),
                await someone.PostAsync($"{Shops}/RemoveAdmin/{Shop.FirstId}", page, ("email", RunningApp.AdminEmail)),
                await someone.PostAsync($"{Shops}/Disable/{shop.Id}", page),
                await someone.PostAsync($"{Shops}/Disable/{Shop.FirstId}", page),
                await someone.PostAsync($"{Shops}/Enable/{shop.Id}", page),
                await someone.GetAsync($"{Shops}/Delete/{shop.Id}"),
                await someone.PostAsync($"{Shops}/Delete/{shop.Id}", page),
            ];

            Assert.All(answers, answer => Assert.Equal("/Account/AccessDenied", answer.Headers.Location!.AbsolutePath));
            Assert.DoesNotContain("href=\"/Platform\"", page);
        }

        var signIn = await visitor.GetAsync(Shops);
        Assert.Equal("/Account/Login", signIn.Headers.Location!.AbsolutePath);
        // Nothing changed: no shop was added, switched off or deleted, and shop 1 is still run by
        // the same person only.
        Assert.Equal(shops, await CountShopsAsync());
        Assert.Equal(0, await CountDisabledShopsAsync());
        Assert.Equal([RunningApp.AdminEmail.ToUpperInvariant()], await BarbersOfAsync(Shop.FirstId));
        Assert.Contains("href=\"/Platform\"", await admin.PageAsync("/Platform"));
    }

    [Fact]
    public async Task The_shops_are_shown_with_totals_and_no_customer()
    {
        var admin = await app.AdminAsync();
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Zeer Private Klant");

        var list = await admin.PageAsync(Shops);
        var details = await admin.PageAsync($"{Shops}/Details/{shop.Id}");

        foreach (var page in new[] { list, details })
        {
            Assert.DoesNotContain("Zeer Private Klant", page);
            Assert.DoesNotContain(customer.Email, page, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Matches($@"href=""{Shops}/Details/{shop.Id}""[\s\S]*?Customers: 1 · Visits: 1", list);
        // Who runs a shop shows on its own page.
        Assert.Contains(shop.Email, details);
        Assert.DoesNotContain(shop.Email, list);

        // Whoever runs a shop is not one of its customers.
        await admin.PostAsync($"{Shops}/Invite/{shop.Id}", details, ("email", customer.Email));
        Assert.Contains("Customers: 0", await admin.PageAsync($"{Shops}/Details/{shop.Id}"));
    }

    [Fact]
    public async Task A_new_shop_gets_an_invitation_and_its_barber_signs_in()
    {
        var admin = await app.AdminAsync();
        var email = RunningApp.NewEmail();

        var created = await admin.PostAsync(
            $"{Shops}/Create",
            await admin.PageAsync(Shops),
            ("New.Name", "  Kapper Nieuw  "),
            ("New.BarberEmail", email));

        var target = created.Headers.Location!.ToString();
        Assert.StartsWith($"{Shops}/Details/", target);
        var details = await admin.PageAsync(target);
        Assert.Contains($"Kapper Nieuw is ready. We emailed an invitation to {email}.", details);
        var invitation = Assert.Single(app.Invitations.Sent, sent => sent.Email == email);
        Assert.Equal(new SentInvitation(email, "Kapper Nieuw", app.Address), invitation);

        // They sign in with that address, without registering, and are at their own counter.
        using var barber = app.NewBrowser();
        var answer = await barber.SignInAsync(email);
        Assert.Equal("/Admin", answer.Headers.Location!.ToString());
        Assert.Contains("value=\"Kapper Nieuw\"", await barber.PageAsync("/Admin/Settings"));
        Assert.Contains("No customers yet.", await barber.PageAsync("/Admin/Customers"));
    }

    [Theory]
    [InlineData("", "kapper@example.test", "Enter the name of the shop.")]
    [InlineData(Shop.PlaceholderName, "kapper@example.test", "Enter the name of the shop.")]
    [InlineData("Zonder Adres", "geen adres", "Enter a valid email address.")]
    public async Task A_new_shop_needs_a_name_and_an_email_address(string name, string email, string complaint)
    {
        var admin = await app.AdminAsync();
        var shops = await CountShopsAsync();

        var answer = await admin.PostAsync(
            $"{Shops}/Create", await admin.PageAsync(Shops), ("New.Name", name), ("New.BarberEmail", email));

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains(complaint, await answer.Content.ReadAsStringAsync());
        Assert.Equal(shops, await CountShopsAsync());
        Assert.DoesNotContain(app.Invitations.Sent, sent => sent.Email == email);
    }

    [Fact]
    public async Task Someone_who_runs_a_shop_cannot_be_given_a_second_one()
    {
        var admin = await app.AdminAsync();
        using var shop = await app.OpenShopAsync();
        var page = await admin.PageAsync(Shops);
        var shops = await CountShopsAsync();

        // Typed another way, it is still the same address.
        var refused = await admin.PostAsync(
            $"{Shops}/Create", page, ("New.Name", "Tweede Zaak"), ("New.BarberEmail", shop.Email.ToUpperInvariant()));
        await admin.PostAsync($"{Shops}/Invite/{Shop.FirstId}", page, ("email", shop.Email));

        Assert.Contains("This email address already runs another shop.", await refused.Content.ReadAsStringAsync());
        Assert.Contains(
            "This email address already runs another shop.",
            await admin.PageAsync($"{Shops}/Details/{Shop.FirstId}"));
        Assert.Equal(shops, await CountShopsAsync());
        Assert.Equal([RunningApp.AdminEmail.ToUpperInvariant()], await BarbersOfAsync(Shop.FirstId));
        Assert.DoesNotContain(app.Invitations.Sent, sent => sent.Email.Equals(shop.Email, StringComparison.OrdinalIgnoreCase));

        // Inviting them to the shop they run just sends the email again.
        await admin.PostAsync($"{Shops}/Invite/{shop.Id}", page, ("email", shop.Email));

        var again = await admin.PageAsync($"{Shops}/Details/{shop.Id}");
        Assert.Contains($"{shop.Email} already runs this shop. We emailed the invitation again.", again);
        Assert.Single(app.Invitations.Sent, sent => sent.Email == shop.Email);
        Assert.Single(await BarbersOfAsync(shop.Id));
    }

    [Fact]
    public async Task A_second_barber_runs_the_same_shop_and_no_other()
    {
        var admin = await app.AdminAsync();
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Klant Voor Twee Kappers");
        var email = RunningApp.NewEmail();

        await admin.PostAsync($"{Shops}/Invite/{shop.Id}", await admin.PageAsync(Shops), ("email", email));

        Assert.Contains($"We emailed an invitation to {email}.", await admin.PageAsync($"{Shops}/Details/{shop.Id}"));
        using var colleague = app.NewBrowser();
        await colleague.SignInAsync(email);
        Assert.Contains("Klant Voor Twee Kappers", await colleague.PageAsync("/Admin/Customers"));
        Assert.DoesNotContain("Klant Voor Twee Kappers", await admin.PageAsync("/Admin/Customers"));
    }

    [Fact]
    public async Task A_shop_is_there_even_when_the_invitation_cannot_be_sent()
    {
        var admin = await app.AdminAsync();
        var email = RunningApp.NewEmail();

        app.Invitations.Works = false;
        try
        {
            var created = await admin.PostAsync(
                $"{Shops}/Create",
                await admin.PageAsync(Shops),
                ("New.Name", "Post Staakt"),
                ("New.BarberEmail", email));

            var details = await admin.PageAsync(created.Headers.Location!.ToString());
            Assert.Contains("but the email could not be sent", details);
            Assert.Contains(email, details);
        }
        finally
        {
            app.Invitations.Works = true;
        }

        using var barber = app.NewBrowser();
        await barber.SignInAsync(email);
        Assert.Contains("value=\"Post Staakt\"", await barber.PageAsync("/Admin/Settings"));
    }

    [Fact]
    public async Task Removing_a_barber_closes_their_live_screen_and_ends_their_access()
    {
        var admin = await app.AdminAsync();
        using var leaving = await app.OpenShopAsync();
        using var staying = await app.OpenShopAsync();
        using var screen = await LiveSocket.OpenAsync(leaving.Barber);
        using var otherScreen = await LiveSocket.OpenAsync(staying.Barber);
        var page = await admin.PageAsync($"{Shops}/Details/{leaving.Id}");

        // The barber of another shop cannot be removed by way of this one.
        var wrong = await admin.PostAsync($"{Shops}/RemoveAdmin/{leaving.Id}", page, ("email", staying.Email));
        var removed = await admin.PostAsync($"{Shops}/RemoveAdmin/{leaving.Id}", page, ("email", leaving.Email));

        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
        Assert.Equal($"{Shops}/Details/{leaving.Id}", removed.Headers.Location!.ToString());
        Assert.True(await screen.IsClosedByServerAsync(), "The screen of the removed barber is still connected.");
        Assert.Equal(HttpStatusCode.Forbidden, (await LiveConnection.NegotiateAsync(leaving.Barber)).StatusCode);
        var customers = await leaving.Barber.GetAsync("/Admin/Customers");
        Assert.Equal("/Account/AccessDenied", customers.Headers.Location!.AbsolutePath);
        var after = await admin.PageAsync($"{Shops}/Details/{leaving.Id}");
        Assert.Contains($"{leaving.Email} no longer runs this shop.", after);
        Assert.Contains("Nobody runs this shop yet.", after);

        // The screen of the other shop stays open, and gets that shop's visits.
        using var customer = await app.NewCustomerAsync(staying.Id, "Komt Nog Langs");
        await otherScreen.ReceiveAsync("Komt Nog Langs");
        await staying.Barber.PageAsync("/Admin/Customers");
    }

    [Fact]
    public async Task A_platform_admin_who_runs_no_shop_starts_at_the_shops()
    {
        // An app of its own, because here the platform admin stops running shop 1.
        var platform = new RunningApp();
        await platform.InitializeAsync();
        try
        {
            var admin = await platform.AdminAsync();
            var page = await admin.PageAsync($"{Shops}/Details/{Shop.FirstId}");

            await admin.PostAsync($"{Shops}/RemoveAdmin/{Shop.FirstId}", page, ("email", RunningApp.AdminEmail));

            var start = await admin.GetAsync("/");
            Assert.Equal("/Platform", start.Headers.Location!.ToString());
            Assert.Contains("Nobody runs this shop yet", await admin.PageAsync("/Platform"));
            var counter = await admin.GetAsync("/Admin/Customers");
            Assert.Equal("/Account/AccessDenied", counter.Headers.Location!.AbsolutePath);
        }
        finally
        {
            await platform.DisposeAsync();
        }
    }

    private async Task<int> CountShopsAsync()
    {
        using var scope = app.CreateScope(shopId: null);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Shops.CountAsync();
    }

    private async Task<int> CountDisabledShopsAsync()
    {
        using var scope = app.CreateScope(shopId: null);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Shops
            .CountAsync(shop => shop.DisabledAt != null);
    }

    private async Task<List<string>> BarbersOfAsync(int shopId)
    {
        using var scope = app.CreateScope(shopId: null);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ShopAdmins
            .Where(admin => admin.ShopId == shopId)
            .Select(admin => admin.NormalizedEmail)
            .ToListAsync();
    }
}
