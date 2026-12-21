using System.Net;
using System.Text.RegularExpressions;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Appointments;

// Booking and cancelling through the pages, as a customer and as the barber. The shop is open
// every day from 09:00 to 17:00, and each test books on days of its own: there is one agenda.
public class AppointmentPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    private static readonly DateOnly Tomorrow = ShopCalendar.DayOf(DateTimeOffset.UtcNow).AddDays(1);

    [Fact]
    public async Task Customers_and_the_barber_find_the_agenda_in_the_app()
    {
        using var customer = await RegisterAsync("Waar Boek Ik");
        var admin = await app.AdminAsync();

        var card = await customer.PageAsync("/Shops/1");
        var screen = await admin.PageAsync("/Admin");

        Assert.Contains("href=\"/Shops/1/Appointments\"", card);
        Assert.Contains("Book an appointment", card);
        Assert.Contains("href=\"/Admin/Agenda\"", screen);
    }

    [Fact]
    public async Task Each_has_their_own_pages_and_none_is_cached()
    {
        await OpenEveryDayAsync();
        using var visitor = app.NewBrowser();
        using var customer = await RegisterAsync("Eigen Pagina");
        var admin = await app.AdminAsync();

        var forVisitor = await visitor.GetAsync("/Shops/1/Appointments");
        var customerOnAgenda = await customer.GetAsync("/Admin/Agenda");
        var adminOnBooking = await admin.GetAsync("/Shops/1/Appointments");
        var mine = await customer.GetAsync("/Shops/1/Appointments");
        var agenda = await admin.GetAsync("/Admin/Agenda");

        Assert.Equal("/Account/Login", forVisitor.Headers.Location!.AbsolutePath);
        Assert.Equal("/Account/AccessDenied", customerOnAgenda.Headers.Location!.AbsolutePath);
        // The barber has no card at their own shop: their agenda is on the admin side.
        Assert.Equal(HttpStatusCode.NotFound, adminOnBooking.StatusCode);
        Assert.True(mine.Headers.CacheControl!.NoStore);
        Assert.True(agenda.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task A_customer_books_a_time_gets_a_confirmation_and_sees_it_on_their_card()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = await RegisterAsync("Boekt Graag", email);
        var day = Tomorrow.AddDays(1);

        var offered = await customer.PageAsync($"/Shops/1/Appointments?day={day:yyyy-MM-dd}");
        var answer = await BookAsync(customer, day, "10:00");

        Assert.Contains($"href=\"/Shops/1/Appointments/Book?day={day:yyyy-MM-dd}&amp;time=10%3A00\"", offered);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        var after = await customer.PageAsync("/Shops/1/Appointments");
        Assert.Contains("Your appointment is booked:", after);
        Assert.Contains("10:00 &#x2013; 10:30", after);
        Assert.Contains("Cancel appointment", after);
        var sent = Assert.Single(app.Mail.Sent, mail => mail.Email == email);
        Assert.Equal((AppointmentMail.Booked, day, "en"), (sent.Mail, sent.Day, sent.Language));
        var card = await customer.PageAsync("/Shops/1");
        Assert.Contains("Your next appointment", card);
        Assert.Contains("at 10:00", card);
    }

    [Fact]
    public async Task A_time_that_someone_else_took_is_not_offered_and_cannot_be_taken()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var first = await RegisterAsync("Eerst Geboekt");
        using var second = await RegisterAsync("Net Te Laat", email);
        var day = Tomorrow.AddDays(2);
        // The second customer is looking at the confirmation page when the first one books.
        var confirm = await second.PageAsync($"/Shops/1/Appointments/Book?day={day:yyyy-MM-dd}&time=10%3A00");
        await BookAsync(first, day, "10:00");

        var offered = await second.PageAsync($"/Shops/1/Appointments?day={day:yyyy-MM-dd}");
        var reload = await second.GetAsync($"/Shops/1/Appointments/Book?day={day:yyyy-MM-dd}&time=10%3A00");
        await second.PostAsync("/Shops/1/Appointments/Book", confirm, ("day", $"{day:yyyy-MM-dd}"), ("time", "10:00"));

        Assert.DoesNotContain($"day={day:yyyy-MM-dd}&amp;time=10%3A00", offered);
        Assert.Equal(HttpStatusCode.Redirect, reload.StatusCode);
        Assert.Contains("That time is not free any more.", await second.PageAsync("/Shops/1/Appointments"));
        Assert.DoesNotContain(app.Mail.Sent, mail => mail.Email == email);
    }

    [Fact]
    public async Task A_customer_cancels_their_own_appointment_and_nobody_elses()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = await RegisterAsync("Komt Niet", email);
        using var other = await RegisterAsync("Bemoeial");
        var day = Tomorrow.AddDays(3);
        await BookAsync(customer, day, "11:00");
        var cancelPath = await CancelPathAsync(customer);

        // Someone else who knows the number of the appointment gets nowhere.
        var peek = await other.GetAsync(cancelPath);
        await other.PostAsync(cancelPath, await other.PageAsync("/Shops/1/Appointments"));

        Assert.Equal(HttpStatusCode.Redirect, peek.StatusCode);
        Assert.Contains("can no longer be cancelled here", await other.PageAsync("/Shops/1/Appointments"));
        Assert.Contains("11:00 &#x2013; 11:30", await customer.PageAsync("/Shops/1/Appointments"));

        var question = await customer.PageAsync(cancelPath);
        var answer = await customer.PostAsync(cancelPath, question);

        Assert.Contains("Cancel your appointment?", question);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        var after = await customer.PageAsync("/Shops/1/Appointments");
        Assert.Contains("Your appointment is cancelled.", after);
        Assert.DoesNotContain("11:00 &#x2013; 11:30", after);
        Assert.Equal(
            [AppointmentMail.Booked, AppointmentMail.CancelledByCustomer],
            app.Mail.Sent.Where(mail => mail.Email == email).Select(mail => mail.Mail));
    }

    [Fact]
    public async Task The_barber_sees_who_booked_and_cancels_with_an_email_to_the_customer()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = await RegisterAsync("Staat In Agenda", email);
        var admin = await app.AdminAsync();
        var day = Tomorrow.AddDays(4);
        await BookAsync(customer, day, "09:30");
        var path = await CancelPathAsync(customer);
        var id = path[(path.LastIndexOf('/') + 1)..];

        var agenda = await admin.PageAsync($"/Admin/Agenda?day={day:yyyy-MM-dd}");
        var question = await admin.PageAsync($"/Admin/Agenda/Cancel/{id}?day={day:yyyy-MM-dd}");
        var answer = await admin.PostAsync($"/Admin/Agenda/Cancel/{id}", question, ("day", $"{day:yyyy-MM-dd}"));

        Assert.Contains("Staat In Agenda", agenda);
        Assert.Contains(email, agenda);
        Assert.Contains("The customer gets an email about it.", question);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        var after = await admin.PageAsync($"/Admin/Agenda?day={day:yyyy-MM-dd}");
        Assert.Contains("Appointment cancelled. The customer got an email.", after);
        Assert.DoesNotContain("Staat In Agenda", after);
        Assert.Equal(AppointmentMail.CancelledByShop, app.Mail.Sent.Last(mail => mail.Email == email).Mail);
        Assert.DoesNotContain("09:30 &#x2013; 10:00", await customer.PageAsync("/Shops/1/Appointments"));
    }

    [Fact]
    public async Task The_barber_blocks_a_time_and_closes_a_date()
    {
        await OpenEveryDayAsync();
        using var customer = await RegisterAsync("Ziet Het Niet");
        var admin = await app.AdminAsync();
        var day = Tomorrow.AddDays(5);
        var agendaPath = $"/Admin/Agenda?day={day:yyyy-MM-dd}";
        var offeredPath = $"/Shops/1/Appointments?day={day:yyyy-MM-dd}";

        await admin.PostAsync(
            "/Admin/Agenda/Keep", await admin.PageAsync(agendaPath), ("day", $"{day:yyyy-MM-dd}"), ("time", "09:00"));

        Assert.Contains("Blocked", await admin.PageAsync(agendaPath));
        Assert.DoesNotContain($"day={day:yyyy-MM-dd}&amp;time=09%3A00", await customer.PageAsync(offeredPath));

        await admin.PostAsync("/Admin/Agenda/Close", await admin.PageAsync(agendaPath), ("day", $"{day:yyyy-MM-dd}"));

        Assert.Contains("Closed on this date.", await admin.PageAsync(agendaPath));
        // Neither the day nor any of its times is offered.
        var offered = await customer.PageAsync(offeredPath);
        Assert.DoesNotContain($"href=\"/Shops/1/Appointments?day={day:yyyy-MM-dd}#times\"", offered);
        Assert.DoesNotContain($"day={day:yyyy-MM-dd}&amp;time=", offered);

        await admin.PostAsync("/Admin/Agenda/Open", await admin.PageAsync(agendaPath), ("day", $"{day:yyyy-MM-dd}"));

        Assert.Contains($"day={day:yyyy-MM-dd}&amp;time=09%3A30", await customer.PageAsync(offeredPath));
    }

    [Fact]
    public async Task Opening_hours_that_make_no_sense_are_not_saved()
    {
        await OpenEveryDayAsync();
        var admin = await app.AdminAsync();
        var form = await admin.PageAsync("/Admin/Agenda/Hours");

        var answer = await admin.PostAsync(
            "/Admin/Agenda/Hours", form,
            ("Minutes", "30"),
            ("Days[0].Day", "Monday"), ("Days[0].Open", "true"),
            ("Days[0].Opens", "18:00"), ("Days[0].Closes", "09:00"));
        var page = await answer.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains("Check the marked days", page);
        // The week that was there is untouched.
        using var scope = app.CreateScope();
        var schedule = await scope.ServiceProvider.GetRequiredService<BookingService>().GetScheduleAsync();
        Assert.Equal(7, schedule.Week.Count);
    }

    [Fact]
    public async Task Nothing_changes_without_the_antiforgery_token()
    {
        await OpenEveryDayAsync();
        using var customer = await RegisterAsync("Zonder Token");
        var admin = await app.AdminAsync();
        var day = $"{Tomorrow.AddDays(6):yyyy-MM-dd}";

        var book = await customer.PostWithoutTokenAsync("/Shops/1/Appointments/Book", ("day", day), ("time", "10:00"));
        var close = await admin.PostWithoutTokenAsync("/Admin/Agenda/Close", ("day", day));

        Assert.Equal(HttpStatusCode.BadRequest, book.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, close.StatusCode);
        Assert.Contains($"day={day}&amp;time=10%3A00", await customer.PageAsync($"/Shops/1/Appointments?day={day}"));
    }

    [Fact]
    public async Task The_pages_and_the_confirmation_are_in_the_language_of_the_phone()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = app.NewBrowser();
        customer.Speaks("nl-BE");
        await customer.RegisterAsync("Spreekt Nederlands", email);
        await app.JoinAsync(email);
        var day = Tomorrow.AddDays(7);

        var offered = WebUtility.HtmlDecode(await customer.PageAsync($"/Shops/1/Appointments?day={day:yyyy-MM-dd}"));
        await BookAsync(customer, day, "10:00");

        Assert.Contains("Een moment boeken", offered);
        string[] weekdays = ["zondag", "maandag", "dinsdag", "woensdag", "donderdag", "vrijdag", "zaterdag"];
        Assert.Contains(weekdays[(int)day.DayOfWeek], offered);
        Assert.Equal("nl", Assert.Single(app.Mail.Sent, mail => mail.Email == email).Language);
    }

    // ---- Private visits: the barber goes to the customer

    [Fact]
    public async Task The_private_visit_is_in_the_menu_next_to_booking_and_next_to_a_new_visit()
    {
        using var customer = await RegisterAsync("Ziet Privé");
        var admin = await app.AdminAsync();

        var card = await customer.PageAsync("/Shops/1");
        var screen = await admin.PageAsync("/Admin");

        var customerMenu = Menu.Of(card);
        var book = customerMenu.IndexOf(("/Shops/1/Appointments", "Book"));
        Assert.True(book >= 0, "A customer can book from the menu.");
        Assert.Equal(("/Shops/1/Appointments?privateVisit=true", "Private visit"), customerMenu[book + 1]);
        // New visit is the home page of the area, so its address is just /Admin.
        var barberMenu = Menu.Of(screen);
        var newVisit = barberMenu.IndexOf(("/Admin", "New visit"));
        Assert.True(newVisit >= 0, "The barber starts a visit from the menu.");
        Assert.Equal(("/Admin/Agenda/PrivateVisits", "Private visits"), barberMenu[newVisit + 1]);
        // The page on screen is marked.
        Assert.Matches("<a class=\"nav-link\"[^>]*aria-current=\"page\"[^>]*>(?:(?!</a>)[\\s\\S])*New visit</a>", screen);
        Assert.Single(Regex.Matches(screen, "aria-current=\"page\""));
    }

    [Fact]
    public async Task A_customer_books_a_private_visit_and_the_barber_sees_where_to_go()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = await RegisterAsync("Thuis Geknipt", email);
        var admin = await app.AdminAsync();
        var iso = $"{Tomorrow.AddDays(8):yyyy-MM-dd}";

        var offered = await customer.PageAsync($"/Shops/1/Appointments?day={iso}&privateVisit=true");
        var confirm = await customer.PageAsync($"/Shops/1/Appointments/Book?day={iso}&time=10%3A00&privateVisit=true");
        var answer = await customer.PostAsync(
            "/Shops/1/Appointments/Book", confirm,
            ("day", iso), ("time", "10:00"), ("privateVisit", "true"), ("address", "  Kerkstraat 1,  9000 Gent "));

        // The same times, and every link keeps the choice for a private visit.
        Assert.Contains("Book a private visit", offered);
        Assert.Contains($"href=\"/Shops/1/Appointments/Book?day={iso}&amp;time=10%3A00&amp;privateVisit=true\"", offered);
        Assert.Contains("Book this private visit?", confirm);
        Assert.Contains("name=\"address\"", confirm);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);

        var after = await customer.PageAsync("/Shops/1/Appointments");
        Assert.Contains("Your private visit is booked:", after);
        Assert.Contains("class=\"visit-badge\">Private visit</span> Kerkstraat 1, 9000 Gent", after);
        var sent = Assert.Single(app.Mail.Sent, mail => mail.Email == email);
        Assert.Equal((AppointmentMail.Booked, "Kerkstraat 1, 9000 Gent"), (sent.Mail, sent.HomeAddress));
        Assert.Contains("class=\"visit-badge\">Private visit</span>", await customer.PageAsync("/Shops/1"));

        var agenda = await admin.PageAsync($"/Admin/Agenda?day={iso}");
        var visits = await admin.PageAsync("/Admin/Agenda/PrivateVisits");
        Assert.Contains("class=\"visit-badge\">Private visit</span> Kerkstraat 1, 9000 Gent", agenda);
        Assert.Contains("Thuis Geknipt", visits);
        Assert.Contains("Kerkstraat 1, 9000 Gent", visits);
        Assert.Contains($"href=\"/Admin/Agenda?day={iso}\"", visits);
    }

    // Someone with a visit in the shop and a private visit must see which one they are cancelling.
    [Fact]
    public async Task The_cancel_pages_of_a_private_visit_show_the_address_and_those_of_a_shop_visit_do_not()
    {
        await OpenEveryDayAsync();
        using var customer = await RegisterAsync("Twee Soorten");
        var admin = await app.AdminAsync();
        var home = $"{Tomorrow.AddDays(12):yyyy-MM-dd}";
        var shop = $"{Tomorrow.AddDays(13):yyyy-MM-dd}";
        await customer.PostAsync(
            "/Shops/1/Appointments/Book", await customer.PageAsync($"/Shops/1/Appointments/Book?day={home}&time=10%3A00&privateVisit=true"),
            ("day", home), ("time", "10:00"), ("privateVisit", "true"), ("address", "Kerkstraat 1, 9000 Gent"));
        await BookAsync(customer, DateOnly.Parse(shop), "10:00");

        var page = await customer.PageAsync("/Shops/1/Appointments");
        var paths = System.Text.RegularExpressions.Regex.Matches(page, "href=\"(/Shops/1/Appointments/Cancel/(\\d+))\"")
            .Select(match => (Path: match.Groups[1].Value, Id: match.Groups[2].Value)).ToList();
        Assert.Equal(2, paths.Count);

        // The list is in date order: the private visit first, then the visit in the shop. The barber's
        // page finds an appointment by its day, so each one gets its own.
        var (homePath, homeId) = paths[0];
        var (shopPath, shopId) = paths[1];
        var customerHome = await customer.PageAsync(homePath);
        var barberHome = await admin.PageAsync($"/Admin/Agenda/Cancel/{homeId}?day={home}");
        var customerShop = await customer.PageAsync(shopPath);
        var barberShop = await admin.PageAsync($"/Admin/Agenda/Cancel/{shopId}?day={shop}");

        const string Private = "class=\"visit-badge\">Private visit</span> Kerkstraat 1, 9000 Gent";
        Assert.Contains(Private, customerHome);
        Assert.Contains(Private, barberHome);
        Assert.DoesNotContain("Kerkstraat", customerShop);
        Assert.DoesNotContain("visit-badge", customerShop);
        Assert.DoesNotContain("Kerkstraat", barberShop);
        Assert.DoesNotContain("visit-badge", barberShop);
        // And these are the pages of the right appointments.
        Assert.Contains("Twee Soorten", barberShop);
        Assert.Contains("Twee Soorten", barberHome);
    }

    [Fact]
    public async Task A_private_visit_without_an_address_asks_again_and_books_nothing()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = await RegisterAsync("Vergeet Adres", email);
        var iso = $"{Tomorrow.AddDays(9):yyyy-MM-dd}";
        var confirm = await customer.PageAsync($"/Shops/1/Appointments/Book?day={iso}&time=10%3A00&privateVisit=true");

        var answer = await customer.PostAsync(
            "/Shops/1/Appointments/Book", confirm,
            ("day", iso), ("time", "10:00"), ("privateVisit", "true"), ("address", "   "));
        var page = await answer.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains("Fill in the address where the barber should come.", page);
        Assert.Contains("name=\"address\"", page);
        Assert.DoesNotContain(app.Mail.Sent, mail => mail.Email == email);
        Assert.DoesNotContain("Cancel appointment", await customer.PageAsync("/Shops/1/Appointments"));
    }

    [Fact]
    public async Task An_address_that_comes_with_an_ordinary_booking_is_not_kept()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = await RegisterAsync("Gewoon Boeken", email);
        var iso = $"{Tomorrow.AddDays(10):yyyy-MM-dd}";
        var confirm = await customer.PageAsync($"/Shops/1/Appointments/Book?day={iso}&time=10%3A00");

        await customer.PostAsync("/Shops/1/Appointments/Book", confirm, ("day", iso), ("time", "10:00"), ("address", "Kerkstraat 1"));

        var page = await customer.PageAsync("/Shops/1/Appointments");
        Assert.Contains("Your appointment is booked:", page);
        Assert.DoesNotContain("Kerkstraat", page);
        Assert.DoesNotContain("class=\"visit-badge\"", page);
        Assert.Null(Assert.Single(app.Mail.Sent, mail => mail.Email == email).HomeAddress);
    }

    [Fact]
    public async Task The_list_of_private_visits_is_for_the_barber_only()
    {
        using var visitor = app.NewBrowser();
        using var customer = await RegisterAsync("Mag Niet Kijken");
        var admin = await app.AdminAsync();

        var forVisitor = await visitor.GetAsync("/Admin/Agenda/PrivateVisits");
        var forCustomer = await customer.GetAsync("/Admin/Agenda/PrivateVisits");
        var forBarber = await admin.GetAsync("/Admin/Agenda/PrivateVisits");

        Assert.Equal("/Account/Login", forVisitor.Headers.Location!.AbsolutePath);
        Assert.Equal("/Account/AccessDenied", forCustomer.Headers.Location!.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, forBarber.StatusCode);
        Assert.True(forBarber.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task The_private_visit_pages_are_in_the_language_of_the_phone()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = app.NewBrowser();
        customer.Speaks("nl-BE");
        await customer.RegisterAsync("Spreekt Privé", email);
        await app.JoinAsync(email);
        var iso = $"{Tomorrow.AddDays(11):yyyy-MM-dd}";

        var offered = WebUtility.HtmlDecode(await customer.PageAsync($"/Shops/1/Appointments?day={iso}&privateVisit=true"));
        var confirm = WebUtility.HtmlDecode(await customer.PageAsync($"/Shops/1/Appointments/Book?day={iso}&time=10%3A00&privateVisit=true"));

        Assert.Contains("Een privébezoek boeken", offered);
        Assert.Contains("In de zaak", offered);
        Assert.Contains("Je adres", confirm);
    }

    // ---- Helpers

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    // A new customer with a card at the shop, so that they can book.
    private async Task<Browser> RegisterAsync(string name, string? email = null)
    {
        email ??= NewEmail();
        var customer = app.NewBrowser();
        await customer.RegisterAsync(name, email);
        await app.JoinAsync(email);
        return customer;
    }

    // The barber saves the opening hours: every day from 09:00 to 17:00, half an hour each.
    private async Task OpenEveryDayAsync()
    {
        var admin = await app.AdminAsync();
        var fields = new List<(string, string)> { ("Minutes", "30") };
        foreach (var (day, index) in Enum.GetValues<DayOfWeek>().Select((day, index) => (day, index)))
        {
            fields.Add(($"Days[{index}].Day", day.ToString()));
            fields.Add(($"Days[{index}].Open", "true"));
            fields.Add(($"Days[{index}].Opens", "09:00"));
            fields.Add(($"Days[{index}].Closes", "17:00"));
        }

        var answer = await admin.PostAsync(
            "/Admin/Agenda/Hours", await admin.PageAsync("/Admin/Agenda/Hours"), [.. fields]);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
    }

    private static async Task<HttpResponseMessage> BookAsync(Browser customer, DateOnly day, string time)
    {
        var confirm = await customer.PageAsync(
            $"/Shops/1/Appointments/Book?day={day:yyyy-MM-dd}&time={Uri.EscapeDataString(time)}");
        return await customer.PostAsync("/Shops/1/Appointments/Book", confirm, ("day", $"{day:yyyy-MM-dd}"), ("time", time));
    }

    // The address of the "Cancel appointment" button of the one appointment on the page.
    private static async Task<string> CancelPathAsync(Browser customer)
    {
        var page = await customer.PageAsync("/Shops/1/Appointments");
        var start = page.IndexOf("href=\"/Shops/1/Appointments/Cancel/", StringComparison.Ordinal) + "href=\"".Length;
        return page[start..page.IndexOf('"', start)];
    }
}
