using BarberLoyalty.Web.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace BarberLoyalty.Web.Services;

// An accepted visit as the admin screen shows it. TokenId says which code was scanned.
public sealed record RecordedVisit(int TokenId, string CustomerName, int Points, bool IsFreeVisit);

// Tells the admin screen about a visit that was just accepted.
public interface IVisitNotifier
{
    Task VisitRecordedAsync(RecordedVisit visit);
}

// Sends it over SignalR. Only the admin can connect to the hub, so every client is the admin.
public sealed class SignalRVisitNotifier(IHubContext<AdminHub> hub) : IVisitNotifier
{
    public Task VisitRecordedAsync(RecordedVisit visit) =>
        hub.Clients.All.SendAsync(AdminHub.VisitRecorded, visit);
}
