using System.Net;
using System.Text.RegularExpressions;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Appointments;

// Several barbers through the pages: the shop lists them and says when they are away, and a
// customer chooses one. Each test has a shop of its own, open every day from 09:00 to 17:00.
public class BarberPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    private static readonly DateOnly Tomorrow = ShopCalendar.DayOf(DateTimeOffset.UtcNow).AddDays(1);
    private static readonly string Day = $"{Tomorrow:yyyy-MM-dd}";

    [Fact]
    public async Task The_shop_adds_barbers_and_a_customer_books_with_the_one_they_choose()
    {
        using var shop = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Kiest Zelf");
        var booking = $"/Shops/{shop.Id}/Appointments";
        Assert.Contains("href=\"/Admin/Barbers\"", await shop.Barber.PageAsync("/Admin/Agenda"));

        // With one barber there is nothing to choose.
        await AddBarberAsync(shop, "Amir");
        Assert.DoesNotContain("With whom?", await customer.Phone.PageAsync(booking));
        await AddBarberAsync(shop, "Bo");
        var amir = await IdOfBarberAsync(shop.Id, "Amir");
        var bo = await IdOfBarberAsync(shop.Id, "Bo");

        var offered = await customer.Phone.PageAsync($"{booking}?day={Day}");
        var withBo = await customer.Phone.PageAsync($"{booking}?day={Day}&barber={bo}");
        var confirm = await customer.Phone.PageAsync($"{booking}/Book?day={Day}&time=10%3A00&barber={bo}");
        var answer = await customer.Phone.PostAsync(
            $"{booking}/Book", confirm, ("day", Day), ("time", "10:00"), ("barber", $"{bo}"));

        Assert.Contains("With whom?", offered);
        Assert.Contains("No preference", offered);
        Assert.Contains($"barber={bo}", offered);
        // Every time keeps the choice.
        Assert.Contains($"href=\"{booking}/Book?day={Day}&amp;time=10%3A00&amp;barber={bo}\"", withBo);
        Assert.Contains("With Bo", confirm);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Contains("With Bo", await customer.Phone.PageAsync(booking));
        Assert.Equal("Bo", Assert.Single(app.Mail.Sent, mail => mail.Email == customer.Email).Barber);
        // In the agenda it is under Bo, after Amir.
        var agenda = await shop.Barber.PageAsync($"/Admin/Agenda?day={Day}");
        var amirAt = agenda.IndexOf($"id=\"barber-{amir}\"", StringComparison.Ordinal);
        var boAt = agenda.IndexOf($"id=\"barber-{bo}\"", StringComparison.Ordinal);
        var customerAt = agenda.IndexOf("Kiest Zelf", StringComparison.Ordinal);
        Assert.True(amirAt > 0 && boAt > amirAt && customerAt > boAt, "The appointment is in Bo's agenda.");
        // The page to cancel it says who it was with.
        var cancel = Regex.Match(agenda, "href=\"(/Admin/Agenda/Cancel/\\d+\\?day=[^\"]+)\"").Groups[1].Value;
        Assert.Contains("With Bo", await shop.Barber.PageAsync(WebUtility.HtmlDecode(cancel)));
    }

    // First with whom, then when, and then the ticket.
    [Fact]
    public async Task A_customer_chooses_with_whom_before_the_time_and_gets_a_ticket()
    {
        using var shop = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Stap Voor Stap");
        var (amir, _) = await TwoBarbersAsync(shop);
        var booking = $"/Shops/{shop.Id}/Appointments";

        var withWhom = await customer.Phone.PageAsync(booking);
        var forAnyone = await customer.Phone.PageAsync($"{booking}?barber=0&day={Day}");
        var confirm = await customer.Phone.PageAsync($"{booking}/Book?day={Day}&time=10%3A00&barber=0");
        // What the form on that page sends.
        var barber = Regex.Match(confirm, "name=\"barber\" value=\"([^\"]*)\"").Groups[1].Value;
        await customer.Phone.PostAsync(
            $"{booking}/Book", confirm, ("day", Day), ("time", "10:00"), ("barber", barber));
        var ticket = await customer.Phone.PageAsync(booking);
        var later = await customer.Phone.PageAsync(booking);

        // Every barber with their first free time, and no times yet.
        Assert.Contains($"href=\"{booking}?barber={amir}\"", withWhom);
        Assert.Contains($"href=\"{booking}?barber=0\"", withWhom);
        Assert.Contains("First free", withWhom);
        Assert.DoesNotContain($"{booking}/Book", withWhom);
        // A private visit still asks with whom.
        Assert.Contains($"href=\"{booking}?privateVisit=true\"", withWhom);
        // No preference is kept until the end.
        Assert.Contains("First available barber", forAnyone);
        Assert.Contains($"href=\"{booking}/Book?day={Day}&amp;time=10%3A00&amp;barber=0\"", forAnyone);
        Assert.Contains("No preference: you get a barber who is free then.", confirm);
        // An address with no preference in it that is sent on as it is, books as well.
        var again = await customer.Phone.PostAsync(
            $"{booking}/Book", confirm, ("day", Day), ("time", "11:00"), ("barber", "0"));
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.Contains("Your appointment is booked", await customer.Phone.PageAsync(booking));
        // The ticket is there once, right after booking.
        Assert.Contains("class=\"ticket-overlay\"", ticket);
        Assert.Contains("Your appointment is booked", ticket);
        Assert.DoesNotContain("ticket-overlay", later);
        Assert.Contains("10:00", later);
    }

    // A barber who was removed, or never was there.
    [Fact]
    public async Task An_unknown_barber_in_the_address_asks_with_whom_again()
    {
        using var shop = await OpenShopAsync();
        using var other = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Oude Link");
        await TwoBarbersAsync(shop);
        var (theirs, _) = await TwoBarbersAsync(other);
        var booking = $"/Shops/{shop.Id}/Appointments";

        var page = await customer.Phone.PageAsync($"{booking}?barber={theirs}");

        Assert.Contains("With whom?", page);
        Assert.DoesNotMatch($"href=\"[^\"]*barber={theirs}\\b", page);
        Assert.DoesNotContain($"{booking}/Book", page);
    }

    [Fact]
    public async Task The_shop_blocks_a_time_for_one_barber()
    {
        using var shop = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Wil Om Negen");
        var (amir, bo) = await TwoBarbersAsync(shop);
        var booking = $"/Shops/{shop.Id}/Appointments?day={Day}";
        var agendaPath = $"/Admin/Agenda?day={Day}";
        var agenda = await shop.Barber.PageAsync(agendaPath);

        await shop.Barber.PostAsync(
            "/Admin/Agenda/Keep", agenda, ("day", Day), ("time", "09:00"), ("barber", $"{amir}"));

        Assert.Contains($"name=\"barber\" value=\"{amir}\"", agenda);
        Assert.Contains("Blocked", await shop.Barber.PageAsync(agendaPath));
        Assert.DoesNotContain(
            $"time=09%3A00&amp;barber={amir}", await customer.Phone.PageAsync($"{booking}&barber={amir}"));
        Assert.Contains($"time=09%3A00&amp;barber={bo}", await customer.Phone.PageAsync($"{booking}&barber={bo}"));
    }

    [Fact]
    public async Task The_shop_sets_the_days_off_and_holidays_of_a_barber()
    {
        using var shop = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Zoekt Amir");
        var (amir, _) = await TwoBarbersAsync(shop);
        var edit = $"/Admin/Barbers/Edit/{amir}";
        var withAmir = $"/Shops/{shop.Id}/Appointments?barber={amir}";
        var weekly = Tomorrow.DayOfWeek;
        var holiday = $"{Tomorrow.AddDays(1):yyyy-MM-dd}";

        await shop.Barber.PostAsync(edit, await shop.Barber.PageAsync(edit), ("name", "Amir"), ("daysOff", $"{weekly}"));
        await shop.Barber.PostAsync(
            $"/Admin/Barbers/AddLeave/{amir}", await shop.Barber.PageAsync(edit), ("first", holiday), ("last", holiday));

        var page = await shop.Barber.PageAsync(edit);
        var offered = await customer.Phone.PageAsync(withAmir);

        Assert.Contains($"value=\"{weekly}\" id=\"off-{weekly}\" checked=\"checked\"", page);
        Assert.DoesNotContain($"day={Day}", offered);
        Assert.DoesNotContain($"day={holiday}", offered);
        Assert.DoesNotContain($"day={Tomorrow.AddDays(7):yyyy-MM-dd}", offered);
        Assert.Contains($"day={Tomorrow.AddDays(2):yyyy-MM-dd}", offered);
        Assert.Contains("Not working this day.", await shop.Barber.PageAsync($"/Admin/Agenda?day={Day}"));

        // The holiday can be taken away again.
        var leave = Regex.Match(page, "name=\"leave\" value=\"(\\d+)\"").Groups[1].Value;
        await shop.Barber.PostAsync($"/Admin/Barbers/RemoveLeave/{amir}", page, ("leave", leave));

        Assert.Contains($"day={holiday}", await customer.Phone.PageAsync(withAmir));
    }

    [Fact]
    public async Task A_barber_is_removed_after_a_question_and_not_while_a_customer_is_waiting()
    {
        using var shop = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Wacht Op Bo");
        var (_, bo) = await TwoBarbersAsync(shop);
        using (var scope = app.CreateScope(shop.Id))
        {
            var booked = await scope.ServiceProvider.GetRequiredService<BookingService>()
                .BookAsync(customer.Id, Tomorrow, new TimeOnly(10, 0), "en", barberId: bo);
            Assert.Equal(BookingStatus.Booked, booked.Status);
        }

        var remove = $"/Admin/Barbers/Remove/{bo}";
        var question = await shop.Barber.PageAsync(remove);
        await shop.Barber.PostAsync(remove, question);

        Assert.Contains("Remove Bo?", question);
        Assert.Contains(
            "This barber still has appointments to come.", await shop.Barber.PageAsync($"/Admin/Barbers/Edit/{bo}"));

        using (var scope = app.CreateScope(shop.Id))
        {
            var bookings = scope.ServiceProvider.GetRequiredService<BookingService>();
            var appointment = Assert.Single(await bookings.GetUpcomingAsync(customer.Id));
            Assert.True((await bookings.CancelByShopAsync(appointment.Id)).Cancelled);
        }

        await shop.Barber.PostAsync(remove, question);

        var list = await shop.Barber.PageAsync("/Admin/Barbers");
        Assert.Contains("Bo has been removed.", list);
        Assert.Contains("Amir", list);
        Assert.Equal(HttpStatusCode.NotFound, (await shop.Barber.GetAsync(remove)).StatusCode);
    }

    [Fact]
    public async Task The_barbers_of_a_shop_are_closed_to_customers_and_to_other_shops()
    {
        using var shop = await OpenShopAsync();
        using var other = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Nieuwsgierig");
        var (amir, _) = await TwoBarbersAsync(shop);
        var edit = $"/Admin/Barbers/Edit/{amir}";

        var forCustomer = await customer.Phone.GetAsync("/Admin/Barbers");
        var theirs = await other.Barber.PageAsync("/Admin/Barbers");

        Assert.Equal("/Account/AccessDenied", forCustomer.Headers.Location!.AbsolutePath);
        Assert.DoesNotContain("Amir", theirs);
        HttpResponseMessage[] attempts =
        [
            await other.Barber.GetAsync(edit),
            await other.Barber.PostAsync(edit, theirs, ("name", "Gekaapt")),
            await other.Barber.PostAsync($"/Admin/Barbers/AddLeave/{amir}", theirs, ("first", Day), ("last", Day)),
            await other.Barber.GetAsync($"/Admin/Barbers/Remove/{amir}"),
            await other.Barber.PostAsync($"/Admin/Barbers/Remove/{amir}", theirs),
        ];
        Assert.All(attempts, answer => Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode));
        // Without the antiforgery token nothing changes either.
        var forged = await shop.Barber.PostWithoutTokenAsync("/Admin/Barbers/Add", ("name", "Zonder Token"));
        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);

        var ours = await shop.Barber.PageAsync("/Admin/Barbers");
        Assert.Contains("Amir", ours);
        Assert.DoesNotContain("Gekaapt", ours);
        Assert.DoesNotContain("Zonder Token", ours);
    }

    [Fact]
    public async Task A_private_visit_without_an_address_asks_again_and_keeps_the_barber()
    {
        using var shop = await OpenShopAsync();
        using var customer = await app.NewCustomerAsync(shop.Id, "Vergeet Adres");
        var (_, bo) = await TwoBarbersAsync(shop);
        var book = $"/Shops/{shop.Id}/Appointments/Book";
        var confirm = await customer.Phone.PageAsync($"{book}?day={Day}&time=10%3A00&privateVisit=true&barber={bo}");

        var answer = await customer.Phone.PostAsync(
            book, confirm,
            ("day", Day), ("time", "10:00"), ("privateVisit", "true"), ("address", " "), ("barber", $"{bo}"));
        var page = await answer.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains("With Bo", page);
        Assert.Contains($"name=\"barber\" value=\"{bo}\"", page);
    }

    [Fact]
    public async Task The_choice_is_in_the_language_of_the_phone()
    {
        using var shop = await OpenShopAsync();
        await TwoBarbersAsync(shop);
        var email = RunningApp.NewEmail();
        using var phone = app.NewBrowser();
        phone.Speaks("nl-BE");
        await phone.RegisterAsync("Spreekt Nederlands", email);
        await app.JoinAsync(email, shop.Id);

        var offered = await phone.PageAsync($"/Shops/{shop.Id}/Appointments?day={Day}");
        var confirm = await phone.PageAsync($"/Shops/{shop.Id}/Appointments/Book?day={Day}&time=10%3A00");

        Assert.Contains("Bij wie?", offered);
        Assert.Contains("Geen voorkeur", offered);
        Assert.Contains("Geen voorkeur: je krijgt een kapper die dan vrij is.", confirm);
    }

    // ---- Helpers

    private async Task<ShopWithBarber> OpenShopAsync()
    {
        var shop = await app.OpenShopAsync();
        using var scope = app.CreateScope(shop.Id);
        var week = Enum.GetValues<DayOfWeek>()
            .Select(day => new OpeningHours { Day = day, Opens = new TimeOnly(9, 0), Closes = new TimeOnly(17, 0) })
            .ToList();
        await scope.ServiceProvider.GetRequiredService<BookingService>().SaveScheduleAsync(30, week);
        return shop;
    }

    // Adds a barber on the page for it, as the shop does.
    private static async Task AddBarberAsync(ShopWithBarber shop, string name)
    {
        var answer = await shop.Barber.PostAsync(
            "/Admin/Barbers/Add", await shop.Barber.PageAsync("/Admin/Barbers"), ("name", name));
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
    }

    private async Task<(int Amir, int Bo)> TwoBarbersAsync(ShopWithBarber shop)
    {
        await AddBarberAsync(shop, "Amir");
        await AddBarberAsync(shop, "Bo");
        return (await IdOfBarberAsync(shop.Id, "Amir"), await IdOfBarberAsync(shop.Id, "Bo"));
    }

    private async Task<int> IdOfBarberAsync(int shopId, string name)
    {
        using var scope = app.CreateScope(shopId);
        var team = await scope.ServiceProvider.GetRequiredService<BarberService>().ListAsync();
        return team.Single(barber => barber.Name == name).Id;
    }
}
