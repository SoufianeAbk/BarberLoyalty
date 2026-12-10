using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Tests.Database;

// What the database itself guarantees, also when the code above it would get it wrong.
[Collection(DatabaseCollection.Name)]
public class DatabaseRulesTests(DatabaseFixture database)
{
    private readonly TestShop shop = new(database);

    private Visit VisitOf(string customer, int tokenId, DateOnly day) => new()
    {
        ShopId = shop.Id,
        CustomerId = customer,
        VisitTokenId = tokenId,
        Day = day,
        VisitedAt = shop.Clock.GetUtcNow(),
    };

    private async Task SaveAsync(Visit visit)
    {
        await using var db = database.CreateContext();
        db.Visits.Add(visit);
        await db.SaveChangesAsync();
    }

    [Fact]
    public void Every_change_to_the_model_has_a_migration()
    {
        using var db = database.CreateContext();

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task A_customer_cannot_have_two_visits_on_one_day()
    {
        var customer = await shop.AddCustomerAsync();
        var day = new DateOnly(2026, 6, 15);
        await SaveAsync(VisitOf(customer, (await shop.NewCodeAsync()).Id, day));

        var otherToken = (await shop.NewCodeAsync()).Id;

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(VisitOf(customer, otherToken, day)));
        await SaveAsync(VisitOf(customer, otherToken, day.AddDays(1)));
    }

    [Fact]
    public async Task A_code_cannot_belong_to_two_visits()
    {
        var day = new DateOnly(2026, 6, 15);
        var token = (await shop.NewCodeAsync()).Id;
        await SaveAsync(VisitOf(await shop.AddCustomerAsync(), token, day));

        var other = await shop.AddCustomerAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(VisitOf(other, token, day)));
    }

    [Fact]
    public async Task Only_one_request_can_mark_a_code_as_used()
    {
        var id = (await shop.NewCodeAsync()).Id;
        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var firstCopy = await first.VisitTokens.SingleAsync(token => token.Id == id);
        var secondCopy = await second.VisitTokens.SingleAsync(token => token.Id == id);

        firstCopy.UsedAt = shop.Clock.GetUtcNow();
        secondCopy.UsedAt = shop.Clock.GetUtcNow();
        await first.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_appointments_cannot_start_at_the_same_time()
    {
        // A date that no other test uses.
        var day = new DateOnly(2027, 3, 4);
        await SaveAsync(AppointmentOn(day, await shop.AddCustomerAsync()));

        var other = await shop.AddCustomerAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(AppointmentOn(day, other)));
        // Nor can the shop keep that time for itself.
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(AppointmentOn(day, null)));
    }

    private Appointment AppointmentOn(DateOnly day, string? customer) => new()
    {
        ShopId = shop.Id,
        CustomerId = customer,
        Day = day,
        StartsAt = new TimeOnly(9, 0),
        EndsAt = new TimeOnly(9, 30),
    };

    private async Task SaveAsync(Appointment appointment)
    {
        await using var db = database.CreateContext();
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Deleting_a_customer_deletes_their_visits_and_changes()
    {
        var customer = await shop.AddCustomerAsync();
        var other = await shop.AddCustomerAsync();
        await shop.VisitAsync(customer);
        await shop.VisitAsync(other);
        await shop.CorrectAsync(customer, 1);

        await using var db = database.CreateContext();
        db.Users.Remove(await db.Users.SingleAsync(user => user.Id == customer));
        await db.SaveChangesAsync();

        Assert.False(await db.Visits.AnyAsync(visit => visit.CustomerId == customer));
        Assert.False(await db.PointAdjustments.AnyAsync(change => change.CustomerId == customer));
        Assert.Equal(1, await shop.PointsAsync(other));
    }

    [Fact]
    public async Task The_visit_is_stored_with_the_day_in_Brussels()
    {
        var customer = await shop.AddCustomerAsync();
        // 00:30 on 16 June in Brussels, still 15 June in UTC.
        var scanned = new DateTimeOffset(2026, 6, 15, 22, 30, 0, TimeSpan.Zero);
        shop.Clock.MoveTo(scanned);

        Assert.Equal(VisitStatus.Accepted, (await shop.VisitAsync(customer)).Status);

        await using var db = database.CreateContext();
        var visit = await db.Visits.SingleAsync(v => v.CustomerId == customer);
        Assert.Equal(new DateOnly(2026, 6, 16), visit.Day);
        Assert.Equal(scanned, visit.VisitedAt);
    }
}
