using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BarberLoyalty.Web.Services;

public enum SignInCodeResult
{
    Accepted,
    Wrong,
    Expired,
    TooManyAttempts,
}

// The one-time codes for signing in. They are kept in memory: the app runs as a single
// instance, and after a restart people just ask for a new code.
public sealed class SignInCodeStore(TimeProvider clock)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    // Wrong guesses allowed for one code.
    public const int MaxAttempts = 5;

    // Codes one address can ask for per period. Together with MaxAttempts this keeps guessing
    // slow, and nobody can flood a mailbox.
    public const int MaxCodesPerPeriod = 10;

    public static readonly TimeSpan Period = TimeSpan.FromDays(1);

    private sealed class Entry
    {
        public string? Code { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }

        public int FailedAttempts { get; set; }

        public Queue<DateTimeOffset> Created { get; } = new();
    }

    private readonly Dictionary<string, Entry> entries = [];
    private readonly Lock gate = new();

    // A new code for this address, which replaces the previous one.
    // Null when too many were asked for; the previous code then stays as it was.
    public string? Create(string address)
    {
        var now = clock.GetUtcNow();

        lock (gate)
        {
            RemoveOld(now);

            if (!entries.TryGetValue(address, out var entry))
            {
                entries[address] = entry = new Entry();
            }

            if (entry.Created.Count >= MaxCodesPerPeriod)
            {
                return null;
            }

            entry.Created.Enqueue(now);
            entry.Code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            entry.ExpiresAt = now + CodeLifetime;
            entry.FailedAttempts = 0;
            return entry.Code;
        }
    }

    // Checks a typed code. The right code works once.
    public SignInCodeResult Verify(string address, string typed)
    {
        var now = clock.GetUtcNow();
        var cleaned = Encoding.UTF8.GetBytes(typed.Replace(" ", ""));

        lock (gate)
        {
            if (!entries.TryGetValue(address, out var entry) || entry.Code is null)
            {
                return SignInCodeResult.Wrong;
            }

            if (now >= entry.ExpiresAt)
            {
                return SignInCodeResult.Expired;
            }

            if (entry.FailedAttempts >= MaxAttempts)
            {
                return SignInCodeResult.TooManyAttempts;
            }

            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(entry.Code), cleaned))
            {
                entry.FailedAttempts++;
                return entry.FailedAttempts >= MaxAttempts
                    ? SignInCodeResult.TooManyAttempts
                    : SignInCodeResult.Wrong;
            }

            entry.Code = null;
            return SignInCodeResult.Accepted;
        }
    }

    // Forgets addresses without a recent code, so that the list does not keep growing.
    private void RemoveOld(DateTimeOffset now)
    {
        foreach (var (address, entry) in entries)
        {
            while (entry.Created.TryPeek(out var oldest) && now - oldest >= Period)
            {
                entry.Created.Dequeue();
            }

            if (entry.Created.Count == 0)
            {
                entries.Remove(address);
            }
        }
    }
}
