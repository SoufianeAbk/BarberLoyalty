using BarberLoyalty.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Tests;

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
}
