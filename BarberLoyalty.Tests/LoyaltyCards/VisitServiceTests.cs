using System.Globalization;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BarberLoyalty.Tests.LoyaltyCards;

[Collection(DatabaseCollection.Name)]
public class VisitServiceTests(DatabaseFixture database)
{
    private readonly TestShop shop = new(database);

    private static DateTimeOffset Utc(string time) => DateTimeOffset.Parse(time, CultureInfo.InvariantCulture);

    [Fact]
    public async Task A_new_code_lasts_60_seconds_and_is_not_a_url()
    {
        var token = await shop.NewCodeAsync();

        Assert.Matches("^[A-HJ-NP-Z2-9]{26}$", token.Code);
        Assert.Matches("^[A-HJ-NP-Z2-9]{6}$", token.BackupCode);
        Assert.Equal(TimeSpan.FromSeconds(60), token.ExpiresAt - token.CreatedAt);
        Assert.NotEqual(token.Code, (await shop.NewCodeAsync()).Code);
    }

    [Fact]
    public async Task A_scan_adds_one_point()
    {
        var customer = await shop.AddCustomerAsync();

        var result = await shop.VisitAsync(customer);

        Assert.Equal(new VisitResult(VisitStatus.Accepted, Points: 1), result);
        Assert.Equal(1, await shop.PointsAsync(customer));
    }

    [Fact]
    public async Task The_visit_after_a_full_card_is_free_and_the_card_starts_again()
    {
        var customer = await shop.AddCustomerAsync();
        for (var points = 1; points <= 7; points++)
        {
            Assert.Equal(new VisitResult(VisitStatus.Accepted, points), await shop.VisitNextDayAsync(customer));
        }

        Assert.Equal(new VisitResult(VisitStatus.Accepted, 0, IsFreeVisit: true), await shop.VisitNextDayAsync(customer));
        Assert.Equal(0, await shop.PointsAsync(customer));
        Assert.Equal(new VisitResult(VisitStatus.Accepted, 1), await shop.VisitNextDayAsync(customer));
    }

    [Fact]
    public async Task A_second_scan_on_the_same_day_is_refused_and_leaves_the_code_usable()
    {
        var customer = await shop.AddCustomerAsync();
        await shop.VisitAsync(customer);
        shop.Clock.Advance(TimeSpan.FromHours(3));
        var code = (await shop.NewCodeAsync()).Code;

        Assert.Equal(VisitStatus.AlreadyVisitedToday, (await shop.ScanAsync(customer, code)).Status);
        Assert.Equal(1, await shop.PointsAsync(customer));

        var next = await shop.AddCustomerAsync();
        Assert.Equal(VisitStatus.Accepted, (await shop.ScanAsync(next, code)).Status);
    }

    [Theory]
    // 00:30 and 12:00 on 15 June in Brussels: one day there, two days in UTC.
    [InlineData("2026-06-14T22:30:00Z", "2026-06-15T10:00:00Z", VisitStatus.AlreadyVisitedToday)]
    // 23:00 on 15 June and 00:30 on 16 June in Brussels: two days there, one day in UTC.
    [InlineData("2026-06-15T21:00:00Z", "2026-06-15T22:30:00Z", VisitStatus.Accepted)]
    // The same in winter.
    [InlineData("2026-01-10T22:30:00Z", "2026-01-10T23:30:00Z", VisitStatus.Accepted)]
    public async Task One_visit_per_calendar_day_in_Brussels(string first, string second, VisitStatus expected)
    {
        var customer = await shop.AddCustomerAsync();
        shop.Clock.MoveTo(Utc(first));
        await shop.VisitAsync(customer);

        shop.Clock.MoveTo(Utc(second));

        Assert.Equal(expected, (await shop.VisitAsync(customer)).Status);
    }

    [Theory]
    [InlineData(59, VisitStatus.Accepted)]
    [InlineData(60, VisitStatus.Expired)]
    [InlineData(61, VisitStatus.Expired)]
    public async Task A_code_expires_after_60_seconds(int secondsLater, VisitStatus expected)
    {
        var customer = await shop.AddCustomerAsync();
        var token = await shop.NewCodeAsync();

        shop.Clock.Advance(TimeSpan.FromSeconds(secondsLater));

        Assert.Equal(expected, (await shop.ScanAsync(customer, token.Code)).Status);
    }

