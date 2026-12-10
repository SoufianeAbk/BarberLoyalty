namespace BarberLoyalty.Tests.Helpers;

// A clock that only moves when a test moves it.
internal sealed class FakeClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan time) => now += time;

    public void MoveTo(DateTimeOffset time) => now = time;
}
