using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests;

// The card rules on their own, without a database.
public class LoyaltyCardTests
{
    private static readonly DateTimeOffset Start = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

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
        Assert.Equal(expectedPoints, LoyaltyCard.Points(VisitsOnDays(visits), []));
    }

    [Fact]
    public void Only_a_visit_with_a_full_card_is_free()
    {
        Assert.False(LoyaltyCard.IsFreeVisit(6));
        Assert.True(LoyaltyCard.IsFreeVisit(7));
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

        Assert.Equal(1, LoyaltyCard.Points(visits, changes));
    }

    [Fact]
    public void The_history_shows_every_entry_in_order_with_the_points_after_it()
    {
        PointAdjustment[] changes = [ChangeOn(0, PointAdjustmentKind.PaperCard, 7)];

        var history = LoyaltyCard.History([VisitOn(2), VisitOn(1)], changes).ToList();

        Assert.Equal([Start, Start.AddDays(1), Start.AddDays(2)], history.Select(entry => entry.At));
        Assert.Equal([(false, 7), (true, 0), (false, 1)], history.Select(entry => (entry.IsFreeVisit, entry.PointsAfter)));
        Assert.Equal([changes[0], null, null], history.Select(entry => entry.Adjustment));
    }

    [Fact]
    public void A_paper_card_replaces_the_points_there_were()
    {
        var points = LoyaltyCard.Points(VisitsOnDays(3), [ChangeOn(10, PointAdjustmentKind.PaperCard, 5)]);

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

        Assert.Equal(expectedPoints, LoyaltyCard.Points([], changes));
    }
}
