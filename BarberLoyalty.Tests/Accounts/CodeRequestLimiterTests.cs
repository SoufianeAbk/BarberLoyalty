using System.Net;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Tests.Accounts;

public class CodeRequestLimiterTests
{
    private static readonly IPAddress Shop = IPAddress.Parse("203.0.113.10");
    private static readonly IPAddress Home = IPAddress.Parse("198.51.100.7");

    private readonly FakeClock clock = new(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void The_limits_are_20_per_ten_minutes_and_60_per_day()
    {
        var limits = new CodeRequestLimits();

        Assert.Equal(20, limits.Per10Minutes);
        Assert.Equal(60, limits.PerDay);
    }

    [Fact]
    public void After_a_burst_a_connection_waits_ten_minutes_and_others_do_not()
    {
        var limiter = Limiter(per10Minutes: 3, perDay: 100);

        for (var request = 1; request <= 3; request++)
        {
            Assert.True(limiter.TryUse(Shop));
        }

        Assert.False(limiter.TryUse(Shop));
        Assert.True(limiter.TryUse(Home));

        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(limiter.TryUse(Shop));
    }

    [Fact]
    public void The_limit_per_day_holds_when_the_requests_are_spread_out()
    {
        var limiter = Limiter(per10Minutes: 100, perDay: 3);

        for (var request = 1; request <= 3; request++)
        {
            Assert.True(limiter.TryUse(Shop));
            clock.Advance(TimeSpan.FromHours(1));
        }

        Assert.False(limiter.TryUse(Shop));

        // A day after the first one, there is room for one again.
        clock.Advance(TimeSpan.FromHours(21));
        Assert.True(limiter.TryUse(Shop));
        Assert.False(limiter.TryUse(Shop));
    }

    [Theory]
    // The same block of IPv6 addresses, such as one home.
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:aaaa:bbbb:cccc:dddd", false)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", true)]
    // The same IPv4 address, written the way a server can see it.
    [InlineData("203.0.113.10", "::ffff:203.0.113.10", false)]
    public void Addresses_of_one_connection_share_a_count(string first, string second, bool secondHasItsOwn)
    {
        var limiter = Limiter(per10Minutes: 1, perDay: 100);

        Assert.True(limiter.TryUse(IPAddress.Parse(first)));

        Assert.Equal(secondHasItsOwn, limiter.TryUse(IPAddress.Parse(second)));
    }

    private CodeRequestLimiter Limiter(int per10Minutes, int perDay) =>
        new(clock, Options.Create(new CodeRequestLimits { Per10Minutes = per10Minutes, PerDay = perDay }));
}
