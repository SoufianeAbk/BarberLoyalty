using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace BarberLoyalty.Web.Hubs;

// The live connections that are open on this server. A connection is only checked when it is
// made, so when someone stops running a shop, theirs have to be closed.
public sealed class AdminScreens
{
    private readonly ConcurrentDictionary<string, HubCallerContext> open = new();

    public void Opened(HubCallerContext connection) => open[connection.ConnectionId] = connection;

    public void Closed(string connectionId) => open.TryRemove(connectionId, out _);

    // Closes every screen of an account, on whichever device it is.
    public void CloseAllOf(string userId)
    {
        foreach (var connection in open.Values.Where(connection => connection.UserIdentifier == userId))
        {
            connection.Abort();
        }
    }
}
