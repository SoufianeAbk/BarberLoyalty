using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests;

// The card rules on their own, without a database.
public class LoyaltyCardTests
{
    private static readonly DateTimeOffset Start = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    // What every shop starts with.
    private const int Seven = Shop.DefaultPointsNeeded;

    private static Visit VisitOn(int day) => new() { CustomerId = "c", VisitedAt = Start.AddDays(day) };

    private static PointAdjustment ChangeOn(int day, PointAdjustmentKind kind, int value) =>
        new() { CustomerId = "c", CreatedAt = Start.AddDays(day), Kind = kind, Value = value };

    private static IEnumerable<Visit> VisitsOnDays(int count) => Enumerable.Range(0, count).Select(VisitOn);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(6, 6)]
    [InlineData(7, 7)]
    [InlineData(8, 0)] // the eighth visit is the free one
    [InlineData(9, 1)]
    [InlineData(15, 7)]
    [InlineData(16, 0)]
    public void Visits_fill_the_card_and_the_free_visit_empties_it(int visits, int expectedPoints)
    {
        Assert.Equal(expectedPoints, LoyaltyCard.Points(VisitsOnDays(visits), [], Seven));
    }

    [Fact]
    public void Only_a_visit_with_a_full_card_is_free()
    {
        Assert.False(LoyaltyCard.IsFreeVisit(6, Seven));
        Assert.True(LoyaltyCard.IsFreeVisit(7, Seven));
    }

    // A shop can need another number of points than 7.
    [Theory]
    [InlineData(5, 5, 5)]
    [InlineData(5, 6, 0)] // the sixth visit is the free one
    [InlineData(5, 7, 1)]
    [InlineData(10, 8, 8)]
    [InlineData(10, 10, 10)]
    [InlineData(10, 11, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 2, 0)]
    public void The_visit_after_as_many_as_the_shop_needs_is_the_free_one(int pointsNeeded, int visits, int expected)
    {
        Assert.Equal(expected, LoyaltyCard.Points(VisitsOnDays(visits), [], pointsNeeded));
    }

    [Theory]
    [InlineData(5, 4, false)]
    [InlineData(5, 5, true)]
    [InlineData(10, 7, false)]
    [InlineData(10, 10, true)]
    public void A_card_is_full_at_the_number_of_the_shop(int pointsNeeded, int points, bool free)
    {
        Assert.Equal(free, LoyaltyCard.IsFreeVisit(points, pointsNeeded));
        Assert.Equal(free ? 0 : points + 1, LoyaltyCard.AfterVisit(points, pointsNeeded));
    }

    [Theory]
    [InlineData(5, 10, 5)] // never more than the shop needs
    [InlineData(10, 8, 9)]
    [InlineData(10, 20, 10)]
    [InlineData(5, -3, 0)]
    public void A_correction_stays_between_0_and_what_the_shop_needs(int pointsNeeded, int change, int expected)
    {
        PointAdjustment[] changes =
        [
            ChangeOn(0, PointAdjustmentKind.PaperCard, 1),
            ChangeOn(1, PointAdjustmentKind.Correction, change),
        ];

        Assert.Equal(expected, LoyaltyCard.Points([], changes, pointsNeeded));
    }

    [Fact]
    public void Visits_and_manual_changes_count_in_the_order_they_happened()
    {
        // Paper card with 6, a visit (7), one point removed (6), a visit (7), the free visit (0), a visit (1).
        Visit[] visits = [VisitOn(5), VisitOn(1), VisitOn(4), VisitOn(3)];
        PointAdjustment[] changes =
        [
            ChangeOn(2, PointAdjustmentKind.Correction, -1),
            ChangeOn(0, PointAdjustmentKind.PaperCard, 6),
        ];

        Assert.Equal(1, LoyaltyCard.Points(visits, changes, Seven));
    }

    [Fact]
    public void The_history_shows_every_entry_in_order_with_the_points_after_it()
    {
        PointAdjustment[] changes = [ChangeOn(0, PointAdjustmentKind.PaperCard, 7)];

        var history = LoyaltyCard.History([VisitOn(2), VisitOn(1)], changes, Seven).ToList();

        Assert.Equal([Start, Start.AddDays(1), Start.AddDays(2)], history.Select(entry => entry.At));
        Assert.Equal([(false, 7), (true, 0), (false, 1)], history.Select(entry => (entry.IsFreeVisit, entry.PointsAfter)));
        Assert.Equal([changes[0], null, null], history.Select(entry => entry.Adjustment));
    }

    [Fact]
    public void A_paper_card_replaces_the_points_there_were()
    {
        var points = LoyaltyCard.Points(VisitsOnDays(3), [ChangeOn(10, PointAdjustmentKind.PaperCard, 5)], Seven);

        Assert.Equal(5, points);
    }

    [Theory]
    [InlineData(3, 7)]
    [InlineData(-3, 0)]
    public void A_correction_never_leaves_the_card_outside_0_to_7(int change, int expectedPoints)
    {
        PointAdjustment[] changes =
        [
            ChangeOn(0, PointAdjustmentKind.PaperCard, change > 0 ? 6 : 1),
            ChangeOn(1, PointAdjustmentKind.Correction, change),
        ];

        Assert.Equal(expectedPoints, LoyaltyCard.Points([], changes, Seven));
    }
}
