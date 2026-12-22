using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests.Shops;

// Two shops on one database: what one of them does, the other does not see, and every rule counts
// for each on its own. Each test opens two shops of its own, on one clock.
public class TwoShopsTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>
{
    // The clock starts on Monday 15 June 2026 at 10:00 in Brussels.
    private static readonly DateOnly Tuesday = new(2026, 6, 16);

    // ---- Visits and cards

    [Fact]
    public async Task A_code_of_one_shop_is_recorded_there_only_and_joins_that_shop_only()
    {
        var (one, two) = await TwoShopsAsync();
        var customer = await one.AddCustomerAsync(joined: false);
        var code = await one.NewCodeAsync();

        // The phone says nothing about a shop: the code does.
        Assert.Equal(VisitStatus.Accepted, (await one.ScanAndJoinAsync(customer, code.Code)).Status);

        Assert.True(await one.HasJoinedAsync(customer));
        Assert.False(await two.HasJoinedAsync(customer));
        Assert.Equal(1, await one.PointsAsync(customer));
        Assert.Equal(0, await two.PointsAsync(customer));
        Assert.Equal(one.Id, Assert.Single(one.Screen.Visits).ShopId);
        // The other shop's screen cannot even ask about the code.
        Assert.NotNull(await one.CodeStateAsync(code.Id));
        Assert.Null(await two.CodeStateAsync(code.Id));
    }

    [Fact]
    public async Task A_card_in_one_shop_does_not_join_the_customer_to_another()
    {
        var (one, two) = await TwoShopsAsync();
        var customer = await one.AddCustomerAsync();
        var code = await two.NewCodeAsync();

        var result = await two.ScanAsync(customer, code.Code);

        // They are asked first, by the name of the shop that showed the code.
        Assert.Equal(VisitStatus.JoinNeeded, result.Status);
        Assert.Equal("Another shop", result.ShopName);
        Assert.False(await two.HasJoinedAsync(customer));
        Assert.Empty(two.Screen.Visits);
    }

    [Fact]
    public async Task Whoever_runs_a_shop_is_not_its_customer_but_can_be_one_next_door()
    {
        var (one, two) = await TwoShopsAsync();
        var barber = await one.AddCustomerAsync(joined: false);
        await MakeBarberAsync(barber, one);
        var own = await one.NewCodeAsync();

        Assert.Equal(VisitStatus.OwnShop, (await one.ScanAndJoinAsync(barber, own.Code)).Status);
        Assert.False(await one.HasJoinedAsync(barber));
        // The code is still there for a customer.
        var customer = await one.AddCustomerAsync();
        Assert.Equal(VisitStatus.Accepted, (await one.ScanAsync(customer, own.Code)).Status);

        Assert.Equal(VisitStatus.Accepted, (await two.VisitAsync(barber)).Status);
        Assert.True(await two.HasJoinedAsync(barber));
    }

    [Fact]
    public async Task A_backup_code_that_can_still_be_used_at_one_shop_is_not_given_to_another()
    {
        var (one, two) = await TwoShopsAsync();
        one.BackupCodes = new GivenCodes("SAME23");
        two.BackupCodes = new GivenCodes("SAME23", "XYZ789");

        var first = await one.NewCodeAsync();
        var second = await two.NewCodeAsync();

        Assert.Equal("SAME23", first.BackupCode);
        Assert.Equal("XYZ789", second.BackupCode);
        // So what a customer types can only lead to the shop that showed it.
        var customer = await one.AddCustomerAsync(joined: false);
        Assert.Equal(VisitStatus.Accepted, (await one.TypeAsync(customer, "SAME23", join: true)).Status);
        Assert.True(await one.HasJoinedAsync(customer));
        Assert.False(await two.HasJoinedAsync(customer));
    }

    [Fact]
    public async Task A_customer_can_visit_two_shops_on_one_day_but_each_only_once()
    {
        var (one, two) = await TwoShopsAsync();
        var customer = await one.AddCustomerAsync(joined: false);

        Assert.Equal(VisitStatus.Accepted, (await one.VisitAsync(customer)).Status);
        Assert.Equal(VisitStatus.Accepted, (await two.VisitAsync(customer)).Status);
        Assert.Equal(VisitStatus.AlreadyVisitedToday, (await one.VisitAsync(customer)).Status);
        Assert.Equal(VisitStatus.AlreadyVisitedToday, (await two.VisitAsync(customer)).Status);

        Assert.Equal(1, await one.PointsAsync(customer));
        Assert.Equal(1, await two.PointsAsync(customer));
    }

