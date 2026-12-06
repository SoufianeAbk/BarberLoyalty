using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests;

// The shop as one test sees it: its own clock and attempt count on the shared database.
// Every call gets a fresh database context, like a request to the app. After a scan or a
// manual change the clock moves a second, so that each has its own place in the history.
internal sealed class TestShop
{
    private readonly DatabaseFixture database;
    private readonly BackupCodeAttemptLimiter limiter;

    public TestShop(DatabaseFixture database)
    {
        this.database = database;
        limiter = new BackupCodeAttemptLimiter(Clock);
    }

    // Monday 15 June 2026, 10:00 in Brussels.
    public FakeClock Clock { get; } = new(new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero));

    // What the admin screen was told.
    public RecordingNotifier Screen { get; } = new();

    public async Task<string> AddCustomerAsync(string name = "Test customer")
    {
        await using var db = database.CreateContext();
        var email = $"{Guid.NewGuid():N}@example.com";
        var customer = new ApplicationUser
        {
            Name = name,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
        };

        db.Users.Add(customer);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    public async Task<VisitToken> NewCodeAsync()
    {
        await using var db = database.CreateContext();
        return await VisitsOn(db).CreateTokenAsync();
    }

    public async Task<VisitResult> ScanAsync(string customer, string code, params IInterceptor[] interceptors)
    {
        await using var db = database.CreateContext(interceptors);
        var result = await VisitsOn(db).RedeemQrCodeAsync(customer, code);
        Tick();
        return result;
    }

    public async Task<VisitResult> TypeAsync(string customer, string backupCode)
    {
        await using var db = database.CreateContext();
        var result = await VisitsOn(db).RedeemBackupCodeAsync(customer, backupCode);
        Tick();
        return result;
    }

    // A visit the usual way: the admin makes a code and the customer scans it.
    public async Task<VisitResult> VisitAsync(string customer) =>
        await ScanAsync(customer, (await NewCodeAsync()).Code);

    // The same on a later day.
    public Task<VisitResult> VisitNextDayAsync(string customer)
    {
        Clock.Advance(TimeSpan.FromDays(1));
        return VisitAsync(customer);
    }

    public async Task<int> PointsAsync(string customer)
    {
        await using var db = database.CreateContext();
        return await CardsOn(db).GetPointsAsync(customer);
    }

    public async Task<bool> CorrectAsync(string customer, int change)
    {
        await using var db = database.CreateContext();
        var changed = await CardsOn(db).TryCorrectAsync(customer, change);
        Tick();
        return changed;
    }

    public async Task SetPaperCardAsync(string customer, int points)
    {
        await using var db = database.CreateContext();
        await CardsOn(db).SetFromPaperCardAsync(customer, points);
        Tick();
    }

    // What the admin screen finds out when it asks about a code.
    public async Task<CodeState?> CodeStateAsync(int tokenId)
    {
        await using var db = database.CreateContext();
        return await VisitsOn(db).GetCodeStateAsync(tokenId);
    }

    private CardService CardsOn(ApplicationDbContext db) => new(db, Clock);

    private VisitService VisitsOn(ApplicationDbContext db) =>
        new(db, CardsOn(db), limiter, Clock, Screen, NullLogger<VisitService>.Instance);

    private void Tick() => Clock.Advance(TimeSpan.FromSeconds(1));
}
