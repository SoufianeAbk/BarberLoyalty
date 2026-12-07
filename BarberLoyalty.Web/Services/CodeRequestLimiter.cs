using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// How many sign-in codes one internet connection may ask for. The Wi-Fi of the shop is one
// connection for everyone in it, so these are not tight.
public sealed class CodeRequestLimits
{
    public int Per10Minutes { get; set; } = 20;

    public int PerDay { get; set; } = 60;
}

// Every code is an email, and the email service has a limit per day. This stops one connection
// from using all of it up, or from sending mail to one address after another. The counts are
// kept in memory, like the codes themselves, and forgotten after a day.
public sealed class CodeRequestLimiter(TimeProvider clock, IOptions<CodeRequestLimits> limits)
{
    private static readonly TimeSpan ShortPeriod = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    private readonly Dictionary<string, Queue<DateTimeOffset>> requests = [];
    private readonly Lock gate = new();

    // Counts one request. Returns false when this connection has none left.
    public bool TryUse(IPAddress? address)
    {
        var now = clock.GetUtcNow();
        var key = KeyOf(address);

        lock (gate)
        {
            RemoveOld(now);

            if (!requests.TryGetValue(key, out var recent))
            {
                requests[key] = recent = new Queue<DateTimeOffset>();
            }

            if (recent.Count >= limits.Value.PerDay
                || recent.Count(time => now - time < ShortPeriod) >= limits.Value.Per10Minutes)
            {
                return false;
            }

            recent.Enqueue(now);
            return true;
        }
    }

    // A home or a shop with IPv6 has a whole block of addresses, which all start the same.
    private static string KeyOf(IPAddress? address)
    {
        if (address is null)
        {
            return "";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes(), 0, 8)
            : address.ToString();
    }

    private void RemoveOld(DateTimeOffset now)
    {
        foreach (var (key, recent) in requests)
        {
            while (recent.TryPeek(out var oldest) && now - oldest >= Day)
            {
                recent.Dequeue();
            }

            if (recent.Count == 0)
            {
                requests.Remove(key);
            }
        }
    }
}
