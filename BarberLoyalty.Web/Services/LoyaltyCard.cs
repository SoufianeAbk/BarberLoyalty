using BarberLoyalty.Web.Data;

namespace BarberLoyalty.Web.Services;

// The card rules. The points of a card are not stored anywhere: they follow from the
// stored visits and manual changes.
public static class LoyaltyCard
{
    public const int MaxPoints = 7;

    // A visit with a full card is the free one: it adds no point and the card starts again.
    public static bool IsFreeVisit(int pointsBefore) => pointsBefore >= MaxPoints;

    public static int AfterVisit(int pointsBefore) => IsFreeVisit(pointsBefore) ? 0 : pointsBefore + 1;

    public static int AfterAdjustment(int pointsBefore, PointAdjustment adjustment) => adjustment.Kind switch
    {
        PointAdjustmentKind.Correction => Math.Clamp(pointsBefore + adjustment.Value, 0, MaxPoints),
        PointAdjustmentKind.PaperCard => adjustment.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(adjustment), adjustment.Kind, "Unknown kind of change."),
    };

    // The whole history in the order it happened, with the points after each entry.
    public static IEnumerable<CardEvent> History(
        IEnumerable<Visit> visits, IEnumerable<PointAdjustment> adjustments)
    {
        var points = 0;
        var entries = visits
            .Select(visit => (At: visit.VisitedAt, Adjustment: (PointAdjustment?)null))
            .Concat(adjustments.Select(adjustment => (At: adjustment.CreatedAt, Adjustment: (PointAdjustment?)adjustment)))
            .OrderBy(entry => entry.At);

        foreach (var (at, adjustment) in entries)
        {
            var isFreeVisit = adjustment is null && IsFreeVisit(points);
            points = adjustment is null ? AfterVisit(points) : AfterAdjustment(points, adjustment);
            yield return new CardEvent(at, adjustment, isFreeVisit, points);
        }
    }

    // The points on the card now.
    public static int Points(IEnumerable<Visit> visits, IEnumerable<PointAdjustment> adjustments) =>
        History(visits, adjustments).LastOrDefault()?.PointsAfter ?? 0;
}

// One entry in the history of a card: a visit, or a manual change when Adjustment is filled.
public sealed record CardEvent(DateTimeOffset At, PointAdjustment? Adjustment, bool IsFreeVisit, int PointsAfter);
