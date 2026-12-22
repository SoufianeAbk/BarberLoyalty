using System.Net;
using System.Text.RegularExpressions;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Shops;

// The price list through the pages: the shop keeps it, its customers read it when they book, and
// another shop has nothing to do with it. Each test has shops of its own.
public class PriceListPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    private const string List = "/Admin/Prices";

    [Fact]
    public async Task The_shop_sets_its_prices_and_a_customer_sees_them_when_booking()
    {
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Leest Prijzen");
        var booking = $"/Shops/{shop.Id}/Appointments";

        Assert.Contains($"href=\"{List}\"", await shop.Barber.PageAsync("/Admin/Settings"));
        var empty = await shop.Barber.PageAsync(List);
        Assert.Contains("No prices added yet.", empty);
        // In the menu it is part of the settings.
        Assert.Matches("<a class=\"nav-link\"[^>]*aria-current=\"page\"[^>]*>(?:(?!</a>)[\\s\\S])*Settings</a>", empty);
        Assert.DoesNotContain("Price list", await customer.Phone.PageAsync(booking));

        var added = await AddAsync(shop, "  Haircut  & beard ", "27,50");
        await AddAsync(shop, "Beard", "€ 10");

        Assert.Equal(List, added.Headers.Location!.ToString());
        Assert.Contains("Beard is on the price list.", await shop.Barber.PageAsync(List));
        // In the order they were added.
        Assert.Equal(["Haircut & beard €27.50", "Beard €10"], Lines(await shop.Barber.PageAsync(List)));
        Assert.Equal(["Haircut & beard €27.50", "Beard €10"], Lines(await customer.Phone.PageAsync(booking)));
    }

    [Fact]
    public async Task The_shop_changes_a_price_and_takes_one_off_the_list()
    {
        using var shop = await app.OpenShopAsync();
        await AddAsync(shop, "Haircut", "20");
        await AddAsync(shop, "Beard", "10,50");
        var (haircut, beard) = (await IdOfAsync(shop.Id, "Haircut"), await IdOfAsync(shop.Id, "Beard"));

        var page = await shop.Barber.PageAsync($"{List}/Edit/{beard}");
        var changed = await shop.Barber.PostAsync($"{List}/Edit/{beard}", page, ("Name", "Beard trim"), ("Price", "12"));
        // The same name again is no other line.
        await shop.Barber.PostAsync($"{List}/Edit/{haircut}", page, ("Name", "Haircut"), ("Price", "22"));

        Assert.Contains("value=\"Beard\"", page);
        Assert.Contains("value=\"10.50\"", page);
        Assert.Equal(List, changed.Headers.Location!.ToString());
        Assert.Equal(["Haircut €22", "Beard trim €12"], Lines(await shop.Barber.PageAsync(List)));

        await shop.Barber.PostAsync($"{List}/Remove/{haircut}", page);

        var after = await shop.Barber.PageAsync(List);
        Assert.Contains("Haircut is no longer on the price list.", after);
        Assert.Equal(["Beard trim €12"], Lines(after));
        Assert.Equal(HttpStatusCode.NotFound, (await shop.Barber.GetAsync($"{List}/Edit/{haircut}")).StatusCode);
    }

    [Theory]
    [InlineData("", "20", "Type what you do")]
    [InlineData("Haircut", "", "Type an amount")]
    [InlineData("Haircut", "veel", "Type an amount")]
    [InlineData("Haircut", "0", "Type an amount")]
    [InlineData("BEARD", "20", "This is already on your price list.")]
    public async Task Something_wrong_is_said_and_what_was_typed_stays(string name, string price, string said)
    {
        using var shop = await app.OpenShopAsync();
        await AddAsync(shop, "Beard", "10");
        await AddAsync(shop, "Shave", "15");
        var shave = await IdOfAsync(shop.Id, "Shave");

        HttpResponseMessage[] answers =
        [
            await AddAsync(shop, name, price),
            await shop.Barber.PostAsync(
                $"{List}/Edit/{shave}", await shop.Barber.PageAsync(List), ("Name", name), ("Price", price)),
        ];

        foreach (var answer in answers)
        {
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            var page = await answer.Content.ReadAsStringAsync();
            Assert.Contains(said, page);
            // An empty field has no value at all.
            Assert.All(
                new[] { name, price }.Where(typed => typed.Length > 0),
                typed => Assert.Contains($"value=\"{typed}\"", page));
        }

        Assert.Equal(["Beard €10", "Shave €15"], Lines(await shop.Barber.PageAsync(List)));
    }

    [Fact]
    public async Task A_name_that_is_too_long_and_a_list_that_is_full_are_refused()
    {
        using var shop = await app.OpenShopAsync();
        using (var scope = app.CreateScope(shop.Id))
        {
            var prices = scope.ServiceProvider.GetRequiredService<PriceListService>();
            for (var line = 1; line <= PriceListService.MaxItems; line++)
            {
                Assert.Equal(PriceResult.Saved, await prices.AddAsync($"Line {line}", line));
            }
        }

        var tooLong = await AddAsync(shop, new string('a', PriceListItem.MaxNameLength + 1), "20");
        var full = await AddAsync(shop, "One more", "20");

        Assert.Contains("in at most 60 characters", await tooLong.Content.ReadAsStringAsync());
        Assert.Contains("The price list has room for 40 lines.", await full.Content.ReadAsStringAsync());
        Assert.Equal(PriceListService.MaxItems, Lines(await shop.Barber.PageAsync(List)).Count);
    }

    [Fact]
    public async Task A_second_shop_cannot_see_or_change_the_prices()
    {
        using var shop = await app.OpenShopAsync();
        using var other = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Klant Hier");
        using var elsewhere = await app.NewCustomerAsync(other.Id, "Klant Daar");
        await AddAsync(shop, "Haircut", "20");
        // The same name in another shop is a line of its own.
        await AddAsync(other, "Haircut", "35");
        var ours = await IdOfAsync(shop.Id, "Haircut");
        var theirPage = await other.Barber.PageAsync(List);

        Assert.Equal(["Haircut €35"], Lines(theirPage));
        Assert.Equal(["Haircut €35"], Lines(await elsewhere.Phone.PageAsync($"/Shops/{other.Id}/Appointments")));
        HttpResponseMessage[] attempts =
        [
            await other.Barber.GetAsync($"{List}/Edit/{ours}"),
            await other.Barber.PostAsync($"{List}/Edit/{ours}", theirPage, ("Name", "Gekaapt"), ("Price", "1")),
            await other.Barber.PostAsync($"{List}/Remove/{ours}", theirPage),
            // A customer sees the prices of a shop where they have a card, and of no other.
            await elsewhere.Phone.GetAsync($"/Shops/{shop.Id}/Appointments"),
        ];
        Assert.All(attempts, answer => Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode));

        // A shop number in the request means nothing: it is always the shop of who is signed in.
        await other.Barber.PostAsync(
            $"{List}?shopId={shop.Id}", theirPage, ("ShopId", $"{shop.Id}"), ("Name", "Binnengesmokkeld"), ("Price", "1"));
        Assert.Contains("Binnengesmokkeld €1", Lines(await other.Barber.PageAsync(List)));

        Assert.Equal(["Haircut €20"], Lines(await shop.Barber.PageAsync(List)));
        Assert.Equal(["Haircut €20"], Lines(await customer.Phone.PageAsync($"/Shops/{shop.Id}/Appointments")));
    }

    [Fact]
    public async Task Only_the_barber_changes_the_prices_and_only_from_the_page_itself()
    {
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Wil Korting");
        using var stranger = app.NewBrowser();
        await AddAsync(shop, "Haircut", "20");
        var haircut = await IdOfAsync(shop.Id, "Haircut");
        var page = await customer.Phone.PageAsync($"/Shops/{shop.Id}/Appointments");

        HttpResponseMessage[] refused =
        [
            await customer.Phone.GetAsync(List),
            await customer.Phone.PostAsync($"{List}/Edit/{haircut}", page, ("Name", "Haircut"), ("Price", "1")),
            await customer.Phone.PostAsync($"{List}/Remove/{haircut}", page),
        ];
        var unknown = await stranger.GetAsync(List);
        HttpResponseMessage[] forged =
        [
            await shop.Barber.PostWithoutTokenAsync(List, ("Name", "Zonder Token"), ("Price", "1")),
            await shop.Barber.PostWithoutTokenAsync($"{List}/Edit/{haircut}", ("Name", "Zonder Token"), ("Price", "1")),
            await shop.Barber.PostWithoutTokenAsync($"{List}/Remove/{haircut}"),
        ];

        Assert.All(refused, answer => Assert.Equal("/Account/AccessDenied", answer.Headers.Location!.AbsolutePath));
        Assert.Equal("/Account/Login", unknown.Headers.Location!.AbsolutePath);
        Assert.All(forged, answer => Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode));
        Assert.Equal(["Haircut €20"], Lines(await shop.Barber.PageAsync(List)));
    }

    [Theory]
    [InlineData("nl-BE", "Prijslijst", "Knipbeurt €\u00A020,50")]
    [InlineData("fr-BE", "Tarifs", "Knipbeurt 20,50\u00A0€")]
    public async Task The_list_is_in_the_language_of_the_phone(string language, string title, string line)
    {
        using var shop = await app.OpenShopAsync();
        await AddAsync(shop, "Knipbeurt", "20.50");
        var email = RunningApp.NewEmail();
        using var phone = app.NewBrowser();
        phone.Speaks(language);
        await phone.RegisterAsync("Leest Mee", email);
        await app.JoinAsync(email, shop.Id);

        var page = await phone.PageAsync($"/Shops/{shop.Id}/Appointments");

        Assert.Contains(title, page);
        Assert.Equal([line], Lines(page));
    }

    [Fact]
    public async Task A_disabled_shop_shows_no_prices()
    {
        using var shop = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Staat Voor Niets");
        await AddAsync(shop, "Haircut", "20");
        using (var scope = app.CreateScope(shopId: null))
        {
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<PlatformShopService>().DisableAsync(shop.Id));
        }

        Assert.Empty(Lines(await customer.Phone.PageAsync($"/Shops/{shop.Id}/Appointments")));
    }

    // ---- Helpers

    // Adds a line on the page for it, as the shop does.
    private static async Task<HttpResponseMessage> AddAsync(ShopWithBarber shop, string name, string price) =>
        await shop.Barber.PostAsync(List, await shop.Barber.PageAsync(List), ("Name", name), ("Price", price));

    private async Task<int> IdOfAsync(int shopId, string name)
    {
        using var scope = app.CreateScope(shopId);
        var list = await scope.ServiceProvider.GetRequiredService<PriceListService>().ListAsync();
        return list.Single(item => item.Name == name).Id;
    }

    // The lines of the price list on a page: what it is and what it costs.
    private static List<string> Lines(string page) =>
        Regex.Matches(page, "class=\"price-name\">([^<]*)</span>\\s*<span class=\"accent price-amount\">([^<]*)<")
            .Select(match => WebUtility.HtmlDecode($"{match.Groups[1].Value} {match.Groups[2].Value}"))
            .ToList();
}
