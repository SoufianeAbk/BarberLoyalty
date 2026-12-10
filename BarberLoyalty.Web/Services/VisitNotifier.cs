using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace BarberLoyalty.Web.Services;

// An accepted visit as the admin screen shows it. ShopId says which shop it was at and TokenId
// which code was scanned. Points is what the card had after it, out of PointsNeeded.
public sealed record RecordedVisit(
    int ShopId,
    int TokenId,
    string CustomerName,
    int Points,
    bool IsFreeVisit,
    int PointsNeeded = Shop.DefaultPointsNeeded);

// Tells the admin screens of the shop about a visit that was just accepted.
public interface IVisitNotifier
{
    Task VisitRecordedAsync(RecordedVisit visit);
}

// Sends it over SignalR, to the screens of that shop only (see AdminHub).
public sealed class SignalRVisitNotifier(IHubContext<AdminHub> hub) : IVisitNotifier
{
    public Task VisitRecordedAsync(RecordedVisit visit) =>
        hub.Clients.Group(AdminHub.GroupOf(visit.ShopId)).SendAsync(AdminHub.VisitRecorded, visit);
}