    [Fact]
    public async Task A_code_works_only_once()
    {
        var first = await shop.AddCustomerAsync();
        var second = await shop.AddCustomerAsync();
        var code = (await shop.NewCodeAsync()).Code;
        await shop.ScanAsync(first, code);

        Assert.Equal(VisitStatus.AlreadyUsed, (await shop.ScanAsync(second, code)).Status);
        Assert.Equal(0, await shop.PointsAsync(second));
    }

    [Fact]
    public async Task An_unknown_code_is_refused()
    {
        var customer = await shop.AddCustomerAsync();

        Assert.Equal(VisitStatus.UnknownCode, (await shop.ScanAsync(customer, "BARBERLOYALTY-TEST-ABC234")).Status);
    }

    [Fact]
    public async Task The_backup_code_works_however_it_is_typed()
    {
        var customer = await shop.AddCustomerAsync();
        var backupCode = (await shop.NewCodeAsync()).BackupCode;
        var typed = $" {backupCode[..3]}-{backupCode[3..]} ".ToLowerInvariant();

        Assert.Equal(new VisitResult(VisitStatus.Accepted, 1), await shop.TypeAsync(customer, typed));
    }

    [Fact]
    public async Task Attempts_on_the_backup_code_are_limited()
    {
        var customer = await shop.AddCustomerAsync();
        for (var attempt = 1; attempt <= BackupCodeAttemptLimiter.MaxAttempts; attempt++)
        {
            // 0 is not used in codes, so this one never exists.
            Assert.Equal(VisitStatus.UnknownCode, (await shop.TypeAsync(customer, "000000")).Status);
        }

        var token = await shop.NewCodeAsync();
        Assert.Equal(VisitStatus.TooManyAttempts, (await shop.TypeAsync(customer, token.BackupCode)).Status);

        // Scanning the QR code is not limited.
        Assert.Equal(VisitStatus.Accepted, (await shop.ScanAsync(customer, token.Code)).Status);
    }

    [Fact]
    public async Task Two_phones_scanning_the_same_code_give_one_visit()
    {
        for (var round = 0; round < 10; round++)
        {
            var first = await shop.AddCustomerAsync();
            var second = await shop.AddCustomerAsync();
            var code = (await shop.NewCodeAsync()).Code;

            var results = await Task.WhenAll(
                Task.Run(() => shop.ScanAsync(first, code)),
                Task.Run(() => shop.ScanAsync(second, code)));

            Assert.Equal(
                [VisitStatus.Accepted, VisitStatus.AlreadyUsed],
                results.Select(result => result.Status).Order());
            Assert.Equal(1, await shop.PointsAsync(first) + await shop.PointsAsync(second));
        }
    }

    // The next two tests make sure the other scan lands exactly between the checks and the save,
    // which two scans at the same time only do by chance.
    [Fact]
    public async Task A_code_used_by_someone_else_during_the_scan_is_refused()
    {
        var slow = await shop.AddCustomerAsync();
        var fast = await shop.AddCustomerAsync();
        var code = (await shop.NewCodeAsync()).Code;

        var result = await shop.ScanAsync(slow, code, new BeforeSaving(() => shop.ScanAsync(fast, code)));

        Assert.Equal(VisitStatus.AlreadyUsed, result.Status);
        Assert.Equal(0, await shop.PointsAsync(slow));
        Assert.Equal(1, await shop.PointsAsync(fast));
    }

    [Fact]
    public async Task A_visit_recorded_on_a_second_phone_during_the_scan_is_refused()
    {
        var customer = await shop.AddCustomerAsync();
        var code = (await shop.NewCodeAsync()).Code;
        var otherCode = (await shop.NewCodeAsync()).Code;

        var result = await shop.ScanAsync(
            customer, code, new BeforeSaving(() => shop.ScanAsync(customer, otherCode)));

        Assert.Equal(VisitStatus.AlreadyVisitedToday, result.Status);
        Assert.Equal(1, await shop.PointsAsync(customer));

        // The refused scan did not use up its code.
        await using var db = database.CreateContext();
        Assert.Null((await db.VisitTokens.SingleAsync(token => token.Code == code)).UsedAt);
    }

