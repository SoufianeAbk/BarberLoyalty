using System.Net;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Shops;

// The settings of a shop, over HTTP: only its own barber changes them, and a change leaves what
// already happened on a card as it was.
public class ShopSettingsPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    private const string Settings = "/Admin/Settings";

    [Fact]
    public async Task A_barber_changes_their_own_shop_and_no_other()
    {
        var first = await app.AdminAsync();
        var untouched = await ShopAsync(Shop.FirstId);
        using var shop = await app.OpenShopAsync();

        // A shop number in the request means nothing: it is always the shop of who is signed in.
        var saved = await shop.Barber.PostAsync(
            $"{Settings}?id={Shop.FirstId}&shopId={Shop.FirstId}",
            await shop.Barber.PageAsync(Settings),
            ("Id", $"{Shop.FirstId}"),
            ("ShopId", $"{Shop.FirstId}"),
            ("Name", "  Knip & Klaar  "),
            ("ContactEmail", "vragen@example.test"),
            ("PointsNeeded", "5"),
            ("Reward", "haircut + beard trim"));

        Assert.Equal(Settings, saved.Headers.Location!.ToString());
        var page = WebUtility.HtmlDecode(await shop.Barber.PageAsync(Settings));
        Assert.Contains("The settings are saved.", page);
        Assert.Contains("value=\"Knip & Klaar\"", page);
        Assert.Contains("value=\"haircut + beard trim\"", page);
        var theirs = await ShopAsync(shop.Id);
        Assert.Equal(
            ("Knip & Klaar", "vragen@example.test", 5, "haircut + beard trim"),
            (theirs.Name, theirs.ContactEmail, theirs.PointsNeeded, theirs.Reward));

        var after = await ShopAsync(Shop.FirstId);
        Assert.Equal(
            (untouched.Name, untouched.ContactEmail, untouched.PointsNeeded, untouched.Reward),
            (after.Name, after.ContactEmail, after.PointsNeeded, after.Reward));
        Assert.DoesNotContain("vragen@example.test", await first.PageAsync(Settings));
    }

    [Fact]
    public async Task A_shop_can_have_an_address_and_a_phone_number()
    {
        using var shop = await app.OpenShopAsync();
        using var other = await app.OpenShopAsync();

        var saved = await SaveAsync(("Address", "  Markt 5,  9000 Gent "), ("Phone", "09 123 45 67"));

        Assert.Equal(Settings, saved.Headers.Location!.ToString());
        var theirs = await ShopAsync(shop.Id);
        Assert.Equal(("Markt 5, 9000 Gent", "09 123 45 67"), (theirs.Address, theirs.Phone));
        Assert.Contains("value=\"09 123 45 67\"", await shop.Barber.PageAsync(Settings));
        // The other shop has nothing of it.
        Assert.Null((await ShopAsync(other.Id)).Address);
        Assert.DoesNotContain("Markt 5", await other.Barber.PageAsync(Settings));

        var wrong = await SaveAsync(("Phone", "bel maar"));
        Assert.Contains("Enter a phone number", await wrong.Content.ReadAsStringAsync());
        Assert.Equal("09 123 45 67", (await ShopAsync(shop.Id)).Phone);

        // Both may be left empty.
        await SaveAsync();
        var empty = await ShopAsync(shop.Id);
        Assert.Null(empty.Address);
        Assert.Null(empty.Phone);

        async Task<HttpResponseMessage> SaveAsync(params (string, string)[] fields) =>
            await shop.Barber.PostAsync(
                Settings,
                await shop.Barber.PageAsync(Settings),
                [("Name", "Met Adres"), ("PointsNeeded", "7"), .. fields]);
    }

    [Fact]
    public async Task Only_the_barber_of_a_shop_gets_to_its_settings()
    {
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Geen Kapper");
        using var visitor = app.NewBrowser();
        var form = await customer.Phone.PageAsync("/Scan");

        var look = await customer.Phone.GetAsync(Settings);
        var save = await customer.Phone.PostAsync(Settings, form, ("Name", "Gekaapt"), ("PointsNeeded", "1"));
        var signIn = await visitor.GetAsync(Settings);
        // Nor does a form sent from somewhere else save anything.
        var forged = await shop.Barber.PostWithoutTokenAsync(Settings, ("Name", "Gekaapt"), ("PointsNeeded", "1"));

        Assert.Equal("/Account/AccessDenied", look.Headers.Location!.AbsolutePath);
        Assert.Equal("/Account/AccessDenied", save.Headers.Location!.AbsolutePath);
        Assert.Equal("/Account/Login", signIn.Headers.Location!.AbsolutePath);
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        var kept = await ShopAsync(shop.Id);
        Assert.Equal(("Another shop", Shop.DefaultPointsNeeded), (kept.Name, kept.PointsNeeded));
    }

    [Theory]
    [InlineData("Name", "   ", "Enter the name of the shop.")]
    [InlineData("Name", Shop.PlaceholderName, "Enter the name of the shop.")]
    [InlineData("ContactEmail", "geen adres", "Enter a valid email address.")]
    [InlineData("PointsNeeded", "0", "Choose a number from 1 to 20.")]
    [InlineData("PointsNeeded", "21", "Choose a number from 1 to 20.")]
    public async Task A_wrong_value_saves_nothing(string field, string value, string complaint)
    {
        using var shop = await app.OpenShopAsync();
        var fields = new Dictionary<string, string>
        {
            ["Name"] = "Goede Naam",
            ["ContactEmail"] = "",
            ["PointsNeeded"] = "5",
            ["Reward"] = "",
            [field] = value,
        };

        var answer = await shop.Barber.PostAsync(
            Settings,
            await shop.Barber.PageAsync(Settings),
            [.. fields.Select(entry => (entry.Key, entry.Value))]);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains(complaint, await answer.Content.ReadAsStringAsync());
        var kept = await ShopAsync(shop.Id);
        Assert.Equal(("Another shop", Shop.DefaultPointsNeeded), (kept.Name, kept.PointsNeeded));
    }

    [Fact]
    public async Task A_name_or_reward_that_is_too_long_saves_nothing()
    {
        using var shop = await app.OpenShopAsync();

        var answer = await shop.Barber.PostAsync(
            Settings,
            await shop.Barber.PageAsync(Settings),
            ("Name", new string('n', Shop.MaxNameLength + 1)),
            ("PointsNeeded", "5"),
            ("Reward", new string('r', Shop.MaxRewardLength + 1)));

        var page = await answer.Content.ReadAsStringAsync();
        Assert.Contains("The name has at most 100 characters.", page);
        Assert.Contains("This text has at most 100 characters.", page);
        Assert.Null((await ShopAsync(shop.Id)).Reward);
    }

    [Fact]
    public async Task Changing_the_card_leaves_what_already_happened_on_it()
    {
        using var shop = await app.OpenShopAsync(pointsNeeded: 3);
        using var full = await app.NewCustomerAsync(shop.Id, "Volle Kaart");
        using var started = await app.NewCustomerAsync(shop.Id, "Pas Begonnen");
        await CorrectAsync(shop.Id, full.Id, 2);
        var card = $"/Shops/{shop.Id}";
        Assert.Contains(">3/3</p>", await full.Phone.PageAsync(card));

        await SaveAsync(shop, pointsNeeded: 5);

        // A full card stays full: the free visit was earned. Another one keeps its points.
        Assert.Contains(">5/5</p>", await full.Phone.PageAsync(card));
        Assert.Contains(">1/5</p>", await started.Phone.PageAsync(card));

        await SaveAsync(shop, pointsNeeded: 1);

        var page = await full.Phone.PageAsync(card);
        Assert.Contains(">1/1</p>", page);
        Assert.Contains(">1/1</p>", await started.Phone.PageAsync(card));
        // The history says what happened then, on the card as it was then.
        Assert.Contains(">1/3</span>", page);
        Assert.Contains(">3/3</span>", page);
        Assert.DoesNotContain(">1/1</span>", page);
        var atTheCounter = await shop.Barber.PageAsync($"/Admin/Customers/Details/{full.Id}");
        Assert.Contains("1/3", atTheCounter);
        Assert.Contains("3/3", atTheCounter);
    }

    [Fact]
    public async Task The_reward_of_a_shop_shows_at_that_shop_only()
    {
        var first = await app.AdminAsync();
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Twee Beloningen");
        await app.ScanAsync(Shop.FirstId, customer.Phone);

        await SaveAsync(shop, pointsNeeded: 2, reward: "a beard trim");

        var there = await customer.Phone.PageAsync($"/Shops/{shop.Id}");
        Assert.Contains("1 more visit, then this is free: a beard trim.", there);
        var atFirst = await customer.Phone.PageAsync($"/Shops/{Shop.FirstId}");
        Assert.Contains("6 more visits, then your next haircut is free.", atFirst);
        Assert.DoesNotContain("beard trim", atFirst);
        await CorrectAsync(shop.Id, customer.Id, 1);
        Assert.Contains(
            "The next visit is free: a beard trim.", await customer.Phone.PageAsync($"/Shops/{shop.Id}"));

        // The free visit itself: what the phone shows, and what the counter screen will show.
        var email = RunningApp.NewEmail();
        using var phone = app.NewBrowser();
        await phone.RegisterAsync("Gratis Vandaag", email);
        await app.JoinAsync(email, shop.Id);
        await CorrectAsync(shop.Id, await app.IdOfAsync(email), 2);

        var answer = await app.ScanAsync(shop.Id, phone);

        Assert.True(answer.GetProperty("isFreeVisit").GetBoolean());
        Assert.Equal("FREE: a beard trim", answer.GetProperty("freeText").GetString());
        Assert.Contains("data-msg-free=\"FREE: a beard trim\"", await CounterScreenAsync(shop.Id, shop.Barber));
        Assert.Contains("data-msg-free=\"FREE haircut &#x2B; gift\"", await CounterScreenAsync(Shop.FirstId, first));
    }

    private async Task<Shop> ShopAsync(int id)
    {
        using var scope = app.CreateScope(shopId: null);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Shops.AsNoTracking().SingleAsync(shop => shop.Id == id);
    }

    // The barber saves new settings through the page.
    private static async Task SaveAsync(ShopWithBarber shop, int pointsNeeded, string reward = "")
    {
        var saved = await shop.Barber.PostAsync(
            Settings,
            await shop.Barber.PageAsync(Settings),
            ("Name", "Another shop"),
            ("PointsNeeded", $"{pointsNeeded}"),
            ("Reward", reward));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
    }

    // A point the barber of this shop gives or takes.
    private async Task CorrectAsync(int shopId, string customer, int change)
    {
        using var scope = app.CreateScope(shopId);
        Assert.True(await scope.ServiceProvider.GetRequiredService<CardService>().TryCorrectAsync(customer, change));
    }

    // The screen with the QR code that a barber shows after pressing "New visit".
    private async Task<string> CounterScreenAsync(int shopId, Browser barber)
    {
        int code;
        using (var scope = app.CreateScope(shopId))
        {
            code = (await scope.ServiceProvider.GetRequiredService<VisitService>().CreateTokenAsync()).Id;
        }

        return await barber.PageAsync($"/Admin/Visits/Show/{code}");
    }
}
