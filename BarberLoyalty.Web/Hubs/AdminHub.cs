using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace BarberLoyalty.Web.Hubs;

// The live connection of the admin screen. Messages only go from the server to the screen:
// there is nothing a client can call. Each shop's screens are a group of their own, so a message
// about one shop never reaches another.
[Authorize(Policy = Policies.ShopAdmin)]
public sealed class AdminHub(ShopAccess shops, AdminScreens screens) : Hub
{
    public const string Path = "/hubs/admin";

    // The message with a RecordedVisit.
    public const string VisitRecorded = "visitRecorded";

    // The group of the screens of one shop.
    public static string GroupOf(int shopId) => $"shop-{shopId}";

    public override async Task OnConnectedAsync()
    {
        // Noted before the question below: when the barber is removed at this very moment, either
        // the answer is already no, or the removal finds this connection and closes it.
        screens.Opened(Context);
        try
        {
            // A connection has services of its own, so the shop is looked up again here.
            if (await shops.UseShopOfAdminAsync(Context.User!) is not { } shopId)
            {
                Context.Abort();
                return;
            }

            await Groups.AddToGroupAsync(Context.ConnectionId, GroupOf(shopId));
            await base.OnConnectedAsync();
        }
        catch
        {
            // A connection that fails here is not told to OnDisconnectedAsync.
            screens.Closed(Context.ConnectionId);
            throw;
        }
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        screens.Closed(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
