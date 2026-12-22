using System.Net;

namespace BarberLoyalty.Site.Services;

// Keeps the contact form from being used to flood the mailbox: a few messages for each address on
// the internet, and a limit for everyone together. Kept in memory only, for as long as it counts.
public sealed class ContactLimiter(TimeProvider clock)
{
    public const int MaxPerAddress = 5;
    public const int MaxTogether = 60;
    public static readonly TimeSpan Period = TimeSpan.FromHours(1);

    private readonly Lock gate = new();
    private readonly List<(DateTimeOffset At, IPAddress? From)> sent = [];

    public bool TryUse(IPAddress? from)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            sent.RemoveAll(message => now - message.At >= Period);
            if (sent.Count >= MaxTogether || sent.Count(message => Equals(message.From, from)) >= MaxPerAddress)
            {
                return false;
            }

            sent.Add((now, from));
            return true;
        }
    }
}
