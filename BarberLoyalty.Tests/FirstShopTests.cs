using BarberLoyalty.Web;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests;

// What happens when the app that knows several shops is published over the app for one: the
// migration AddShops gives everything in the database to shop 1, and the startup step gives that
// shop its name and its barber.
public class FirstShopTests
{
    [Fact]
    public async Task Everything_from_before_becomes_shop_1_and_nothing_is_lost()
    {
        await using var database = new TemporaryDatabase();
        await database.MigrateToJustBeforeAsync("AddShops");
        await FillAsTheOneShopAppDidAsync(database.Context);

        await database.Migrator.MigrateAsync();

        var db = database.Context;
        var shop = await db.Shops.AsNoTracking().SingleAsync();
        Assert.Equal(
            (Shop.FirstId, Shop.PlaceholderName, Shop.DefaultPointsNeeded),
            (shop.Id, shop.Name, shop.PointsNeeded));

        // The context is about shop 1, so what it counts is shop 1's.
        Assert.Equal(2, await db.VisitTokens.CountAsync());
        Assert.Equal(2, await db.Visits.CountAsync());
        Assert.Equal(1, await db.PointAdjustments.CountAsync());
        Assert.Equal(7, await db.OpeningHours.CountAsync());
        Assert.Equal(new DateOnly(2026, 7, 21), (await db.ClosedDays.SingleAsync()).Day);
        Assert.Equal(45, (await db.BookingSettings.SingleAsync()).AppointmentMinutes);
        var appointments = await db.Appointments.OrderBy(row => row.StartsAt).ToListAsync();
        Assert.Equal(
            [("anna", "Kerkstraat 1, 9000 Gent"), (null, null)],
            appointments.Select(row => (row.CustomerId, row.HomeAddress)));
        // Every account there was has a card, and the card has the same points as before: three
        // from a paper card and one visit.
        Assert.Equal(
            ["anna", "barber", "bram"],
            await db.ShopCustomers.Select(row => row.CustomerId).Order().ToListAsync());
        var cards = new CardService(db, DatabaseFixture.InShop(Shop.FirstId), TimeProvider.System);
        Assert.Equal(4, await cards.GetPointsAsync("anna"));

        // No column is left with a value of its own for the shop, which would quietly give a new
        // row to shop 1.
        Assert.Equal(0, await CountAsync(db, """
            SELECT COUNT(*) AS [Value] FROM sys.columns
            WHERE name = N'ShopId' AND (is_nullable = 1 OR default_object_id <> 0)
            """));
    }

    [Fact]
    public async Task Starting_the_app_gives_shop_1_its_name_and_its_barber_once()
    {
        await using var database = new TemporaryDatabase();
        await database.MigrateToJustBeforeAsync("AddShops");
        await FillAsTheOneShopAppDidAsync(database.Context);
        await database.Migrator.MigrateAsync();

        await StartAsync(database, "Barber@Example.test", " Kapsalon Test ", "vragen@kapsalon.example");

        await AssertShopAsync(database);

        // The next start changes nothing, also when the settings have changed since.
        await StartAsync(database, "someone.else@example.test", "Another name", "other@example.test");

        await AssertShopAsync(database);
    }

    [Fact]
    public async Task A_database_that_is_not_up_to_date_is_left_alone()
    {
        await using var database = new TemporaryDatabase();
        await database.MigrateToJustBeforeAsync("AddShops");

        // On a developer's computer the app can start before "dotnet ef database update".
        await StartAsync(database, "barber@example.test", "Kapsalon Test", null);

        Assert.Equal(0, await CountAsync(
            database.Context, "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = N'Shops'"));
    }

    private static async Task AssertShopAsync(TemporaryDatabase database)
    {
        var db = database.Context;
        var shop = await db.Shops.AsNoTracking().SingleAsync();
        Assert.Equal(("Kapsalon Test", "vragen@kapsalon.example"), (shop.Name, shop.ContactEmail));
        var barber = await db.ShopAdmins.AsNoTracking().SingleAsync();
        Assert.Equal((Shop.FirstId, "BARBER@EXAMPLE.TEST"), (barber.ShopId, barber.NormalizedEmail));
        // The barber's own account is no longer a customer; everyone else still is.
        Assert.Equal(
            ["anna", "bram"],
            await db.ShopCustomers.Select(row => row.CustomerId).Order().ToListAsync());
    }

    // What the app does when it starts, with these settings.
    private static async Task StartAsync(
        TemporaryDatabase database, string adminEmail, string shopName, string? contactEmail)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddBarberLoyalty(database.ConnectionString)
            .Configure<AdminOptions>(options => options.Email = adminEmail)
            .Configure<ShopOptions>(options =>
            {
                options.Name = shopName;
                options.ContactEmail = contactEmail;
            })
            .BuildServiceProvider();

        var setup = new FirstShopSetup(
            services.GetRequiredService<IServiceScopeFactory>(), NullLogger<FirstShopSetup>.Instance);
        await setup.StartAsync(CancellationToken.None);
    }

    // A barber and two customers with visits, a paper card, appointments, a closed date and other
    // settings than the usual ones, in the tables as they were before AddShops. The opening hours
    // are there already: an earlier migration filled them in.
    private static Task FillAsTheOneShopAppDidAsync(ApplicationDbContext db) => db.Database.ExecuteSqlRawAsync(
        """
        INSERT INTO [AspNetUsers] ([Id], [Name], [UserName], [NormalizedUserName], [Email], [NormalizedEmail],
            [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
        SELECT [Id], [Id], [Id] + N'@example.test', UPPER([Id]) + N'@EXAMPLE.TEST', [Id] + N'@example.test',
            UPPER([Id]) + N'@EXAMPLE.TEST', 1, 0, 0, 0, 0
        FROM (VALUES (N'barber'), (N'anna'), (N'bram')) AS [People]([Id]);

        INSERT INTO [VisitTokens] ([Code], [BackupCode], [CreatedAt], [ExpiresAt], [UsedAt])
        VALUES (N'FIRSTCODE', N'AAAAAA', '2026-06-01 10:00 +00:00', '2026-06-01 10:01 +00:00', '2026-06-01 10:00 +00:00'),
            (N'SECONDCODE', N'BBBBBB', '2026-06-02 10:00 +00:00', '2026-06-02 10:01 +00:00', '2026-06-02 10:00 +00:00');

        INSERT INTO [Visits] ([CustomerId], [VisitedAt], [Day], [VisitTokenId])
        SELECT IIF([Code] = N'FIRSTCODE', N'anna', N'bram'), [UsedAt], CAST([UsedAt] AS date), [Id]
        FROM [VisitTokens];

        INSERT INTO [PointAdjustments] ([CustomerId], [CreatedAt], [Kind], [Value])
        VALUES (N'anna', '2026-05-30 10:00 +00:00', 2, 3);

        INSERT INTO [Appointments] ([CustomerId], [Day], [StartsAt], [EndsAt], [CreatedAt], [Language], [HomeAddress])
        VALUES (N'anna', '2026-07-01', '10:00', '10:45', '2026-06-01 10:00 +00:00', N'nl', N'Kerkstraat 1, 9000 Gent'),
            (NULL, '2026-07-01', '11:00', '11:45', '2026-06-01 10:00 +00:00', NULL, NULL);

        INSERT INTO [ClosedDays] ([Day]) VALUES ('2026-07-21');

        INSERT INTO [BookingSettings] ([Id], [AppointmentMinutes]) VALUES (1, 45);
        """);

    private static Task<int> CountAsync(ApplicationDbContext db, string query) =>
        db.Database.SqlQueryRaw<int>(query).SingleAsync();
}