    [Fact]
    public async Task Manual_changes_do_not_count_for_the_daily_limit()
    {
        var customer = await shop.AddCustomerAsync();
        await shop.SetPaperCardAsync(customer, 3);

        Assert.Equal(new VisitResult(VisitStatus.Accepted, 4), await shop.VisitAsync(customer));
        Assert.True(await shop.CorrectAsync(customer, 1));
        Assert.Equal(VisitStatus.AlreadyVisitedToday, (await shop.VisitAsync(customer)).Status);
        Assert.Equal(5, await shop.PointsAsync(customer));
    }

    // ---- The first visit to a shop

    [Fact]
    public async Task A_first_scan_asks_before_joining_and_stores_nothing()
    {
        var customer = await shop.AddCustomerAsync(joined: false);
        var token = await shop.NewCodeAsync();

        var result = await shop.ScanAsync(customer, token.Code);

        Assert.Equal(VisitStatus.JoinNeeded, result.Status);
        Assert.NotEmpty(result.ShopName!);
        Assert.False(await shop.HasJoinedAsync(customer));
        Assert.Empty(shop.Screen.Visits);
        await using (var db = database.CreateContext())
        {
            Assert.Null((await db.VisitTokens.SingleAsync(row => row.Id == token.Id)).UsedAt);
            Assert.False(await db.Visits.AnyAsync(visit => visit.CustomerId == customer));
        }

        // Saying yes records the visit and joins. After that nothing is asked any more.
        Assert.Equal(new VisitResult(VisitStatus.Accepted, 1), await shop.ScanAndJoinAsync(customer, token.Code));
        Assert.True(await shop.HasJoinedAsync(customer));
        shop.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(
            new VisitResult(VisitStatus.Accepted, 2),
            await shop.ScanAsync(customer, (await shop.NewCodeAsync()).Code));
    }

    [Fact]
    public async Task A_typed_code_asks_before_joining_too()
    {
        var customer = await shop.AddCustomerAsync(joined: false);
        var backupCode = (await shop.NewCodeAsync()).BackupCode;

        Assert.Equal(VisitStatus.JoinNeeded, (await shop.TypeAsync(customer, backupCode)).Status);
        Assert.False(await shop.HasJoinedAsync(customer));
        Assert.Equal(VisitStatus.Accepted, (await shop.TypeAsync(customer, backupCode, join: true)).Status);
        Assert.True(await shop.HasJoinedAsync(customer));
    }

    [Fact]
    public async Task Saying_yes_after_the_code_ran_out_joins_nothing()
    {
        var customer = await shop.AddCustomerAsync(joined: false);
        var code = (await shop.NewCodeAsync()).Code;
        Assert.Equal(VisitStatus.JoinNeeded, (await shop.ScanAsync(customer, code)).Status);

        shop.Clock.Advance(VisitService.CodeLifetime);

        Assert.Equal(VisitStatus.Expired, (await shop.ScanAndJoinAsync(customer, code)).Status);
        Assert.False(await shop.HasJoinedAsync(customer));
    }

    [Fact]
    public async Task Two_new_customers_saying_yes_to_the_same_code_leave_one_of_them_a_customer()
    {
        var slow = await shop.AddCustomerAsync(joined: false);
        var fast = await shop.AddCustomerAsync(joined: false);
        var code = (await shop.NewCodeAsync()).Code;
        // Both are asked, because asking does not take the code.
        Assert.Equal(VisitStatus.JoinNeeded, (await shop.ScanAsync(slow, code)).Status);
        Assert.Equal(VisitStatus.JoinNeeded, (await shop.ScanAsync(fast, code)).Status);

        var result = await shop.ScanAndJoinAsync(
            slow, code, new BeforeSaving(() => shop.ScanAndJoinAsync(fast, code)));

        Assert.Equal(VisitStatus.AlreadyUsed, result.Status);
        Assert.False(await shop.HasJoinedAsync(slow));
        Assert.True(await shop.HasJoinedAsync(fast));
    }

    // Does something else just before the intercepted context saves.
    private sealed class BeforeSaving(Func<Task> action) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await action();
            return result;
        }
    }
}
