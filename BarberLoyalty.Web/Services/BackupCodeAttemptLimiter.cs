namespace BarberLoyalty.Web.Services;

// A backup code is short, so each customer gets only a few attempts per period.
// The attempts are counted in memory: the app runs as a single instance.
public sealed class BackupCodeAttemptLimiter(TimeProvider clock)
{
    public const int MaxAttempts = 5;

    public static readonly TimeSpan Period = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, Queue<DateTimeOffset>> attempts = [];
    private readonly Lock gate = new();

    // Counts one attempt. Returns false when the customer has none left.
    public bool TryUseAttempt(string customerId)
    {
        var now = clock.GetUtcNow();

        lock (gate)
        {
            if (!attempts.TryGetValue(customerId, out var recent))
            {
                attempts[customerId] = recent = new Queue<DateTimeOffset>();
            }

            while (recent.TryPeek(out var oldest) && now - oldest >= Period)
            {
                recent.Dequeue();
            }

            if (recent.Count >= MaxAttempts)
            {
                return false;
            }

            recent.Enqueue(now);
            return true;
        }
    }
}
