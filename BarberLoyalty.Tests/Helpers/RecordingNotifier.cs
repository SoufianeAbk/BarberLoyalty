using System.Collections.Concurrent;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Helpers;

// Keeps what the admin screen would be told. It can also fail, like a broken connection.
internal sealed class RecordingNotifier : IVisitNotifier
{
    private readonly ConcurrentQueue<RecordedVisit> visits = new();

    public bool Fails { get; set; }

    public IReadOnlyList<RecordedVisit> Visits => visits.ToList();

    public Task VisitRecordedAsync(RecordedVisit visit)
    {
        if (Fails)
        {
            throw new InvalidOperationException("The admin screen cannot be reached.");
        }

        visits.Enqueue(visit);
        return Task.CompletedTask;
    }
}
