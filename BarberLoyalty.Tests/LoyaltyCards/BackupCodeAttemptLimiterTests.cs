using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.LoyaltyCards;

public class BackupCodeAttemptLimiterTests
{
    private readonly FakeClock clock = new(new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero));

    private static bool[] Use(BackupCodeAttemptLimiter limiter, string customer, int times) =>
        Enumerable.Range(0, times).Select(_ => limiter.TryUseAttempt(customer)).ToArray();

    [Fact]
    public void A_customer_gets_five_attempts()
    {
        var limiter = new BackupCodeAttemptLimiter(clock);

        Assert.Equal([true, true, true, true, true, false], Use(limiter, "a", 6));
        Assert.True(limiter.TryUseAttempt("b")); // each customer has their own
    }

    [Fact]
    public void An_attempt_comes_back_after_ten_minutes()
    {
        var limiter = new BackupCodeAttemptLimiter(clock);
        limiter.TryUseAttempt("a");
        clock.Advance(TimeSpan.FromMinutes(5));
        Use(limiter, "a", 4);

        clock.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));
        Assert.False(limiter.TryUseAttempt("a"));

        // Only the first attempt is ten minutes old now.
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal([true, false], Use(limiter, "a", 2));
    }
}
