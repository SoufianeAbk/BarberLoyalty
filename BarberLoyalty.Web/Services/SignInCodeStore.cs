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

        // The name of someone who is registering. It is kept with the code and only handed
        // over when the code is right; nothing about them is stored before that.
        public string? Name { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }

        public int FailedAttempts { get; set; }

        public Queue<DateTimeOffset> Created { get; } = new();
    }

    private readonly Dictionary<string, Entry> entries = [];
    private readonly Lock gate = new();

    // A new code for this address, which replaces the previous one. With a name, the address
    // is registering: its account is made when the code turns out to be right.
    // Null when too many were asked for; the previous code then stays as it was.
    public string? Create(string address, string? name = null)
    {
        var now = clock.GetUtcNow();

        lock (gate)
        {
            if (Count(address, now) is not { } entry)
            {
                return null;
            }

            entry.Code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            entry.Name = name;
            entry.ExpiresAt = now + CodeLifetime;
            entry.FailedAttempts = 0;
            return entry.Code;
        }
    }

    // Counts a request for an address that gets no code, so that its codes run out like those of
    // an address with an account. Otherwise registering would tell the two apart: only one with
    // an account would have had too many. A code that is still waiting stays.
    public void CountRequest(string address)
    {
        var now = clock.GetUtcNow();

        lock (gate)
        {
            Count(address, now);
        }
    }

    // Forgets everything about an address: its code, the name that came with it and how many
    // codes it asked for. This is for when the account of that address is deleted, so that
    // nothing about the person stays behind. Whoever asks for codes again starts from scratch.
    public void Forget(string address)
    {
        lock (gate)
        {
            entries.Remove(address);
        }
    }

    // Checks a typed code. The right code works once.
    public SignInCodeResult Verify(string address, string typed) => Verify(address, typed, out _);

    // The name that came with the code is only given for the right code.
    public SignInCodeResult Verify(string address, string typed, out string? name)
    {
        name = null;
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
                entry.Name = null;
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
            name = entry.Name;
            entry.Name = null;
            return SignInCodeResult.Accepted;
        }
    }

    // One more request for this address. Null when it has had all it gets. Only called with
    // the gate closed.
    private Entry? Count(string address, DateTimeOffset now)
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
        return entry;
    }

    // Forgets addresses without a recent code, so that the list does not keep growing,
    // and the names of registrations whose code has run out.
    private void RemoveOld(DateTimeOffset now)
    {
        foreach (var (address, entry) in entries)
        {
            if (now >= entry.ExpiresAt)
            {
                entry.Name = null;
            }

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
