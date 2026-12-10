using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BarberLoyalty.Tests.LoyaltyCards;

// The manual changes of the admin.
[Collection(DatabaseCollection.Name)]
public class CardServiceTests(DatabaseFixture database)
{
    private readonly TestShop shop = new(database);

    private async Task<List<PointAdjustment>> LogOfAsync(string customer)
    {
        await using var db = database.CreateContext();
        return await db.PointAdjustments
            .Where(change => change.CustomerId == customer)
            .OrderBy(change => change.Id)
            .ToListAsync();
    }

    [Fact]
    public async Task A_new_customer_has_no_points()
    {
        Assert.Equal(0, await shop.PointsAsync(await shop.AddCustomerAsync()));
    }

    [Fact]
    public async Task Adding_and_removing_points_is_logged()
    {
        var customer = await shop.AddCustomerAsync();
        var added = shop.Clock.GetUtcNow();

        Assert.True(await shop.CorrectAsync(customer, 3));
        Assert.True(await shop.CorrectAsync(customer, -1));

        Assert.Equal(2, await shop.PointsAsync(customer));
        var log = await LogOfAsync(customer);
        Assert.Equal(
            [(PointAdjustmentKind.Correction, 3), (PointAdjustmentKind.Correction, -1)],
            log.Select(change => (change.Kind, change.Value)));
        Assert.Equal(added, log[0].CreatedAt);
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(0, 8)]
    [InlineData(7, 1)]
    [InlineData(3, -4)]
    public async Task A_correction_outside_0_to_7_is_refused_and_not_logged(int points, int change)
    {
        var customer = await shop.AddCustomerAsync();
        await shop.SetPaperCardAsync(customer, points);

        Assert.False(await shop.CorrectAsync(customer, change));

        Assert.Equal(points, await shop.PointsAsync(customer));
        Assert.Single(await LogOfAsync(customer)); // only the paper card
    }

    [Fact]
    public async Task A_correction_of_zero_is_not_a_change()
    {
        var customer = await shop.AddCustomerAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => shop.CorrectAsync(customer, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(7)]
    public async Task A_paper_card_sets_the_points_and_is_logged(int points)
    {
        var customer = await shop.AddCustomerAsync();
        await shop.CorrectAsync(customer, 2);

        await shop.SetPaperCardAsync(customer, points);

        Assert.Equal(points, await shop.PointsAsync(customer));
        var last = (await LogOfAsync(customer))[^1];
        Assert.Equal((PointAdjustmentKind.PaperCard, points), (last.Kind, last.Value));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(8)]
    public async Task A_paper_card_has_0_to_7_points(int points)
    {
        var customer = await shop.AddCustomerAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => shop.SetPaperCardAsync(customer, points));

        Assert.Empty(await LogOfAsync(customer));
    }

    [Fact]
    public async Task A_full_paper_card_makes_the_next_visit_free()
    {
        var customer = await shop.AddCustomerAsync();
        await shop.SetPaperCardAsync(customer, 7);

        var result = await shop.VisitAsync(customer);

        Assert.True(result.IsFreeVisit);
        Assert.Equal(0, await shop.PointsAsync(customer));
    }

    // ---- Two things at the same moment. What a change does to a card is stored with it, so the
    // second one has to be worked out from what the first one left.

    [Fact]
    public async Task Two_changes_at_the_same_moment_both_count()
    {
        var customer = await shop.AddCustomerAsync();

        // Two taps on "+1", the second while the first is being saved.
        var changed = await CorrectAsync(customer, 1, new BeforeFirstSave(() => shop.CorrectAsync(customer, 1)));

        Assert.True(changed);
        Assert.Equal(2, await shop.PointsAsync(customer));
        Assert.Equal([1, 2], (await LogOfAsync(customer)).Select(change => change.PointsAfter));
    }

    [Fact]
    public async Task Two_changes_at_the_same_moment_cannot_overfill_a_card()
    {
        var customer = await shop.AddCustomerAsync();
        await shop.SetPaperCardAsync(customer, 6);

        Assert.False(await CorrectAsync(customer, 1, new BeforeFirstSave(() => shop.CorrectAsync(customer, 1))));

        Assert.Equal(7, await shop.PointsAsync(customer));
    }

    [Fact]
    public async Task A_point_the_barber_adds_during_a_scan_counts_too()
    {
        var customer = await shop.AddCustomerAsync();
        var code = (await shop.NewCodeAsync()).Code;

        var result = await shop.ScanAsync(customer, code, new BeforeFirstSave(() => shop.CorrectAsync(customer, 1)));

        Assert.Equal(new VisitResult(VisitStatus.Accepted, 2), result);
        Assert.Equal(2, await shop.PointsAsync(customer));
    }

    // A correction on a database context that does something else first.
    private async Task<bool> CorrectAsync(string customer, int change, IInterceptor interceptor)
    {
        var current = DatabaseFixture.InShop(shop.Id);
        await using var db = database.CreateContext(current, interceptor);
        return await new CardService(db, current, shop.Clock).TryCorrectAsync(customer, change);
    }

    // Does something else just before the first save of the context it is added to.
    private sealed class BeforeFirstSave(Func<Task> action) : SaveChangesInterceptor
    {
        private bool done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!done)
            {
                done = true;
                await action();
            }

            return result;
        }
    }
}
