using System.Net;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests;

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

        var card = await customer.PageAsync("/");
        var screen = await admin.PageAsync("/Admin");

        Assert.Contains("href=\"/Appointments\"", card);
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

        var forVisitor = await visitor.GetAsync("/Appointments");
        var customerOnAgenda = await customer.GetAsync("/Admin/Agenda");
        var adminOnBooking = await admin.GetAsync("/Appointments");
        var mine = await customer.GetAsync("/Appointments");
        var agenda = await admin.GetAsync("/Admin/Agenda");

        Assert.Equal("/Account/Login", forVisitor.Headers.Location!.AbsolutePath);
        Assert.Equal("/Account/AccessDenied", customerOnAgenda.Headers.Location!.AbsolutePath);
        Assert.Equal("/Admin/Agenda", adminOnBooking.Headers.Location!.ToString());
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

        var offered = await customer.PageAsync($"/Appointments?day={day:yyyy-MM-dd}");
        var answer = await BookAsync(customer, day, "10:00");

        Assert.Contains($"href=\"/Appointments/Book?day={day:yyyy-MM-dd}&amp;time=10%3A00\"", offered);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        var after = await customer.PageAsync("/Appointments");
        Assert.Contains("Your appointment is booked:", after);
        Assert.Contains("10:00 &#x2013; 10:30", after);
        Assert.Contains("Cancel appointment", after);
        var sent = Assert.Single(app.Mail.Sent, mail => mail.Email == email);
        Assert.Equal((AppointmentMail.Booked, day, "en"), (sent.Mail, sent.Day, sent.Language));
        var card = await customer.PageAsync("/");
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
        var confirm = await second.PageAsync($"/Appointments/Book?day={day:yyyy-MM-dd}&time=10%3A00");
        await BookAsync(first, day, "10:00");

        var offered = await second.PageAsync($"/Appointments?day={day:yyyy-MM-dd}");
        var reload = await second.GetAsync($"/Appointments/Book?day={day:yyyy-MM-dd}&time=10%3A00");
        await second.PostAsync("/Appointments/Book", confirm, ("day", $"{day:yyyy-MM-dd}"), ("time", "10:00"));

        Assert.DoesNotContain($"day={day:yyyy-MM-dd}&amp;time=10%3A00", offered);
        Assert.Equal(HttpStatusCode.Redirect, reload.StatusCode);
        Assert.Contains("That time is not free any more.", await second.PageAsync("/Appointments"));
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
        await other.PostAsync(cancelPath, await other.PageAsync("/Appointments"));

        Assert.Equal(HttpStatusCode.Redirect, peek.StatusCode);
        Assert.Contains("can no longer be cancelled here", await other.PageAsync("/Appointments"));
        Assert.Contains("11:00 &#x2013; 11:30", await customer.PageAsync("/Appointments"));

        var question = await customer.PageAsync(cancelPath);
        var answer = await customer.PostAsync(cancelPath, question);

        Assert.Contains("Cancel your appointment?", question);
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        var after = await customer.PageAsync("/Appointments");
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
        Assert.DoesNotContain("09:30 &#x2013; 10:00", await customer.PageAsync("/Appointments"));
    }

    [Fact]
    public async Task The_barber_blocks_a_time_and_closes_a_date()
    {
        await OpenEveryDayAsync();
        using var customer = await RegisterAsync("Ziet Het Niet");
        var admin = await app.AdminAsync();
        var day = Tomorrow.AddDays(5);
        var agendaPath = $"/Admin/Agenda?day={day:yyyy-MM-dd}";
        var offeredPath = $"/Appointments?day={day:yyyy-MM-dd}";

        await admin.PostAsync(
            "/Admin/Agenda/Keep", await admin.PageAsync(agendaPath), ("day", $"{day:yyyy-MM-dd}"), ("time", "09:00"));

        Assert.Contains("Blocked", await admin.PageAsync(agendaPath));
        Assert.DoesNotContain($"day={day:yyyy-MM-dd}&amp;time=09%3A00", await customer.PageAsync(offeredPath));

        await admin.PostAsync("/Admin/Agenda/Close", await admin.PageAsync(agendaPath), ("day", $"{day:yyyy-MM-dd}"));

        Assert.Contains("Closed on this date.", await admin.PageAsync(agendaPath));
        // Neither the day nor any of its times is offered.
        var offered = await customer.PageAsync(offeredPath);
        Assert.DoesNotContain($"href=\"/Appointments?day={day:yyyy-MM-dd}#times\"", offered);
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

        var book = await customer.PostWithoutTokenAsync("/Appointments/Book", ("day", day), ("time", "10:00"));
        var close = await admin.PostWithoutTokenAsync("/Admin/Agenda/Close", ("day", day));

        Assert.Equal(HttpStatusCode.BadRequest, book.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, close.StatusCode);
        Assert.Contains($"day={day}&amp;time=10%3A00", await customer.PageAsync($"/Appointments?day={day}"));
    }

    [Fact]
    public async Task The_pages_and_the_confirmation_are_in_the_language_of_the_phone()
    {
        await OpenEveryDayAsync();
        var email = NewEmail();
        using var customer = app.NewBrowser();
        customer.Speaks("nl-BE");
        await customer.RegisterAsync("Spreekt Nederlands", email);
        var day = Tomorrow.AddDays(7);

        var offered = WebUtility.HtmlDecode(await customer.PageAsync($"/Appointments?day={day:yyyy-MM-dd}"));
        await BookAsync(customer, day, "10:00");

        Assert.Contains("Een moment boeken", offered);
        string[] weekdays = ["zondag", "maandag", "dinsdag", "woensdag", "donderdag", "vrijdag", "zaterdag"];
        Assert.Contains(weekdays[(int)day.DayOfWeek], offered);
        Assert.Equal("nl", Assert.Single(app.Mail.Sent, mail => mail.Email == email).Language);
    }

    // ---- Helpers

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    private async Task<Browser> RegisterAsync(string name, string? email = null)
    {
        var customer = app.NewBrowser();
        await customer.RegisterAsync(name, email ?? NewEmail());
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
            $"/Appointments/Book?day={day:yyyy-MM-dd}&time={Uri.EscapeDataString(time)}");
        return await customer.PostAsync("/Appointments/Book", confirm, ("day", $"{day:yyyy-MM-dd}"), ("time", time));
    }

    // The address of the "Cancel appointment" button of the one appointment on the page.
    private static async Task<string> CancelPathAsync(Browser customer)
    {
        var page = await customer.PageAsync("/Appointments");
        var start = page.IndexOf("href=\"/Appointments/Cancel/", StringComparison.Ordinal) + "href=\"".Length;
        return page[start..page.IndexOf('"', start)];
    }
}