    [Fact]
    public async Task The_database_allows_one_visit_a_day_in_each_shop()
    {
        var (one, two) = await TwoShopsAsync();
        var customer = await one.AddCustomerAsync();

        await SaveAsync(await VisitOfAsync(one, customer));
        await SaveAsync(await VisitOfAsync(two, customer));

        var again = await VisitOfAsync(one, customer);
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(again));
        var againThere = await VisitOfAsync(two, customer);
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(againThere));
    }

    [Fact]
    public async Task Each_shop_has_its_own_number_of_points()
    {
        var (one, two) = await TwoShopsAsync(pointsNeededByTheSecond: 2);
        var customer = await one.AddCustomerAsync(joined: false);

        Assert.Equal(new VisitResult(VisitStatus.Accepted, 1, false, 2), await two.VisitAsync(customer));
        Assert.Equal(new VisitResult(VisitStatus.Accepted, 2, false, 2), await two.VisitNextDayAsync(customer));
        // The third visit is the free one there, while the other shop needs seven.
        Assert.Equal(new VisitResult(VisitStatus.Accepted, 0, true, 2), await two.VisitNextDayAsync(customer));
        Assert.Equal(new VisitResult(VisitStatus.Accepted, 1, false, 7), await one.VisitAsync(customer));

        // Nor can a barber give more points than their shop needs.
        Assert.True(await two.CorrectAsync(customer, 1));
        Assert.True(await two.CorrectAsync(customer, 1));
        Assert.False(await two.CorrectAsync(customer, 1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => two.SetPaperCardAsync(customer, 3));
        Assert.Equal(1, await one.PointsAsync(customer));
    }

    [Fact]
    public async Task A_manual_change_in_one_shop_leaves_the_card_in_the_other_alone()
    {
        var (one, two) = await TwoShopsAsync();
        var customer = await one.AddCustomerAsync();
        await two.JoinAsync(customer);

        await one.SetPaperCardAsync(customer, 5);
        await two.CorrectAsync(customer, 1);

        Assert.Equal(5, await one.PointsAsync(customer));
        Assert.Equal(1, await two.PointsAsync(customer));
    }

    // ---- The agenda

    [Fact]
    public async Task A_time_can_be_taken_in_each_shop_but_only_once_in_each()
    {
        var (one, two) = await TwoShopsAsync();
        await OpenOnTuesdaysAsync(one);
        await OpenOnTuesdaysAsync(two);

        Assert.Equal(BookingStatus.Booked, (await BookAsync(one, await one.AddCustomerAsync(), "09:00")).Status);
        Assert.Equal(BookingStatus.Booked, (await BookAsync(two, await two.AddCustomerAsync(), "09:00")).Status);
        Assert.Equal(BookingStatus.NotFree, (await BookAsync(one, await one.AddCustomerAsync(), "09:00")).Status);
        Assert.Equal(BookingStatus.NotFree, (await BookAsync(two, await two.AddCustomerAsync(), "09:00")).Status);
    }

    [Fact]
    public async Task The_database_allows_one_appointment_at_a_time_in_each_shop()
    {
        var (one, two) = await TwoShopsAsync();

        await SaveAsync(KeptTimeIn(one));
        await SaveAsync(KeptTimeIn(two));

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(KeptTimeIn(one)));
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(KeptTimeIn(two)));
    }

    [Fact]
    public async Task A_shop_cannot_see_or_cancel_another_shops_appointments()
    {
        var (one, two) = await TwoShopsAsync();
        await OpenOnTuesdaysAsync(one);
        await OpenOnTuesdaysAsync(two);
        var customer = await one.AddCustomerAsync();
        await BookAsync(one, customer, "09:30", "Kerkstraat 1, 9000 Gent");
        var id = Assert.Single(await OnAgendaAsync(one, agenda => agenda.GetUpcomingAsync(customer))).Id;

        var theirDay = await OnAgendaAsync(two, agenda => agenda.GetDayAsync(Tuesday));
        Assert.All(theirDay.Entries, entry => Assert.Null(entry.Appointment));
        Assert.Empty(await OnAgendaAsync(two, agenda => agenda.GetPrivateVisitsAsync()));
        Assert.Empty(await OnAgendaAsync(two, agenda => agenda.GetUpcomingAsync(customer)));
        Assert.False((await OnAgendaAsync(two, agenda => agenda.CancelByShopAsync(id))).Cancelled);
        Assert.False((await OnAgendaAsync(two, agenda => agenda.CancelAsync(customer, id))).Cancelled);

        Assert.Single(await OnAgendaAsync(one, agenda => agenda.GetPrivateVisitsAsync()));
        Assert.Single(await OnAgendaAsync(one, agenda => agenda.GetUpcomingAsync(customer)));
    }

    [Fact]
    public async Task Opening_hours_closed_dates_and_the_length_of_an_appointment_are_each_shops_own()
    {
        var (one, two) = await TwoShopsAsync();
        await SaveScheduleAsync(one, 30, Hours(DayOfWeek.Tuesday, "09:00", "12:00"));
        await SaveScheduleAsync(two, 60, Hours(DayOfWeek.Wednesday, "13:00", "17:00"));
        await CloseAsync(one, Tuesday);

        var first = await OnAgendaAsync(one, agenda => agenda.GetScheduleAsync());
        var second = await OnAgendaAsync(two, agenda => agenda.GetScheduleAsync());

        Assert.Equal(30, first.Minutes);
        Assert.Equal(DayOfWeek.Tuesday, Assert.Single(first.Week).Key);
        Assert.Equal(60, second.Minutes);
        Assert.Equal(DayOfWeek.Wednesday, Assert.Single(second.Week).Key);
        Assert.True((await OnAgendaAsync(one, agenda => agenda.GetDayAsync(Tuesday))).IsClosedByShop);
        Assert.False((await OnAgendaAsync(two, agenda => agenda.GetDayAsync(Tuesday))).IsClosedByShop);

        // Opening that date in the other shop does not open it here, and saving the hours there
        // again does not touch the hours here.
        await OnAgendaAsync(two, async agenda =>
        {
            await agenda.OpenDayAsync(Tuesday);
            return true;
        });
        await SaveScheduleAsync(two, 45);
        Assert.True((await OnAgendaAsync(one, agenda => agenda.GetDayAsync(Tuesday))).IsClosedByShop);
        Assert.Single((await OnAgendaAsync(one, agenda => agenda.GetScheduleAsync())).Week);
        Assert.Equal(30, (await OnAgendaAsync(one, agenda => agenda.GetScheduleAsync())).Minutes);
        Assert.Empty((await OnAgendaAsync(two, agenda => agenda.GetScheduleAsync())).Week);
    }

    // ---- Nothing without a shop

    [Fact]
    public async Task Without_a_current_shop_nothing_of_any_shop_is_found()
    {
        var (one, two) = await TwoShopsAsync();
        foreach (var shop in new[] { one, two })
        {
            // One row in every table with shop data.
            var customer = await shop.AddCustomerAsync();
            await shop.VisitAsync(customer);
            await shop.CorrectAsync(customer, 1);
            await OpenOnTuesdaysAsync(shop);
            await BookAsync(shop, customer, "10:00");
            await CloseAsync(shop, Tuesday.AddDays(7));
            await using var db = database.CreateContext(DatabaseFixture.InShop(shop.Id));
            Assert.Equal(
                PriceResult.Saved,
                await new PriceListService(db, DatabaseFixture.InShop(shop.Id)).AddAsync("Haircut", 20));
        }

        await using var nowhere = database.CreateContext(new CurrentShop());
        await using var inTwo = database.CreateContext(DatabaseFixture.InShop(two.Id));

        await ShowsAsync(nowhere.ShopCustomers, inTwo.ShopCustomers, two);
        await ShowsAsync(nowhere.Visits, inTwo.Visits, two);
        await ShowsAsync(nowhere.VisitTokens, inTwo.VisitTokens, two);
        await ShowsAsync(nowhere.PointAdjustments, inTwo.PointAdjustments, two);
        await ShowsAsync(nowhere.Appointments, inTwo.Appointments, two);
        await ShowsAsync(nowhere.OpeningHours, inTwo.OpeningHours, two);
        await ShowsAsync(nowhere.ClosedDays, inTwo.ClosedDays, two);
        await ShowsAsync(nowhere.BookingSettings, inTwo.BookingSettings, two);
        await ShowsAsync(nowhere.PriceListItems, inTwo.PriceListItems, two);
    }

    // The test above lists the tables there are now. This one also catches the next one.
    [Fact]
    public void Every_table_with_shop_data_has_a_filter_on_the_current_shop()
    {
        using var db = database.CreateContext();

        var shopData = db.Model.GetEntityTypes()
            // Who runs a shop is read to find out which shop it is, so before there is one.
            .Where(type => type.ClrType != typeof(ShopAdmin) && type.FindProperty(nameof(IShopData.ShopId)) is not null)
            .ToList();

        Assert.True(shopData.Count >= 8);
        Assert.All(shopData, type =>
        {
            Assert.True(typeof(IShopData).IsAssignableFrom(type.ClrType), $"{type.ClrType.Name} is not IShopData.");
            Assert.NotEmpty(type.GetDeclaredQueryFilters());
        });
    }

    // ---- Helpers

    private async Task<(TestShop One, TestShop Two)> TwoShopsAsync(
        int pointsNeededByTheSecond = Shop.DefaultPointsNeeded)
    {
        var one = await new TestShop(database).AnotherShopAsync();
        return (one, await one.AnotherShopAsync(pointsNeededByTheSecond));
    }

    // Makes an account the barber of a shop: by its email address, once that is proven.
    private async Task MakeBarberAsync(string account, TestShop shop)
    {
        await using var db = database.CreateContext();
        var user = await db.Users.SingleAsync(row => row.Id == account);
        user.EmailConfirmed = true;
        db.ShopAdmins.Add(new ShopAdmin { ShopId = shop.Id, NormalizedEmail = user.NormalizedEmail! });
        await db.SaveChangesAsync();
    }

    // Nothing without a current shop, and only the rows of that shop with one.
    private static async Task ShowsAsync<T>(IQueryable<T> nowhere, IQueryable<T> inShop, TestShop shop)
        where T : class, IShopData
    {
        Assert.Empty(await nowhere.ToListAsync());
        var rows = await inShop.ToListAsync();
        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Equal(shop.Id, row.ShopId));
    }

    private static async Task<Visit> VisitOfAsync(TestShop shop, string customer) => new()
    {
        ShopId = shop.Id,
        CustomerId = customer,
        VisitTokenId = (await shop.NewCodeAsync()).Id,
        Day = new DateOnly(2026, 6, 15),
        VisitedAt = shop.Clock.GetUtcNow(),
    };

    // A time the shop keeps for itself.
    private static Appointment KeptTimeIn(TestShop shop) => new()
    {
        ShopId = shop.Id,
        Day = Tuesday,
        StartsAt = At("09:00"),
        EndsAt = At("09:30"),
    };

    private async Task SaveAsync(object row)
    {
        await using var db = database.CreateContext();
        db.Add(row);
        await db.SaveChangesAsync();
    }

    private static TimeOnly At(string time) => TimeOnly.ParseExact(time, "HH:mm");

    private static OpeningHours Hours(DayOfWeek day, string opens, string closes) =>
        new() { Day = day, Opens = At(opens), Closes = At(closes) };

    private async Task<T> OnAgendaAsync<T>(TestShop shop, Func<BookingService, Task<T>> action)
    {
        await using var db = shop.Open(out var current);
        return await action(new BookingService(
            db, current, shop.Clock, new RecordingMailer(), NullLogger<BookingService>.Instance));
    }

    private Task SaveScheduleAsync(TestShop shop, int minutes, params OpeningHours[] week) =>
        OnAgendaAsync(shop, async agenda =>
        {
            await agenda.SaveScheduleAsync(minutes, week);
            return true;
        });

    private Task OpenOnTuesdaysAsync(TestShop shop) =>
        SaveScheduleAsync(shop, 30, Hours(DayOfWeek.Tuesday, "09:00", "12:00"));

    private Task CloseAsync(TestShop shop, DateOnly day) => OnAgendaAsync(shop, async agenda =>
    {
        await agenda.CloseDayAsync(day);
        return true;
    });

    private Task<BookingResult> BookAsync(TestShop shop, string customer, string time, string? address = null) =>
        OnAgendaAsync(shop, agenda => agenda.BookAsync(customer, Tuesday, At(time), "en", address));

    // Gives these backup codes, one after the other.
    private sealed class GivenCodes(params string[] codes) : IBackupCodeGenerator
    {
        private int next;

        public string Next() => codes[next++];
    }
}
