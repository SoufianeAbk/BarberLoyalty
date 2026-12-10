using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.LoyaltyCards;

// The card rules on their own, without a database.
public class LoyaltyCardTests
{
    private static readonly DateTimeOffset Start = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    // What every shop starts with.
    private const int Seven = Shop.DefaultPointsNeeded;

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
        Assert.Equal(expectedPoints, AfterVisits(visits, Seven));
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
        Assert.Equal(expected, AfterVisits(visits, pointsNeeded));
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
    [InlineData(PointAdjustmentKind.Correction, 3, 2, 5)]
    [InlineData(PointAdjustmentKind.Correction, 3, -2, 1)]
    [InlineData(PointAdjustmentKind.PaperCard, 3, 5, 5)]
    [InlineData(PointAdjustmentKind.PaperCard, 6, 0, 0)]
    public void A_correction_adds_or_removes_points_and_a_paper_card_sets_them(
        PointAdjustmentKind kind, int before, int value, int after)
    {
        Assert.Equal(after, LoyaltyCard.AfterAdjustment(before, kind, value));
    }

    [Fact]
    public void A_new_card_has_no_points()
    {
        Assert.Equal(0, LoyaltyCard.Points([], [], Seven));
    }

    // What is on a card after the shop changed how many points it needs: the latest entry left
    // "points" on it, when a card needed "then".
    [Theory]
    // A card that was not full keeps its points.
    [InlineData(4, 7, 10, 4)]
    [InlineData(4, 7, 5, 4)]
    // It is full when the shop now asks for no more than that.
    [InlineData(4, 7, 4, 4)]
    [InlineData(4, 7, 2, 2)]
    // A full card stays full, also when the shop asks for more since: the free visit was earned.
    [InlineData(7, 7, 10, 10)]
    [InlineData(7, 7, 5, 5)]
    // The card that the free visit emptied stays empty.
    [InlineData(0, 7, 1, 0)]
    public void A_shop_that_changes_its_number_takes_nothing_off_a_card(int points, int then, int now, int expected)
    {
        var last = new CardEvent(Start, null, false, points, then);

        Assert.Equal(expected, LoyaltyCard.PointsNow(last, now));
    }

    [Fact]
    public void The_history_shows_every_entry_in_the_order_it_happened_as_it_was_then()
    {
        var paperCard = new PointAdjustment
        {
            CustomerId = "c",
            CreatedAt = Start,
            Kind = PointAdjustmentKind.PaperCard,
            Value = 7,
            PointsAfter = 7,
            PointsNeeded = 7,
        };
        // The shop went from seven points to three after the free visit.
        Visit[] visits = [VisitOn(2, free: false, points: 1, needed: 3), VisitOn(1, free: true, points: 0, needed: 7)];

        var history = LoyaltyCard.History(visits, [paperCard]).ToList();

        Assert.Equal([Start, Start.AddDays(1), Start.AddDays(2)], history.Select(entry => entry.At));
        Assert.Equal(
            [(false, 7, 7), (true, 0, 7), (false, 1, 3)],
            history.Select(entry => (entry.IsFreeVisit, entry.PointsAfter, entry.PointsNeeded)));
        Assert.Equal([paperCard, null, null], history.Select(entry => entry.Adjustment));
        // The latest one says what is on the card.
        Assert.Equal(1, LoyaltyCard.Points(visits, [paperCard], 3));
    }

    private static int AfterVisits(int visits, int pointsNeeded) =>
        Enumerable.Range(0, visits).Aggregate(0, (points, _) => LoyaltyCard.AfterVisit(points, pointsNeeded));

    private static Visit VisitOn(int day, bool free, int points, int needed) => new()
    {
        CustomerId = "c",
        VisitedAt = Start.AddDays(day),
        IsFreeVisit = free,
        PointsAfter = points,
        PointsNeeded = needed,
    };
}
