using System.Net;
using System.Text.Json;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests.Shops;

// Switching a shop off, on again and deleting it, over HTTP: what that means for its barber and
// its customers, and that another shop notices nothing.
public class DisableShopPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    private const string Shops = "/Platform/Shops";

    private static readonly TimeOnly Eleven = new(11, 0);

    private static DateOnly Tomorrow => ShopCalendar.DayOf(DateTimeOffset.UtcNow).AddDays(1);

    [Fact]
    public async Task A_shop_that_is_switched_off_shuts_its_barber_out_and_closes_their_screen()
    {
        var admin = await app.AdminAsync();
        using var off = await app.OpenShopAsync();
        using var other = await app.OpenShopAsync();
        using var screen = await LiveSocket.OpenAsync(off.Barber);
        using var otherScreen = await LiveSocket.OpenAsync(other.Barber);

        var answer = await PressAsync(admin, "Disable", off.Id);

        Assert.Equal($"{Shops}/Details/{off.Id}", answer.Headers.Location!.ToString());
        Assert.True(await screen.IsClosedByServerAsync(), "The screen of the barber is still connected.");
        Assert.Equal(HttpStatusCode.Forbidden, (await LiveConnection.NegotiateAsync(off.Barber)).StatusCode);
        var counter = await off.Barber.GetAsync("/Admin/Customers");
        Assert.Equal("/Account/AccessDenied", counter.Headers.Location!.AbsolutePath);
        // Opening the app says why, instead of showing an empty card.
        var start = await off.Barber.GetAsync("/");
        Assert.Equal("/Account/AccessDenied", start.Headers.Location!.ToString());
        Assert.Contains("is disabled on this platform", await off.Barber.PageAsync("/Account/AccessDenied"));

        // The platform admin sees it, and cannot invite anyone to it for now.
        var details = await admin.PageAsync($"{Shops}/Details/{off.Id}");
        Assert.Contains("Disabled since", details);
        // And when to delete it, if it stopped for good.
        Assert.Contains("the privacy policy says its data goes after 30 days", details);
        var email = RunningApp.NewEmail();
        await admin.PostAsync($"{Shops}/Invite/{off.Id}", details, ("email", email));
        Assert.Contains("Enable the shop first", await admin.PageAsync($"{Shops}/Details/{off.Id}"));
        Assert.DoesNotContain(app.Invitations.Sent, sent => sent.Email == email);

        // The other shop notices nothing.
        using var customer = await app.NewCustomerAsync(other.Id, "Komt Gewoon Langs");
        await otherScreen.ReceiveAsync("Komt Gewoon Langs");
        Assert.Contains("Komt Gewoon Langs", await other.Barber.PageAsync("/Admin/Customers"));
        Assert.DoesNotContain("Disabled since", await admin.PageAsync($"{Shops}/Details/{other.Id}"));

        // Switched on again, the barber is back.
        await PressAsync(admin, "Enable", off.Id);

        Assert.Contains("is enabled again.", await admin.PageAsync($"{Shops}/Details/{off.Id}"));
        await off.Barber.PageAsync("/Admin/Customers");
        using var again = await LiveSocket.OpenAsync(off.Barber);
    }

    [Fact]
    public async Task Nobody_can_scan_or_book_at_a_shop_that_is_switched_off()
    {
        var admin = await app.AdminAsync();
        using var off = await app.OpenShopAsync();
        using var other = await app.OpenShopAsync();
        await OpenEveryDayAsync(off.Id);
        await OpenEveryDayAsync(other.Id);
        using var customer = await app.NewCustomerAsync(off.Id, "Vaste Klant");
        await app.JoinAsync(customer.Email, other.Id);
        using var stranger = app.NewBrowser();
        await stranger.RegisterAsync("Nieuwe Klant", RunningApp.NewEmail());
        // Made just before the shop is switched off.
        string code;
        using (var scope = app.CreateScope(off.Id))
        {
            code = (await scope.ServiceProvider.GetRequiredService<VisitService>().CreateTokenAsync()).Code;
        }

        await PressAsync(admin, "Disable", off.Id);

        // The code is worth nothing now, to a customer and to someone new alike, and nobody joins.
        foreach (var phone in new[] { customer.Phone, stranger })
        {
            var scanned = await phone.PostAsync(
                "/Scan/Redeem", await phone.PageAsync("/Scan"), ("code", code), ("join", "true"));
            using var answer = JsonDocument.Parse(await scanned.Content.ReadAsStringAsync());
            Assert.Equal("ShopDisabled", answer.RootElement.GetProperty("status").GetString());
            Assert.Equal(
                "This shop is not available right now. Nothing was recorded.",
                answer.RootElement.GetProperty("message").GetString());
        }

        Assert.Equal(1, await CountAsync(off.Id, db => db.Visits.CountAsync()));
        Assert.Equal(1, await CountAsync(off.Id, db => db.ShopCustomers.CountAsync()));

        // The card stays to look at, with its points, but offers nothing.
        var card = await customer.Phone.PageAsync($"/Shops/{off.Id}");
        Assert.Contains("This shop is not available right now", card);
        Assert.Contains("1/7", card);
        // Neither on the page nor in the menu.
        Assert.DoesNotContain($"/Shops/{off.Id}/Appointments", card);
        Assert.Contains("Not available right now", await customer.Phone.PageAsync("/Cards"));
        var appointments = await customer.Phone.PageAsync($"/Shops/{off.Id}/Appointments");
        Assert.Contains("This shop is not available right now", appointments);
        Assert.DoesNotContain("/Appointments/Book?", appointments);

        // A booking sent anyway is refused.
        await customer.Phone.PostAsync(
            $"/Shops/{off.Id}/Appointments/Book",
            appointments,
            ("day", Tomorrow.ToString("yyyy-MM-dd")),
            ("time", "11:00"));
        Assert.Equal(0, await CountAsync(off.Id, db => db.Appointments.CountAsync()));

        // The other shop works as before.
        await app.ScanAsync(other.Id, customer.Phone);
        Assert.Contains("/Appointments/Book?", await customer.Phone.PageAsync($"/Shops/{other.Id}/Appointments"));
        // And leaving the shop that is off still works.
        var left = await customer.Phone.PostAsync($"/Shops/{off.Id}/Leave", card);
        Assert.Equal("/Cards", left.Headers.Location!.ToString());
        Assert.Equal(0, await CountAsync(off.Id, db => db.ShopCustomers.CountAsync()));
    }

    [Fact]
    public async Task Switching_a_shop_off_cancels_what_is_still_to_come_and_keeps_everything_else()
    {
        var admin = await app.AdminAsync();
        using var off = await app.OpenShopAsync();
        using var other = await app.OpenShopAsync();
        await OpenEveryDayAsync(off.Id);
        await OpenEveryDayAsync(other.Id);
        using var customer = await app.NewCustomerAsync(off.Id, "Had Twee Afspraken");
        await app.JoinAsync(customer.Email, other.Id);
        await BookAsync(off.Id, customer.Id, Tomorrow);
        await BookAsync(off.Id, customer.Id, Tomorrow.AddDays(1));
        await BookAsync(other.Id, customer.Id, Tomorrow.AddDays(2));
        // A time the shop keeps for itself goes too, and there is nobody to email about it.
        using (var scope = app.CreateScope(off.Id))
        {
            var bookings = scope.ServiceProvider.GetRequiredService<BookingService>();
            Assert.True(await bookings.KeepAsync(Tomorrow, new TimeOnly(15, 0)));
        }

        await PressAsync(admin, "Disable", off.Id);

        var details = await admin.PageAsync($"{Shops}/Details/{off.Id}");
        Assert.Contains("is disabled. Appointments cancelled: 2.", details);
        Assert.DoesNotContain("No email could be sent", details);
        Assert.Equal(0, await CountAsync(off.Id, db => db.Appointments.CountAsync()));
        Assert.Equal(1, await CountAsync(other.Id, db => db.Appointments.CountAsync()));
        Assert.Equal(
            [Tomorrow, Tomorrow.AddDays(1)],
            app.Mail.Sent
                .Where(mail => mail.Email == customer.Email && mail.Mail == AppointmentMail.CancelledShopDisabled)
                .Select(mail => mail.Day));
        Assert.Equal(1, await CountAsync(off.Id, db => db.Visits.CountAsync()));
        Assert.Equal(1, await CountAsync(off.Id, db => db.ShopCustomers.CountAsync()));
        Assert.Equal(7, await CountAsync(off.Id, db => db.OpeningHours.CountAsync()));

        // Switched on again, the shop takes bookings, and what was cancelled stays cancelled.
        await PressAsync(admin, "Enable", off.Id);

        Assert.Equal(0, await CountAsync(off.Id, db => db.Appointments.CountAsync()));
        await BookAsync(off.Id, customer.Id, Tomorrow);
    }

    [Fact]
    public async Task The_platform_admin_hears_when_a_cancellation_could_not_be_emailed()
    {
        var admin = await app.AdminAsync();
        using var off = await app.OpenShopAsync();
        await OpenEveryDayAsync(off.Id);
        using var customer = await app.NewCustomerAsync(off.Id, "Krijgt Niets");
        await BookAsync(off.Id, customer.Id, Tomorrow);

        app.Mail.Works = false;
        try
        {
            await PressAsync(admin, "Disable", off.Id);
        }
        finally
        {
            app.Mail.Works = true;
        }

        Assert.Contains(
            "No email could be sent for 1 of the cancelled appointments.",
            await admin.PageAsync($"{Shops}/Details/{off.Id}"));
        Assert.Equal(0, await CountAsync(off.Id, db => db.Appointments.CountAsync()));
    }

    [Fact]
    public async Task Only_a_shop_that_is_off_can_be_deleted_and_only_what_is_its_own_goes()
    {
        var admin = await app.AdminAsync();
        using var gone = await app.OpenShopAsync();
        using var other = await app.OpenShopAsync();
        using var customer = await app.NewCustomerAsync(gone.Id, "Klant Bij Twee Zaken");
        await app.ScanAsync(other.Id, customer.Phone);
        await AddOneOfEverythingAsync(gone.Id, customer.Id);
        await AddOneOfEverythingAsync(other.Id, customer.Id);
        var before = await RowsOfAsync(other.Id);
        // Every kind of data a shop has is there to be deleted.
        Assert.All(await RowsOfAsync(gone.Id), table => Assert.True(table.Value > 0, $"{table.Key} has no row."));

        // While the shop is on, there is no deleting it.
        var tooSoon = await PressAsync(admin, "Delete", gone.Id);
        var page = await admin.GetAsync($"{Shops}/Delete/{gone.Id}");

        Assert.Equal($"{Shops}/Details/{gone.Id}", tooSoon.Headers.Location!.ToString());
        Assert.Equal($"{Shops}/Details/{gone.Id}", page.Headers.Location!.ToString());
        Assert.All(await RowsOfAsync(gone.Id), table => Assert.True(table.Value > 0, $"{table.Key} lost its rows."));

        await PressAsync(admin, "Disable", gone.Id);
        var confirm = await admin.PageAsync($"{Shops}/Delete/{gone.Id}");
        Assert.Contains("This erases the shop for good", confirm);
        Assert.Contains("Customers: 1", confirm);

        var deleted = await admin.PostAsync($"{Shops}/Delete/{gone.Id}", confirm);

        Assert.Equal("/Platform", deleted.Headers.Location!.ToString());
        var list = await admin.PageAsync("/Platform");
        Assert.Contains("is deleted.", list);
        Assert.DoesNotContain($"href=\"{Shops}/Details/{gone.Id}\"", list);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{Shops}/Details/{gone.Id}")).StatusCode);
        Assert.All(await RowsOfAsync(gone.Id), table => Assert.Equal(0, table.Value));
        // The other shop has everything it had.
        Assert.Equal(before, await RowsOfAsync(other.Id));

        // The accounts stay, and the customer's card at the other shop.
        await app.IdOfAsync(customer.Email);
        await app.IdOfAsync(gone.Email);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Phone.GetAsync($"/Shops/{gone.Id}")).StatusCode);
        await customer.Phone.PageAsync($"/Shops/{other.Id}");
        var counter = await gone.Barber.GetAsync("/Admin/Customers");
        Assert.Equal("/Account/AccessDenied", counter.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task The_app_starts_again_after_shop_1_is_deleted()
    {
        // An app of its own, because shop 1 goes.
        var platform = new RunningApp();
        await platform.InitializeAsync();
        try
        {
            var admin = await platform.AdminAsync();

            await PressAsync(admin, "Disable", Shop.FirstId);
            // The platform admin ran shop 1, and starts at the shops now.
            var start = await admin.GetAsync("/");
            Assert.Equal("/Platform", start.Headers.Location!.ToString());
            await PressAsync(admin, "Delete", Shop.FirstId);

            using var scope = platform.CreateScope(shopId: null);
            var setup = new FirstShopSetup(
                scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<FirstShopSetup>.Instance);
            await setup.StartAsync(CancellationToken.None);

            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.Shops.AnyAsync(shop => shop.Id == Shop.FirstId));
            await admin.PageAsync("/Platform");
        }
        finally
        {
            await platform.DisposeAsync();
        }
    }

    // Presses a button on the page of a shop, as the platform admin does.
    private static async Task<HttpResponseMessage> PressAsync(Browser admin, string button, int shopId) =>
        await admin.PostAsync($"{Shops}/{button}/{shopId}", await admin.PageAsync(Shops));

    private async Task OpenEveryDayAsync(int shopId)
    {
        using var scope = app.CreateScope(shopId);
        var week = Enum.GetValues<DayOfWeek>()
            .Select(day => new OpeningHours { Day = day, Opens = new TimeOnly(10, 0), Closes = new TimeOnly(21, 0) })
            .ToList();
        await scope.ServiceProvider.GetRequiredService<BookingService>().SaveScheduleAsync(Agenda.DefaultLength, week);
    }

    private async Task BookAsync(int shopId, string customerId, DateOnly day)
    {
        using var scope = app.CreateScope(shopId);
        var result = await scope.ServiceProvider.GetRequiredService<BookingService>()
            .BookAsync(customerId, day, Eleven, "en");
        Assert.Equal(BookingStatus.Booked, result.Status);
    }

    // What a visit does not make yet: a point change, opening hours, a closed day, an appointment,
    // a barber with a holiday and a price.
    private async Task AddOneOfEverythingAsync(int shopId, string customerId)
    {
        await OpenEveryDayAsync(shopId);
        await BookAsync(shopId, customerId, Tomorrow);

        using var scope = app.CreateScope(shopId);
        Assert.True(await scope.ServiceProvider.GetRequiredService<CardService>().TryCorrectAsync(customerId, 1));
        await scope.ServiceProvider.GetRequiredService<BookingService>().CloseDayAsync(Tomorrow.AddDays(5));
        // The first barber takes over the appointment.
        var barbers = scope.ServiceProvider.GetRequiredService<BarberService>();
        Assert.Equal(BarberResult.Saved, await barbers.AddAsync("Amir"));
        var barber = Assert.Single(await barbers.ListAsync());
        Assert.Equal(LeaveResult.Added, await barbers.AddLeaveAsync(barber.Id, Tomorrow.AddDays(6), Tomorrow.AddDays(7)));
        Assert.Equal(
            PriceResult.Saved, await scope.ServiceProvider.GetRequiredService<PriceListService>().AddAsync("Haircut", 20));
    }

    // Counts something of one shop.
    private async Task<int> CountAsync(int shopId, Func<ApplicationDbContext, Task<int>> count)
    {
        using var scope = app.CreateScope(shopId);
        return await count(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    // How many rows this shop has in each table with shop data, and in the list of who runs it.
    // The tables come from the model, so that a new one cannot be forgotten when deleting a shop.
    private async Task<Dictionary<string, int>> RowsOfAsync(int shopId)
    {
        using var scope = app.CreateScope(shopId: null);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var rows = new Dictionary<string, int>();
        foreach (var type in db.Model.GetEntityTypes().Where(
            type => typeof(IShopData).IsAssignableFrom(type.ClrType) || type.ClrType == typeof(ShopAdmin)))
        {
            var table = type.GetTableName()!;
            // The name of the table comes from the app itself, and the number is a parameter.
#pragma warning disable EF1002
            rows[table] = await db.Database
                .SqlQueryRaw<int>($"SELECT COUNT(*) AS [Value] FROM [{table}] WHERE [ShopId] = {{0}}", shopId)
                .SingleAsync();
#pragma warning restore EF1002
        }

        return rows;
    }
}
