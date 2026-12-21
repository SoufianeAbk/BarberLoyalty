using System.Net;
using System.Text.Json;
using BarberLoyalty.Web.Areas.Admin.Controllers;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Shops;

// Two shops in the running app, over HTTP: shop 1, run by the admin of the tests, and another one
// that each test opens for itself, with a barber of its own.
public class TwoShopsPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    private static DateOnly Tomorrow => ShopCalendar.DayOf(DateTimeOffset.UtcNow).AddDays(1);

    private static string Day => $"{Tomorrow:yyyy-MM-dd}";

    // ---- What a barber sees

    [Fact]
    public async Task Each_barber_sees_only_their_own_customers_and_agenda()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync();
        using var ours = await CustomerOfAsync(Shop.FirstId, "Alleen Zaak Een");
        using var theirs = await CustomerOfAsync(other.Id, "Alleen Zaak Twee");
        await BookAsync(Shop.FirstId, ours.Id, new TimeOnly(10, 0), "Eenstraat 1, 9000 Gent");
        await BookAsync(other.Id, theirs.Id, new TimeOnly(10, 0), "Tweestraat 2, 9000 Gent");

        foreach (var path in new[] { "/Admin/Customers", $"/Admin/Agenda?day={Day}", "/Admin/Agenda/PrivateVisits" })
        {
            var page = await first.PageAsync(path);
            Assert.Contains("Alleen Zaak Een", page);
            Assert.DoesNotContain("Alleen Zaak Twee", page);
            Assert.DoesNotContain("Tweestraat", page);

            var otherPage = await other.Barber.PageAsync(path);
            Assert.Contains("Alleen Zaak Twee", otherPage);
            Assert.DoesNotContain("Alleen Zaak Een", otherPage);
            Assert.DoesNotContain("Eenstraat", otherPage);
        }

        Assert.Contains(
            "No customer matches this search.", await first.PageAsync("/Admin/Customers?search=Zaak%20Twee"));
    }

    // The app is the same for everyone, so the top of the page says whose shop it is.
    [Fact]
    public async Task At_the_top_stands_the_name_of_the_shop_itself()
    {
        using var left = await OpenShopAsync();
        using var right = await OpenShopAsync();
        await NameAsync(left.Id, "Zaak Links");
        await NameAsync(right.Id, "Zaak Rechts");
        using var customer = await CustomerOfAsync(left.Id, "Komt Links");

        var forBarber = await left.Barber.PageAsync("/Admin");
        var forNeighbour = await right.Barber.PageAsync("/Admin");
        var forCustomer = await customer.Phone.PageAsync($"/Shops/{left.Id}");
        using var visitor = app.NewBrowser();
        var forVisitor = await visitor.PageAsync("/");

        Assert.Contains("class=\"brand-name\">Zaak Links</span>", forBarber);
        Assert.Contains("Powered by BarberLoyalty", forBarber);
        Assert.DoesNotContain("Zaak Rechts", forBarber);
        Assert.Contains("class=\"brand-name\">Zaak Rechts</span>", forNeighbour);
        Assert.DoesNotContain("Zaak Links", forNeighbour);
        Assert.Contains("class=\"brand-name\">Zaak Links</span>", forCustomer);
        Assert.Contains("class=\"brand-name\">BarberLoyalty</span>", forVisitor);
        Assert.DoesNotContain("Powered by", forVisitor);
    }

    [Fact]
    public async Task A_barber_cannot_open_change_or_remove_anything_of_another_shop()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync();
        using var theirs = await CustomerOfAsync(other.Id, "Van De Buren");
        await BookAsync(other.Id, theirs.Id, new TimeOnly(11, 0));
        var theirCode = await NewCodeAsync(other.Id);
        var form = await first.PageAsync("/Admin/Customers");
        var id = theirs.Id;

        HttpResponseMessage[] answers =
        [
            await first.GetAsync($"/Admin/Customers/Details/{id}"),
            await first.PostAsync($"/Admin/Customers/Correct/{id}", form, ("change", "1")),
            await first.PostAsync($"/Admin/Customers/PaperCard/{id}", form, ("points", "7")),
            await first.GetAsync($"/Admin/Customers/Delete/{id}"),
            await first.PostAsync($"/Admin/Customers/Delete/{id}", form),
            await first.GetAsync($"/Admin/Visits/Show/{theirCode.Id}"),
            await first.GetAsync($"/Admin/Visits/Status/{theirCode.Id}"),
        ];
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode));

        // Cancelling their appointment does nothing either.
        var appointment = await AppointmentOfAsync(other.Id, id);
        await first.PostAsync($"/Admin/Agenda/Cancel/{appointment}", form, ("day", Day));

        // At their own shop everything is as it was.
        Assert.Contains("1/7", await other.Barber.PageAsync($"/Admin/Customers/Details/{id}"));
        Assert.Contains("Van De Buren", await other.Barber.PageAsync($"/Admin/Agenda?day={Day}"));
    }

    [Fact]
    public async Task Removing_a_customer_takes_away_their_card_at_that_shop_only()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync();
        using var customer = await CustomerOfAsync(Shop.FirstId, "Komt In Twee Zaken");
        await ScanAtAsync(other.Id, customer.Phone);
        await BookAsync(other.Id, customer.Id, new TimeOnly(12, 0));

        var confirm = await first.PageAsync($"/Admin/Customers/Delete/{customer.Id}");
        await first.PostAsync($"/Admin/Customers/Delete/{customer.Id}", confirm);

        var gone = await first.GetAsync($"/Admin/Customers/Details/{customer.Id}");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        // The other shop keeps what it had, and the account is still there, with that card.
        Assert.Contains("1/7", await other.Barber.PageAsync($"/Admin/Customers/Details/{customer.Id}"));
        Assert.Contains("Komt In Twee Zaken", await other.Barber.PageAsync($"/Admin/Agenda?day={Day}"));
        Assert.Contains("1/7", await customer.Phone.PageAsync($"/Shops/{other.Id}"));
        var oldCard = await customer.Phone.GetAsync($"/Shops/{Shop.FirstId}");
        Assert.Equal(HttpStatusCode.NotFound, oldCard.StatusCode);
    }

    [Fact]
    public async Task Deleting_the_account_takes_the_cards_at_every_shop_with_it()
    {
        using var other = await OpenShopAsync();
        using var customer = await CustomerOfAsync(Shop.FirstId, "Overal Weg");
        await ScanAtAsync(other.Id, customer.Phone);
        await BookAsync(other.Id, customer.Id, new TimeOnly(13, 0));

        await customer.Phone.PostAsync("/Account/Delete", await customer.Phone.PageAsync("/Account/Delete"));

        using var scope = app.CreateScope(shopId: null);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Users.AnyAsync(user => user.Id == customer.Id));
        // Across shops on purpose: nothing may be left anywhere.
        Assert.False(await db.ShopCustomers.IgnoreQueryFilters().AnyAsync(row => row.CustomerId == customer.Id));
        Assert.False(await db.Visits.IgnoreQueryFilters().AnyAsync(row => row.CustomerId == customer.Id));
        Assert.False(await db.Appointments.IgnoreQueryFilters().AnyAsync(row => row.CustomerId == customer.Id));
    }

    [Fact]
    public async Task A_visit_reaches_the_screen_of_its_own_shop_and_no_other()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync();
        var screen = await LiveConnection.OpenAsync(first);
        var otherScreen = await LiveConnection.OpenAsync(other.Barber);

        using var anna = await CustomerOfAsync(Shop.FirstId, "Anna Bij Een");
        using var boris = await CustomerOfAsync(other.Id, "Boris Bij Twee");
        using var carla = await CustomerOfAsync(Shop.FirstId, "Carla Bij Een");

        // Messages arrive in the order they were sent, so a visit that went to the wrong screen
        // would be in front of the one waited for.
        Assert.DoesNotContain("Anna Bij Een", await otherScreen.ReceiveAsync("Boris Bij Twee"));
        var atFirst = await screen.ReceiveAsync("Carla Bij Een");
        Assert.Contains("Anna Bij Een", atFirst);
        Assert.DoesNotContain("Boris Bij Twee", atFirst);

        using var dirk = await CustomerOfAsync(other.Id, "Dirk Bij Twee");
        Assert.DoesNotContain("Carla Bij Een", await otherScreen.ReceiveAsync("Dirk Bij Twee"));
    }

    // ---- Who may do what

    [Fact]
    public async Task A_barber_runs_their_own_shop_but_not_the_platform()
    {
        using var other = await OpenShopAsync();
        using var customer = await CustomerOfAsync(other.Id, "Gewone Klant");
        var page = await other.Barber.PageAsync("/Admin/Customers");
        var shops = await CountShopsAsync();

        // Making shops is for the platform admin, in the test tool too.
        var answer = await other.Barber.PostAsync("/Admin/DevTools/AddSecondShop", page);

        Assert.Equal("/Account/AccessDenied", answer.Headers.Location!.AbsolutePath);
        Assert.DoesNotContain("Add a second test shop", page);
        Assert.Equal(shops, await CountShopsAsync());
        // And their customer cannot open the pages of the shop.
        var asCustomer = await customer.Phone.GetAsync("/Admin/Customers");
        Assert.Equal("/Account/AccessDenied", asCustomer.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task Taking_a_barber_away_from_a_shop_ends_their_access_at_once()
    {
        using var other = await OpenShopAsync();
        await other.Barber.PageAsync("/Admin/Customers");

        using (var scope = app.CreateScope(other.Id))
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.ShopAdmins.Where(row => row.ShopId == other.Id).ExecuteDeleteAsync();
        }

        // Still signed in, with the same cookie, but not a barber any more.
        var answer = await other.Barber.GetAsync("/Admin/Customers");
        Assert.Equal("/Account/AccessDenied", answer.Headers.Location!.AbsolutePath);
        Assert.Equal(HttpStatusCode.Forbidden, (await LiveConnection.NegotiateAsync(other.Barber)).StatusCode);
    }

    [Fact]
    public async Task The_platform_admin_has_no_way_into_the_customers_of_a_shop_they_do_not_run()
    {
        // An app of its own, because here the platform admin stops running shop 1.
        var platform = new RunningApp();
        await platform.InitializeAsync();
        try
        {
            var admin = await platform.AdminAsync();
            using (var scope = platform.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                db.ShopAdmins.RemoveRange(await db.ShopAdmins.ToListAsync());
                db.ShopAdmins.Add(new ShopAdmin { ShopId = Shop.FirstId, NormalizedEmail = "BARBER@EXAMPLE.TEST" });
                await db.SaveChangesAsync();
            }

            foreach (var path in new[] { "/Admin", "/Admin/Customers", "/Admin/Agenda" })
            {
                var answer = await admin.GetAsync(path);
                Assert.Equal("/Account/AccessDenied", answer.Headers.Location!.AbsolutePath);
            }

            Assert.Equal(HttpStatusCode.Forbidden, (await LiveConnection.NegotiateAsync(admin)).StatusCode);
        }
        finally
        {
            await platform.DisposeAsync();
        }
    }

    [Fact]
    public async Task An_invited_barber_signs_in_without_registering_and_a_stranger_gets_no_code()
    {
        var invited = NewEmail();
        var stranger = NewEmail();
        await app.AddShopAsync(invited);
        using var barber = app.NewBrowser();
        using var visitor = app.NewBrowser();

        var login = await visitor.PageAsync("/Account/Login");
        var refused = await visitor.PostAsync("/Account/Login", login, ("Email", stranger));
        var answer = await barber.SignInAsync(invited);

        Assert.Equal("/Admin", answer.Headers.Location!.ToString());
        Assert.Contains("No customers yet.", await barber.PageAsync("/Admin/Customers"));
        // The stranger sees the same page as the barber did, but nothing was sent.
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("Enter your code", await refused.Content.ReadAsStringAsync());
        Assert.Null(app.CodeSentTo(stranger));
    }

    // ---- Joining a shop

    [Fact]
    public async Task Joining_asks_first_and_only_that_shop_gets_to_see_the_customer()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync();
        var email = NewEmail();
        using var phone = app.NewBrowser();
        await phone.RegisterAsync("Eerst Vragen", email);
        var code = await NewCodeAsync(other.Id);
        var scanner = await phone.PageAsync("/Scan");

        var asked = await JsonAsync(await phone.PostAsync("/Scan/Redeem", scanner, ("code", code.Code)));

        Assert.Equal("JoinNeeded", asked.GetProperty("status").GetString());
        Assert.Equal("Join Another shop?", asked.GetProperty("message").GetString());
        Assert.Equal("Another shop will see your name and email address.", asked.GetProperty("detail").GetString());
        Assert.DoesNotContain(email, await other.Barber.PageAsync("/Admin/Customers"));

        var joined = await JsonAsync(
            await phone.PostAsync("/Scan/Redeem", scanner, ("code", code.Code), ("join", "true")));

        Assert.Equal("Accepted", joined.GetProperty("status").GetString());
        Assert.Equal($"/Shops/{other.Id}", joined.GetProperty("cardUrl").GetString());
        Assert.Contains(email, await other.Barber.PageAsync("/Admin/Customers"));
        Assert.DoesNotContain(email, await first.PageAsync("/Admin/Customers"));
    }

    // ---- The customer's side

    [Fact]
    public async Task An_account_that_joined_no_shop_yet_sees_an_empty_card_and_cannot_book()
    {
        var email = NewEmail();
        using var phone = app.NewBrowser();
        await phone.RegisterAsync("Nog Nergens", email);

        var start = await phone.GetAsync("/");
        Assert.Equal("/Cards", start.Headers.Location!.ToString());
        var empty = await phone.PageAsync("/Cards");
        var card = WebUtility.HtmlDecode(empty);
        Assert.Contains("Hi, Nog Nergens", card);
        Assert.Contains("No card yet", card);
        Assert.Contains("Scan the QR code at your barber's counter to start your card.", card);
        Assert.Contains("href=\"/Scan\"", card);
        Assert.Contains($"Signed in as {email}", card);
        Assert.DoesNotContain("class=\"stamp", card);
        Assert.DoesNotContain("/Appointments", card);

        // There is no agenda to look at or to book in without a card.
        var agenda = $"/Shops/{Shop.FirstId}/Appointments";
        var look = await phone.GetAsync(agenda);
        var choose = await phone.GetAsync($"{agenda}/Book?day={Day}&time=14%3A00");
        var book = await phone.PostAsync($"{agenda}/Book", empty, ("day", Day), ("time", "14:00"));
        Assert.All([look, choose, book], answer => Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode));
        var id = await IdOfAsync(email);
        using (var scope = app.CreateScope(shopId: null))
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Across shops on purpose: nothing was booked anywhere.
            Assert.False(await db.Appointments.IgnoreQueryFilters().AnyAsync(row => row.CustomerId == id));
        }

        // The first scan gives them a card at that shop, and with it its agenda.
        await ScanAtAsync(Shop.FirstId, phone);
        Assert.Equal($"/Shops/{Shop.FirstId}", (await phone.GetAsync("/")).Headers.Location!.ToString());
        Assert.Contains("1/7", await phone.PageAsync($"/Shops/{Shop.FirstId}"));
        Assert.Contains($"{agenda}/Book", await phone.PageAsync(agenda));
    }

    [Fact]
    public async Task A_customer_of_the_other_shop_gets_its_card_and_books_in_its_agenda()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync(pointsNeeded: 5);
        using var customer = await CustomerOfAsync(other.Id, "Vaste Klant Elders");

        Assert.Equal($"/Shops/{other.Id}", (await customer.Phone.GetAsync("/")).Headers.Location!.ToString());
        Assert.Contains("1/5", await customer.Phone.PageAsync($"/Shops/{other.Id}"));
        var agenda = $"/Shops/{other.Id}/Appointments";
        var confirm = await customer.Phone.PageAsync($"{agenda}/Book?day={Day}&time=15%3A00");
        var booked = await customer.Phone.PostAsync($"{agenda}/Book", confirm, ("day", Day), ("time", "15:00"));

        Assert.Equal(agenda, booked.Headers.Location!.ToString());
        Assert.Contains("Vaste Klant Elders", await other.Barber.PageAsync($"/Admin/Agenda?day={Day}"));
        Assert.DoesNotContain("Vaste Klant Elders", await first.PageAsync($"/Admin/Agenda?day={Day}"));
    }

    [Fact]
    public async Task A_customer_of_two_shops_has_a_card_for_each_with_its_own_points()
    {
        using var other = await OpenShopAsync(pointsNeeded: 5);
        using var customer = await CustomerOfAsync(Shop.FirstId, "Twee Kaarten");
        await ScanAtAsync(other.Id, customer.Phone);
        await CorrectAsync(other.Id, customer.Id, 2);

        Assert.Equal("/Cards", (await customer.Phone.GetAsync("/")).Headers.Location!.ToString());
        var list = await customer.Phone.PageAsync("/Cards");
        Assert.Matches($@"href=""/Shops/{Shop.FirstId}""[\s\S]*?1/7", list);
        Assert.Matches($@"href=""/Shops/{other.Id}""[\s\S]*?Another shop[\s\S]*?3/5", list);
        // With two cards the menu does not guess where to book.
        Assert.DoesNotContain("/Appointments", list);

        var there = await customer.Phone.PageAsync($"/Shops/{other.Id}");
        Assert.Contains("Another shop", there);
        Assert.Contains("3/5", there);
        Assert.DoesNotContain("/7", there);
        // On the page of a shop the menu books at that shop, and leads back to the list.
        Assert.Contains(($"/Shops/{other.Id}/Appointments", "Book"), Menu.Of(there));
        Assert.Contains(("/Cards", "My cards"), Menu.Of(there));
        Assert.DoesNotMatch($@"/Shops/{Shop.FirstId}\b", there);
    }

    [Fact]
    public async Task The_pages_of_a_shop_are_not_there_for_who_has_no_card_at_it()
    {
        using var other = await OpenShopAsync();
        using var theirs = await CustomerOfAsync(other.Id, "Klant Van Daar");
        await BookAsync(other.Id, theirs.Id, new TimeOnly(9, 30));
        var appointment = await AppointmentOfAsync(other.Id, theirs.Id);
        using var outsider = await CustomerOfAsync(Shop.FirstId, "Klant Van Hier");
        var form = await outsider.Phone.PageAsync("/Scan");

        // The other shop, and one that does not exist: the answer is the same.
        foreach (var shop in new[] { $"/Shops/{other.Id}", "/Shops/999999" })
        {
            HttpResponseMessage[] answers =
            [
                await outsider.Phone.GetAsync(shop),
                await outsider.Phone.GetAsync($"{shop}/Appointments"),
                await outsider.Phone.GetAsync($"{shop}/Appointments/Book?day={Day}&time=10%3A00"),
                await outsider.Phone.PostAsync($"{shop}/Appointments/Book", form, ("day", Day), ("time", "10:00")),
                await outsider.Phone.GetAsync($"{shop}/Appointments/Cancel/{appointment}"),
                await outsider.Phone.PostAsync($"{shop}/Appointments/Cancel/{appointment}", form),
                await outsider.Phone.GetAsync($"{shop}/Leave"),
                await outsider.Phone.PostAsync($"{shop}/Leave", form),
            ];
            Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode));
        }

        // Nor through the shop they do have a card at: the appointment is not one of that shop.
        await outsider.Phone.PostAsync($"/Shops/{Shop.FirstId}/Appointments/Cancel/{appointment}", form);

        // At the other shop everything is as it was.
        Assert.Equal(appointment, await AppointmentOfAsync(other.Id, theirs.Id));
        Assert.Contains("1/7", await theirs.Phone.PageAsync($"/Shops/{other.Id}"));
        Assert.DoesNotContain("Klant Van Hier", await other.Barber.PageAsync("/Admin/Customers"));
        Assert.DoesNotContain("Klant Van Hier", await other.Barber.PageAsync($"/Admin/Agenda?day={Day}"));

        // A visitor is asked to sign in first.
        using var visitor = app.NewBrowser();
        var toSignIn = await visitor.GetAsync($"/Shops/{other.Id}");
        Assert.Equal("/Account/Login", toSignIn.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task Leaving_a_shop_takes_away_the_card_there_and_nothing_else()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync();
        using var customer = await CustomerOfAsync(Shop.FirstId, "Gaat Daar Weg");
        await ScanAtAsync(other.Id, customer.Phone);
        await CorrectAsync(other.Id, customer.Id, 1);
        await CorrectAsync(Shop.FirstId, customer.Id, 1);
        await BookAsync(Shop.FirstId, customer.Id, new TimeOnly(14, 30));
        await BookAsync(other.Id, customer.Id, new TimeOnly(14, 30));

        var ask = await customer.Phone.PageAsync($"/Shops/{other.Id}/Leave");
        Assert.Contains("Leave Another shop?", ask);
        Assert.Contains("Your account and your cards at other shops stay.", ask);
        // Looking at the question is not leaving, and a forged form changes nothing.
        var forged = await customer.Phone.PostWithoutTokenAsync($"/Shops/{other.Id}/Leave");
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Contains("2/7", await customer.Phone.PageAsync($"/Shops/{other.Id}"));

        var left = await customer.Phone.PostAsync($"/Shops/{other.Id}/Leave", ask);

        Assert.Equal("/Cards", left.Headers.Location!.ToString());
        Assert.Contains("You left Another shop.", await customer.Phone.PageAsync("/Cards"));
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Phone.GetAsync($"/Shops/{other.Id}")).StatusCode);
        var atTheirs = await other.Barber.GetAsync($"/Admin/Customers/Details/{customer.Id}");
        Assert.Equal(HttpStatusCode.NotFound, atTheirs.StatusCode);
        Assert.DoesNotContain("Gaat Daar Weg", await other.Barber.PageAsync($"/Admin/Agenda?day={Day}"));
        // At shop 1 everything is still there.
        Assert.Contains("2/7", await customer.Phone.PageAsync($"/Shops/{Shop.FirstId}"));
        Assert.Contains("Gaat Daar Weg", await first.PageAsync($"/Admin/Agenda?day={Day}"));

        using var scope = app.CreateScope(shopId: null);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // Across shops on purpose: to see what is left, and where.
        Assert.Equal(
            [Shop.FirstId],
            await db.ShopCustomers.IgnoreQueryFilters()
                .Where(row => row.CustomerId == customer.Id).Select(row => row.ShopId).ToListAsync());
        Assert.Equal(
            [Shop.FirstId],
            await db.Visits.IgnoreQueryFilters()
                .Where(row => row.CustomerId == customer.Id).Select(row => row.ShopId).ToListAsync());
        Assert.Equal(
            [Shop.FirstId],
            await db.PointAdjustments.IgnoreQueryFilters()
                .Where(row => row.CustomerId == customer.Id).Select(row => row.ShopId).ToListAsync());
        Assert.Equal(
            [Shop.FirstId],
            await db.Appointments.IgnoreQueryFilters()
                .Where(row => row.CustomerId == customer.Id).Select(row => row.ShopId).ToListAsync());
    }

    [Fact]
    public async Task A_barber_who_is_a_customer_elsewhere_switches_between_the_two()
    {
        var first = await app.AdminAsync();
        using var other = await OpenShopAsync();

        // The menu of their shop has the way to their cards.
        Assert.Contains(("/Cards", "My cards"), Menu.Of(await other.Barber.PageAsync("/Admin/Customers")));
        var cards = await other.Barber.PageAsync("/Cards");
        Assert.Contains("No card yet", cards);
        Assert.Contains(("/Admin", "My shop"), Menu.Of(cards));
        Assert.DoesNotContain("href=\"/Admin/Customers\"", cards);
        // Whoever runs a shop cannot delete their account.
        Assert.DoesNotContain("/Account/Delete", cards);

        // Their own code is refused, whatever they answer...
        var own = await NewCodeAsync(other.Id);
        var scanner = await other.Barber.PageAsync("/Scan");
        var refused = await JsonAsync(
            await other.Barber.PostAsync("/Scan/Redeem", scanner, ("code", own.Code), ("join", "true")));
        Assert.Equal("OwnShop", refused.GetProperty("status").GetString());

        // ...while at shop 1 they are a customer like anyone else.
        await ScanAtAsync(Shop.FirstId, other.Barber);
        var card = await other.Barber.PageAsync($"/Shops/{Shop.FirstId}");
        Assert.Contains("1/7", card);
        Assert.Contains(("/Admin", "My shop"), Menu.Of(card));
        var agenda = $"/Shops/{Shop.FirstId}/Appointments";
        var confirm = await other.Barber.PageAsync($"{agenda}/Book?day={Day}&time=16%3A00");
        var booked = await other.Barber.PostAsync($"{agenda}/Book", confirm, ("day", Day), ("time", "16:00"));
        Assert.Equal(agenda, booked.Headers.Location!.ToString());
        Assert.Contains(other.BarberEmail, await first.PageAsync("/Admin/Customers"));

        // Their own shop has no card for them, and the app still starts at its counter.
        var ownCard = await other.Barber.GetAsync($"/Shops/{other.Id}");
        Assert.Equal(HttpStatusCode.NotFound, ownCard.StatusCode);
        Assert.Equal("/Admin", (await other.Barber.GetAsync("/")).Headers.Location!.ToString());
        // Nobody joined their shop, and its list does not show what they do next door.
        Assert.Contains("No customers yet.", await other.Barber.PageAsync("/Admin/Customers"));
    }

    [Fact]
    public async Task An_email_about_an_appointment_comes_from_the_shop_it_is_at()
    {
        using var other = await OpenShopAsync();
        using var customer = await CustomerOfAsync(other.Id, "Mail Van Daar");
        var agenda = $"/Shops/{other.Id}/Appointments";
        var confirm = await customer.Phone.PageAsync($"{agenda}/Book?day={Day}&time=11%3A30");

        await customer.Phone.PostAsync($"{agenda}/Book", confirm, ("day", Day), ("time", "11:30"));
        var appointment = await AppointmentOfAsync(other.Id, customer.Id);
        var form = await other.Barber.PageAsync("/Admin/Customers");
        await other.Barber.PostAsync($"/Admin/Agenda/Cancel/{appointment}", form, ("day", Day));

        var mails = app.Mail.Sent.Where(mail => mail.Email == customer.Email).ToList();
        Assert.Equal(
            [AppointmentMail.Booked, AppointmentMail.CancelledByShop], mails.Select(mail => mail.Mail));
        Assert.All(mails, mail => Assert.Equal("Another shop", mail.ShopName));
    }

    // ---- The tool for trying this by hand

    [Fact]
    public async Task In_development_a_second_shop_can_be_added_once()
    {
        var admin = await app.AdminAsync();
        var list = await admin.PageAsync("/Admin/Customers");
        Assert.Contains("Add a second test shop", list);
        var shops = await CountShopsAsync();

        await admin.PostAsync("/Admin/DevTools/AddSecondShop", list);
        await admin.PostAsync("/Admin/DevTools/AddSecondShop", list);

        Assert.Equal(shops + 1, await CountShopsAsync());
        using var barber = app.NewBrowser();
        await barber.SignInAsync(DevToolsController.SecondBarber);
        var theirs = await barber.PageAsync("/Admin/Customers");
        Assert.Contains("anna@example.test", theirs);
        Assert.Contains("dirk@example.test", theirs);
        Assert.Contains("els@example.test", theirs);
        Assert.Contains("Test Els", await barber.PageAsync($"/Admin/Agenda?day={Day}"));
        Assert.DoesNotContain("dirk@example.test", await admin.PageAsync("/Admin/Customers"));
    }

    // ---- Helpers

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    // A shop next to shop 1, open every day from 09:00 to 17:00, with its barber signed in.
    private async Task<OpenedShop> OpenShopAsync(int pointsNeeded = Shop.DefaultPointsNeeded)
    {
        var email = NewEmail();
        var id = await app.AddShopAsync(email, pointsNeeded);
        using (var scope = app.CreateScope(id))
        {
            var week = Enum.GetValues<DayOfWeek>()
                .Select(day => new OpeningHours { Day = day, Opens = new TimeOnly(9, 0), Closes = new TimeOnly(17, 0) })
                .ToList();
            await scope.ServiceProvider.GetRequiredService<BookingService>().SaveScheduleAsync(30, week);
        }

        var barber = app.NewBrowser();
        await barber.SignInAsync(email);
        return new OpenedShop(id, email, barber);
    }

    // A new customer who has been to this shop once, with their phone.
    private async Task<Customer> CustomerOfAsync(int shopId, string name)
    {
        var email = NewEmail();
        var phone = app.NewBrowser();
        await phone.RegisterAsync(name, email);
        await ScanAtAsync(shopId, phone);
        return new Customer(await IdOfAsync(email), email, phone);
    }

    private async Task<string> IdOfAsync(string email)
    {
        using var scope = app.CreateScope(shopId: null);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return (await users.FindByEmailAsync(email))!.Id;
    }

    private async Task<VisitToken> NewCodeAsync(int shopId)
    {
        using var scope = app.CreateScope(shopId);
        return await scope.ServiceProvider.GetRequiredService<VisitService>().CreateTokenAsync();
    }

    // The barber of this shop makes a code and the customer scans it with their phone, saying
    // yes when the app asks whether they want to join.
    private async Task ScanAtAsync(int shopId, Browser phone)
    {
        var code = await NewCodeAsync(shopId);
        var scanner = await phone.PageAsync("/Scan");
        var answer = await JsonAsync(await phone.PostAsync("/Scan/Redeem", scanner, ("code", code.Code)));
        if (answer.GetProperty("status").GetString() == "JoinNeeded")
        {
            answer = await JsonAsync(
                await phone.PostAsync("/Scan/Redeem", scanner, ("code", code.Code), ("join", "true")));
        }

        Assert.Equal("Accepted", answer.GetProperty("status").GetString());
    }

    // An appointment for tomorrow. With an address it is a private visit.
    private async Task BookAsync(int shopId, string customer, TimeOnly time, string? address = null)
    {
        using var scope = app.CreateScope(shopId);
        var bookings = scope.ServiceProvider.GetRequiredService<BookingService>();
        Assert.Equal(BookingStatus.Booked, (await bookings.BookAsync(customer, Tomorrow, time, "en", address)).Status);
    }

    // The one appointment this customer has at this shop.
    private async Task<int> AppointmentOfAsync(int shopId, string customer)
    {
        using var scope = app.CreateScope(shopId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.Appointments.SingleAsync(row => row.CustomerId == customer)).Id;
    }

    // A point the barber of this shop gives or takes.
    private async Task CorrectAsync(int shopId, string customer, int change)
    {
        using var scope = app.CreateScope(shopId);
        Assert.True(await scope.ServiceProvider.GetRequiredService<CardService>().TryCorrectAsync(customer, change));
    }

    private async Task NameAsync(int shopId, string name)
    {
        using var scope = app.CreateScope(shopId: null);
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Shops
            .Where(shop => shop.Id == shopId)
            .ExecuteUpdateAsync(shop => shop.SetProperty(one => one.Name, name));
    }

    private async Task<int> CountShopsAsync()
    {
        using var scope = app.CreateScope(shopId: null);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Shops.CountAsync();
    }

    private sealed record OpenedShop(int Id, string BarberEmail, Browser Barber) : IDisposable
    {
        public void Dispose() => Barber.Dispose();
    }

    private sealed record Customer(string Id, string Email, Browser Phone) : IDisposable
    {
        public void Dispose() => Phone.Dispose();
    }
}
