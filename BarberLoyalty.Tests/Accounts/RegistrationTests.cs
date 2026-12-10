using System.Net;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Accounts;

// Registering as a customer, over HTTP.
public class RegistrationTests(RunningApp app) : IClassFixture<RunningApp>
{
    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    [Fact]
    public async Task The_account_is_made_when_the_code_is_right_and_not_before()
    {
        var email = NewEmail();
        using var visitor = app.NewBrowser();

        var form = await visitor.PageAsync("/Account/Register");
        var response = await visitor.PostAsync(
            "/Account/Register", form, ("Name", "  Nina   Peeters "), ("Email", email));
        var codePage = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"We sent a code to {email}.", codePage);
        Assert.NotNull(app.CodeSentTo(email));
        // "Send a new code" registers again, so it has to know the name.
        Assert.Contains("action=\"/Account/Register\"", codePage);
        Assert.Contains("name=\"Name\" value=\"Nina Peeters\"", codePage);
        Assert.Null(await FindAsync(email));

        // The name that comes back with the code is not used: the one from the registration is.
        var answer = await visitor.PostAsync(
            "/Account/Code", codePage, ("Email", email), ("Name", "Somebody else"), ("Code", app.CodeSentTo(email)!));

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("/", answer.Headers.Location!.ToString());
        // The cookie lasts: it has an end date, so it survives closing the app.
        Assert.Contains(answer.Headers.GetValues("Set-Cookie"), header =>
            header.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal)
            && header.Contains("expires=", StringComparison.Ordinal));
        var customer = await FindAsync(email);
        Assert.Equal("Nina Peeters", customer!.Name);
        Assert.True(customer.EmailConfirmed);
    }

    [Theory]
    [InlineData("", null, "Enter your name.")]
    [InlineData("   ", null, "Enter your name.")]
    [InlineData("Nina", "not-an-email", "Enter a valid email address.")]
    [InlineData("Nina", "", "Enter a valid email address.")]
    public async Task A_name_and_an_email_address_are_needed(string name, string? email, string message)
    {
        email ??= NewEmail();
        using var visitor = app.NewBrowser();
        var form = await visitor.PageAsync("/Account/Register");

        var response = await visitor.PostAsync("/Account/Register", form, ("Name", name), ("Email", email));
        var page = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(message, page);
        Assert.Contains("Create an account", page);
        Assert.Null(app.CodeSentTo(email));
        Assert.Null(await FindAsync(email));
    }

    [Fact]
    public async Task A_name_has_at_most_100_characters()
    {
        var email = NewEmail();
        using var visitor = app.NewBrowser();
        var form = await visitor.PageAsync("/Account/Register");

        var tooLong = await visitor.PostAsync("/Account/Register", form, ("Name", new string('a', 101)), ("Email", email));
        Assert.Contains("at most 100 characters", await tooLong.Content.ReadAsStringAsync());
        Assert.Null(app.CodeSentTo(email));

        var longest = await visitor.PostAsync("/Account/Register", form, ("Name", new string('a', 100)), ("Email", email));
        Assert.Contains("We sent a code to", await longest.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_address_with_an_account_gets_the_same_answer_and_keeps_its_name()
    {
        var email = NewEmail();
        using var first = app.NewBrowser();
        await first.RegisterAsync("Oude Naam", email);

        using var second = app.NewBrowser();
        var form = await second.PageAsync("/Account/Register");
        var response = await second.PostAsync("/Account/Register", form, ("Name", "Nieuwe Naam"), ("Email", email));
        var codePage = await response.Content.ReadAsStringAsync();

        // Nobody can tell from the answer that this address was known.
        Assert.Contains($"We sent a code to {email}.", codePage);
        var answer = await second.PostAsync("/Account/Code", codePage, ("Email", email), ("Code", app.CodeSentTo(email)!));
        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("Oude Naam", (await FindAsync(email))!.Name);
    }

    [Fact]
    public async Task Wrong_codes_make_no_account_and_after_5_even_the_right_code_is_refused()
    {
        var email = NewEmail();
        using var visitor = app.NewBrowser();
        var form = await visitor.PageAsync("/Account/Register");
        var codePage = await (await visitor.PostAsync("/Account/Register", form, ("Name", "Nina"), ("Email", email)))
            .Content.ReadAsStringAsync();
        var code = app.CodeSentTo(email)!;
        var wrong = code == "000000" ? "111111" : "000000";

        for (var guess = 1; guess <= SignInCodeStore.MaxAttempts; guess++)
        {
            var answer = await visitor.PostAsync("/Account/Code", codePage, ("Email", email), ("Name", "Nina"), ("Code", wrong));
            Assert.Contains("not right or no longer works", await answer.Content.ReadAsStringAsync());
        }

        var late = await visitor.PostAsync("/Account/Code", codePage, ("Email", email), ("Name", "Nina"), ("Code", code));
        Assert.Contains("not right or no longer works", await late.Content.ReadAsStringAsync());
        Assert.Null(await FindAsync(email));
    }

    [Fact]
    public async Task An_address_gets_10_codes_per_day_and_is_told_when_there_are_no_more()
    {
        var email = NewEmail();
        using var visitor = app.NewBrowser();
        var form = await visitor.PageAsync("/Account/Register");

        for (var request = 1; request <= SignInCodeStore.MaxCodesPerPeriod; request++)
        {
            var answer = await visitor.PostAsync("/Account/Register", form, ("Name", "Nina"), ("Email", email));
            Assert.Contains("We sent a code to", await answer.Content.ReadAsStringAsync());
        }

        var refused = await visitor.PostAsync("/Account/Register", form, ("Name", "Nina"), ("Email", email));
        var page = await refused.Content.ReadAsStringAsync();
        Assert.Contains("Too many codes were asked for this address today.", page);
        Assert.DoesNotContain("We sent a code to", page);
    }

    [Fact]
    public async Task Asking_to_sign_in_over_and_over_does_not_show_who_has_an_account()
    {
        var known = NewEmail();
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Klant", known);
        var unknown = NewEmail();
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        foreach (var email in new[] { known, unknown })
        {
            for (var request = 1; request <= SignInCodeStore.MaxCodesPerPeriod; request++)
            {
                await visitor.PostAsync("/Account/Login", login, ("Email", email));
            }

            // Both have had their codes for today, whether or not an email went out.
            var answer = await visitor.PostAsync("/Account/Register", login, ("Name", "Nina"), ("Email", email));
            Assert.Contains(
                "Too many codes were asked for this address today.", await answer.Content.ReadAsStringAsync());
        }

        Assert.Null(app.CodeSentTo(unknown));
    }

    // Someone who is registering and presses "Sign in" in between keeps the code they got.
    [Fact]
    public async Task Asking_to_sign_in_before_the_account_exists_leaves_the_code_of_the_registration()
    {
        var email = NewEmail();
        using var visitor = app.NewBrowser();
        var form = await visitor.PageAsync("/Account/Register");
        var codePage = await (await visitor.PostAsync("/Account/Register", form, ("Name", "Nina"), ("Email", email)))
            .Content.ReadAsStringAsync();
        var code = app.CodeSentTo(email)!;

        await visitor.PostAsync("/Account/Login", form, ("Email", email));
        var answer = await visitor.PostAsync("/Account/Code", codePage, ("Email", email), ("Code", code));

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("Nina", (await FindAsync(email))!.Name);
    }

    [Fact]
    public async Task Someone_who_is_signed_in_is_sent_home_from_the_registration_page()
    {
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Klant", NewEmail());

        var response = await customer.GetAsync("/Account/Register");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task The_sign_in_page_points_new_people_to_registering()
    {
        using var visitor = app.NewBrowser();

        // First to the choice between a customer and a barbershop, and from there to registering.
        Assert.Contains("href=\"/Account/Choose\"", await visitor.PageAsync("/Account/Login"));
        Assert.Contains("href=\"/Account/Register\"", await visitor.PageAsync("/Account/Choose"));
        Assert.Contains("href=\"/Account/Login\"", await visitor.PageAsync("/Account/Register"));
    }

    private async Task<ApplicationUser?> FindAsync(string email)
    {
        using var scope = app.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email);
    }
}
