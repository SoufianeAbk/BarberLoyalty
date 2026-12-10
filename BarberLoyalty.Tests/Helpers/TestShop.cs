using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BarberLoyalty.Tests.Helpers;

// A shop as one test sees it: its own clock and attempt count on the shared database. It is
// shop 1 unless it is given another one. Every call gets a fresh database context, like a
// request to the app. After a scan or a manual change the clock moves a second, so that each
// has its own place in the history.
internal sealed class TestShop
{
    private readonly DatabaseFixture database;
    private readonly BackupCodeAttemptLimiter limiter;

    public TestShop(DatabaseFixture database, int id = Shop.FirstId, FakeClock? clock = null)
    {
        this.database = database;
        Id = id;
        // Monday 15 June 2026, 10:00 in Brussels.
        Clock = clock ?? new FakeClock(new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero));
        limiter = new BackupCodeAttemptLimiter(Clock);
    }

    public int Id { get; }

    public FakeClock Clock { get; }

    // What the admin screen was told.
    public RecordingNotifier Screen { get; } = new();

    // Makes the backup codes. A test can replace it to give out the same one twice.
    public IBackupCodeGenerator BackupCodes { get; set; } = new RandomBackupCodeGenerator();

    // One more shop on the same database, living by the same clock.
    public async Task<TestShop> AnotherShopAsync(int pointsNeeded = Shop.DefaultPointsNeeded) =>
        new(database, await database.AddShopAsync(pointsNeeded), Clock);

    // A new account, with a card at this shop unless it has not joined yet.
    public async Task<string> AddCustomerAsync(string name = "Test customer", bool joined = true)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var customer = new ApplicationUser
        {
            Name = name,
            UserName = email,
            NormalizedUserName = email.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
        };

        await using (var db = database.CreateContext())
        {
            db.Users.Add(customer);
            await db.SaveChangesAsync();
        }

        if (joined)
        {
            await JoinAsync(customer.Id);
        }

        return customer.Id;
    }

    // Gives an account a card at this shop.
    public async Task JoinAsync(string customer)
    {
        await using var db = Open(out _);
        db.ShopCustomers.Add(new ShopCustomer { ShopId = Id, CustomerId = customer, JoinedAt = Clock.GetUtcNow() });
        await db.SaveChangesAsync();
    }

    public async Task<bool> HasJoinedAsync(string customer)
    {
        await using var db = Open(out _);
        return await db.ShopCustomers.AnyAsync(member => member.CustomerId == customer);
    }

    public async Task<VisitToken> NewCodeAsync()
    {
        await using var db = Open(out var current);
        return await VisitsOn(db, current).CreateTokenAsync();
    }

    // A scan has no shop until the code says which one it is, like the request of a phone.
    public Task<VisitResult> ScanAsync(string customer, string code, params IInterceptor[] interceptors) =>
        RedeemAsync(customer, code, join: false, interceptors);

    // The same by a customer who said yes to joining the shop.
    public Task<VisitResult> ScanAndJoinAsync(string customer, string code, params IInterceptor[] interceptors) =>
        RedeemAsync(customer, code, join: true, interceptors);

    private async Task<VisitResult> RedeemAsync(string customer, string code, bool join, IInterceptor[] interceptors)
    {
        var current = new CurrentShop();
        await using var db = database.CreateContext(current, interceptors);
        var result = await VisitsOn(db, current).RedeemQrCodeAsync(customer, code, join);
        Tick();
        return result;
    }

    public async Task<VisitResult> TypeAsync(string customer, string backupCode, bool join = false)
    {
        var current = new CurrentShop();
        await using var db = database.CreateContext(current);
        var result = await VisitsOn(db, current).RedeemBackupCodeAsync(customer, backupCode, join);
        Tick();
        return result;
    }

    // A visit the usual way: the barber makes a code and the customer scans it, saying yes if
    // the app asks whether they want to join.
    public async Task<VisitResult> VisitAsync(string customer) =>
        await ScanAndJoinAsync(customer, (await NewCodeAsync()).Code);

    // The same on a later day.
    public Task<VisitResult> VisitNextDayAsync(string customer)
    {
        Clock.Advance(TimeSpan.FromDays(1));
        return VisitAsync(customer);
    }

    public async Task<int> PointsAsync(string customer)
    {
        await using var db = Open(out var current);
        return await CardsOn(db, current).GetPointsAsync(customer);
    }

    public async Task<bool> CorrectAsync(string customer, int change)
    {
        await using var db = Open(out var current);
        var changed = await CardsOn(db, current).TryCorrectAsync(customer, change);
        Tick();
        return changed;
    }

    public async Task SetPaperCardAsync(string customer, int points)
    {
        await using var db = Open(out var current);
        await CardsOn(db, current).SetFromPaperCardAsync(customer, points);
        Tick();
    }

    // What the admin screen finds out when it asks about a code.
    public async Task<CodeState?> CodeStateAsync(int tokenId)
    {
        await using var db = Open(out var current);
        return await VisitsOn(db, current).GetCodeStateAsync(tokenId);
    }

    // A context for a request about this shop.
    public ApplicationDbContext Open(out CurrentShop current)
    {
        current = DatabaseFixture.InShop(Id);
        return database.CreateContext(current);
    }

    private CardService CardsOn(ApplicationDbContext db, ICurrentShop current) => new(db, current, Clock);

    private VisitService VisitsOn(ApplicationDbContext db, ICurrentShop current) => new(
        db, current, CardsOn(db, current), limiter, BackupCodes, Clock, Screen, NullLogger<VisitService>.Instance);

    private void Tick() => Clock.Advance(TimeSpan.FromSeconds(1));
}
