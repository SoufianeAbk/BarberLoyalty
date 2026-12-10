using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Accounts;

// The one-time codes for signing in.
public class SignInCodeStoreTests
{
    private const string Address = "SOMEONE@EXAMPLE.TEST";

    private readonly FakeClock clock = new(new DateTimeOffset(2026, 6, 15, 8, 0, 0, TimeSpan.Zero));
    private readonly SignInCodeStore codes;

    public SignInCodeStoreTests() => codes = new SignInCodeStore(clock);

    private static string Not(string code) => code == "000000" ? "111111" : "000000";

    [Fact]
    public void A_code_is_6_digits_and_works_once_even_with_spaces()
    {
        var code = codes.Create(Address)!;

        Assert.Matches("^[0-9]{6}$", code);
        Assert.Equal(SignInCodeResult.Accepted, codes.Verify(Address, $" {code[..3]} {code[3..]} "));
        Assert.Equal(SignInCodeResult.Wrong, codes.Verify(Address, code));
    }

    [Fact]
    public void A_code_only_works_for_the_address_it_was_made_for()
    {
        var code = codes.Create(Address)!;

        Assert.Equal(SignInCodeResult.Wrong, codes.Verify("OTHER@EXAMPLE.TEST", code));
    }

    [Theory]
    [InlineData(599, SignInCodeResult.Accepted)]
    [InlineData(600, SignInCodeResult.Expired)]
    public void A_code_expires_after_10_minutes(int secondsLater, SignInCodeResult expected)
    {
        var code = codes.Create(Address)!;
        clock.Advance(TimeSpan.FromSeconds(secondsLater));

        Assert.Equal(expected, codes.Verify(Address, code));
    }

    [Fact]
    public void After_5_wrong_guesses_even_the_right_code_is_refused()
    {
        var code = codes.Create(Address)!;
        for (var guess = 1; guess < SignInCodeStore.MaxAttempts; guess++)
        {
            Assert.Equal(SignInCodeResult.Wrong, codes.Verify(Address, Not(code)));
        }

        Assert.Equal(SignInCodeResult.TooManyAttempts, codes.Verify(Address, Not(code)));
        Assert.Equal(SignInCodeResult.TooManyAttempts, codes.Verify(Address, code));
    }

    [Fact]
    public void A_new_code_replaces_the_previous_one()
    {
        var first = codes.Create(Address)!;
        var second = codes.Create(Address)!;

        // The codes are random, so once in a million they are the same.
        if (first != second)
        {
            Assert.Equal(SignInCodeResult.Wrong, codes.Verify(Address, first));
        }

        Assert.Equal(SignInCodeResult.Accepted, codes.Verify(Address, second));
    }

    [Fact]
    public void The_name_of_a_registration_only_comes_back_with_the_right_code_and_only_once()
    {
        var code = codes.Create(Address, "Anna")!;

        Assert.Equal(SignInCodeResult.Wrong, codes.Verify(Address, Not(code), out var nameForWrongCode));
        Assert.Null(nameForWrongCode);

        Assert.Equal(SignInCodeResult.Accepted, codes.Verify(Address, code, out var name));
        Assert.Equal("Anna", name);

        Assert.Equal(SignInCodeResult.Wrong, codes.Verify(Address, code, out var nameAgain));
        Assert.Null(nameAgain);
    }

    [Fact]
    public void A_code_without_a_name_replaces_the_name_of_an_earlier_one()
    {
        codes.Create(Address, "Anna");
        var code = codes.Create(Address)!;

        Assert.Equal(SignInCodeResult.Accepted, codes.Verify(Address, code, out var name));
        Assert.Null(name);
    }

    [Fact]
    public void An_address_gets_10_codes_per_day()
    {
        for (var code = 1; code <= SignInCodeStore.MaxCodesPerPeriod; code++)
        {
            Assert.NotNull(codes.Create(Address));
        }

        Assert.Null(codes.Create(Address));
        Assert.NotNull(codes.Create("OTHER@EXAMPLE.TEST"));

        clock.Advance(TimeSpan.FromDays(1));
        Assert.NotNull(codes.Create(Address));
    }

    [Fact]
    public void Forgetting_an_address_removes_its_code_its_name_and_its_count()
    {
        var code = codes.Create(Address, "Anna")!;
        var other = codes.Create("OTHER@EXAMPLE.TEST")!;

        codes.Forget(Address);

        // The code no longer works, and no name comes back for it.
        Assert.Equal(SignInCodeResult.Wrong, codes.Verify(Address, code, out var name));
        Assert.Null(name);
        // Other addresses are not touched.
        Assert.Equal(SignInCodeResult.Accepted, codes.Verify("OTHER@EXAMPLE.TEST", other));
    }

    [Fact]
    public void Forgetting_an_address_that_has_no_code_does_nothing()
    {
        codes.Forget(Address);

        Assert.NotNull(codes.Create(Address));
    }

    [Fact]
    public void After_forgetting_an_address_it_starts_with_a_clean_count()
    {
        for (var code = 1; code <= SignInCodeStore.MaxCodesPerPeriod; code++)
        {
            Assert.NotNull(codes.Create(Address));
        }

        Assert.Null(codes.Create(Address));

        codes.Forget(Address);

        Assert.NotNull(codes.Create(Address));
    }
}
