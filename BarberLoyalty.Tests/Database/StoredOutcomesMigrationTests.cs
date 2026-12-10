using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Tests.Database;

// What happens to the cards when the app that stores what each visit did is published over the one
// that worked it out again every time: the migration AddShopSettings fills it in for everything
// that is there, with the number of points each shop needs at that moment.
public class StoredOutcomesMigrationTests
{
    [Fact]
    public async Task Every_visit_and_change_gets_what_it_did_to_its_card()
    {
        await using var database = new TemporaryDatabase();
        await database.MigrateToJustBeforeAsync("AddShopSettings");
        await FillAsBeforeAsync(database.Context);

        await database.Migrator.MigrateAsync();

        var db = database.Context;
        var visits = await db.Visits.IgnoreQueryFilters().AsNoTracking()
            .OrderBy(visit => visit.ShopId).ThenBy(visit => visit.CustomerId).ThenBy(visit => visit.VisitedAt)
            .ToListAsync();
        Assert.Equal(
            [
                // Shop 1 needs seven points. Anna came in with a paper card of five.
                (1, "anna", false, 6, 7),
                (1, "anna", true, 0, 7),
                (1, "anna", false, 1, 7),
                (1, "bram", false, 1, 7),
                // The other shop needs two.
                (2, "anna", false, 1, 2),
                (2, "anna", false, 2, 2),
                (2, "anna", true, 0, 2),
                (2, "anna", false, 1, 2),
            ],
            visits.Select(visit =>
                (visit.ShopId, visit.CustomerId, visit.IsFreeVisit, visit.PointsAfter, visit.PointsNeeded)));

        var changes = await db.PointAdjustments.AsNoTracking().OrderBy(change => change.CreatedAt).ToListAsync();
        Assert.Equal(
            // The paper card, a correction that stops at a full card, and one that stops at 0.
            [(5, 7), (7, 7), (0, 7)],
            changes.Select(change => (change.PointsAfter, change.PointsNeeded)));

        var cards = new CardService(db, DatabaseFixture.InShop(Shop.FirstId), TimeProvider.System);
        Assert.Equal(0, await cards.GetPointsAsync("anna"));
        Assert.Equal(1, await cards.GetPointsAsync("bram"));
        Assert.Null((await db.Shops.AsNoTracking().SingleAsync(shop => shop.Id == Shop.FirstId)).Reward);
    }

    // Two customers at shop 1 and at a second shop, in the tables as they were before
    // AddShopSettings.
    private static Task FillAsBeforeAsync(ApplicationDbContext db) => db.Database.ExecuteSqlRawAsync(
        """
        INSERT INTO [AspNetUsers] ([Id], [Name], [UserName], [NormalizedUserName], [Email], [NormalizedEmail],
            [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
        SELECT [Id], [Id], [Id] + N'@example.test', UPPER([Id]) + N'@EXAMPLE.TEST', [Id] + N'@example.test',
            UPPER([Id]) + N'@EXAMPLE.TEST', 1, 0, 0, 0, 0
        FROM (VALUES (N'anna'), (N'bram')) AS [People]([Id]);

        INSERT INTO [Shops] ([Name], [PointsNeeded], [CreatedAt]) VALUES (N'Two', 2, '2026-05-01 10:00 +00:00');

        INSERT INTO [ShopCustomers] ([ShopId], [CustomerId], [JoinedAt])
        VALUES (1, N'anna', '2026-05-01 10:00 +00:00'), (1, N'bram', '2026-05-01 10:00 +00:00'),
            (2, N'anna', '2026-05-01 10:00 +00:00');

        DECLARE @visits TABLE ([ShopId] int, [CustomerId] nvarchar(450), [At] datetimeoffset, [Code] nvarchar(6));
        INSERT INTO @visits VALUES
            (1, N'anna', '2026-06-02 10:00 +00:00', N'CODE01'),
            (1, N'anna', '2026-06-04 10:00 +00:00', N'CODE02'),
            (1, N'anna', '2026-06-05 10:00 +00:00', N'CODE03'),
            (1, N'bram', '2026-06-01 10:00 +00:00', N'CODE04'),
            (2, N'anna', '2026-06-02 11:00 +00:00', N'CODE05'),
            (2, N'anna', '2026-06-03 11:00 +00:00', N'CODE06'),
            (2, N'anna', '2026-06-04 11:00 +00:00', N'CODE07'),
            (2, N'anna', '2026-06-07 11:00 +00:00', N'CODE08');

        INSERT INTO [VisitTokens] ([ShopId], [Code], [BackupCode], [CreatedAt], [ExpiresAt], [UsedAt])
        SELECT [ShopId], [Code], [Code], [At], DATEADD(minute, 1, [At]), [At] FROM @visits;

        INSERT INTO [Visits] ([ShopId], [CustomerId], [VisitedAt], [Day], [VisitTokenId])
        SELECT v.[ShopId], v.[CustomerId], v.[At], CAST(v.[At] AS date), t.[Id]
        FROM @visits AS v
        JOIN [VisitTokens] AS t ON t.[Code] = v.[Code];

        INSERT INTO [PointAdjustments] ([ShopId], [CustomerId], [CreatedAt], [Kind], [Value])
        VALUES (1, N'anna', '2026-06-01 10:00 +00:00', 2, 5),
            (1, N'anna', '2026-06-03 10:00 +00:00', 1, 3),
            (1, N'anna', '2026-06-06 10:00 +00:00', 1, -2);
        """);
}
