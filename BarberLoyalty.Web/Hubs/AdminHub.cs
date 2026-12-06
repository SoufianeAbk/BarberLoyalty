using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace BarberLoyalty.Web.Hubs;

// The live connection of the admin screen. Messages only go from the server to the screen:
// there is nothing a client can call.
[Authorize(Roles = AdminAccount.Role)]
public sealed class AdminHub : Hub
{
    public const string Path = "/hubs/admin";

    // The message with a RecordedVisit.
    public const string VisitRecorded = "visitRecorded";
}
