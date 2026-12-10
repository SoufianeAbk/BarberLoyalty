using System.Net;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Accounts;

// Addresses that look like someone else's. The database takes some different addresses for the
// same one, so the app must not accept them: the sign-in code would go to whoever has the
// lookalike, and open the real account.
public class LookalikeAddressTests(RunningApp app) : IClassFixture<RunningApp>
{
    private const string Complaint = "Enter a valid email address.";

    // Each pair is a domain and a lookalike of it that the database takes for the same:
    // with a letter it skips (ș), with ß for ss, and with a wide e.
    [Theory]
    [InlineData("klasse.example.test", "klașsse.example.test")]
    [InlineData("klasse.example.test", "klaße.example.test")]
    [InlineData("klasse.example.test", "klassｅ.example.test")]
    public async Task A_lookalike_of_the_address_of_a_customer_gets_no_code(string domain, string fake)
    {
        var mailbox = Guid.NewGuid().ToString("N");
        var email = $"{mailbox}@{domain}";
        var lookalike = $"{mailbox}@{fake}";
        using var phone = app.NewBrowser();
        await phone.RegisterAsync("Echte Klant", email);

        // This is why: asked for the lookalike, the database answers with the account.
        Assert.Equal(email, (await FindAsync(lookalike))?.Email);

        using var stranger = app.NewBrowser();
        var login = await stranger.PageAsync("/Account/Login");
        var signIn = await stranger.PostAsync("/Account/Login", login, ("Email", lookalike));
        Assert.Contains(Complaint, await signIn.Content.ReadAsStringAsync());

        var form = await stranger.PageAsync("/Account/Register");
        var register = await stranger.PostAsync("/Account/Register", form, ("Name", "Iemand"), ("Email", lookalike));
        Assert.Contains(Complaint, await register.Content.ReadAsStringAsync());

        Assert.Null(app.CodeSentTo(lookalike));
    }

    [Fact]
    public async Task A_lookalike_of_the_platform_admin_gets_nowhere()
    {
        await app.AdminAsync();
        var lookalike = RunningApp.AdminEmail.Replace("@example", "@exașmple");
        using var stranger = app.NewBrowser();
        var login = await stranger.PageAsync("/Account/Login");

        await stranger.PostAsync("/Account/Login", login, ("Email", lookalike));

        Assert.Null(app.CodeSentTo(lookalike));
    }

    [Fact]
    public async Task A_lookalike_of_an_invited_barber_cannot_take_their_shop()
    {
        // The barber has not signed in yet, so there is no account with their address.
        var barber = RunningApp.NewEmail();
        await app.AddShopAsync(barber);
        var lookalike = barber.Replace("@example", "@exașmple");
        using var stranger = app.NewBrowser();
        var form = await stranger.PageAsync("/Account/Register");

        await stranger.PostAsync("/Account/Register", form, ("Name", "Iemand"), ("Email", lookalike));

        Assert.Null(app.CodeSentTo(lookalike));
    }

    // The pages refuse such an address, and so does what is behind them: even with a code for
    // the lookalike, it signs nobody in.
    [Fact]
    public async Task Not_even_a_right_code_signs_a_lookalike_in()
    {
        var email = RunningApp.NewEmail();
        using var phone = app.NewBrowser();
        await phone.RegisterAsync("Echte Klant", email);
        var lookalike = email.Replace("@example", "@exașmple");
        string code;
        using (var scope = app.CreateScope(shopId: null))
        {
            await scope.ServiceProvider.GetRequiredService<SignInService>().RequestCodeAsync(lookalike);
            Assert.Null(app.CodeSentTo(lookalike));

            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            code = scope.ServiceProvider.GetRequiredService<SignInCodeStore>()
                .Create(users.NormalizeEmail(lookalike))!;
        }

        using var stranger = app.NewBrowser();
        var login = await stranger.PageAsync("/Account/Login");
        var answer = await stranger.PostAsync("/Account/Code", login, ("Email", lookalike), ("Code", code));

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await stranger.GetAsync("/Cards")).StatusCode);
    }

    [Fact]
    public async Task Nobody_can_be_invited_to_run_a_shop_with_such_an_address()
    {
        var admin = await app.AdminAsync();
        const string email = "barber@exașmple.test";

        var created = await admin.PostAsync(
            "/Platform/Shops/Create",
            await admin.PageAsync("/Platform/Shops"),
            ("New.Name", "Knip"),
            ("New.BarberEmail", email));
        Assert.Contains(Complaint, await created.Content.ReadAsStringAsync());

        var details = $"/Platform/Shops/Details/{Shop.FirstId}";
        await admin.PostAsync(
            $"/Platform/Shops/Invite/{Shop.FirstId}", await admin.PageAsync(details), ("email", email));
        Assert.Contains(Complaint, await admin.PageAsync(details));

        Assert.DoesNotContain(app.Invitations.Sent, sent => sent.Email == email);
    }

    private async Task<ApplicationUser?> FindAsync(string email)
    {
        using var scope = app.CreateScope(shopId: null);
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email);
    }
}

public class EmailAddressesTests
{
    [Theory]
    [InlineData("jan@example.be")]
    [InlineData("Jan.Peeters+kapper@mail.example.be")]
    [InlineData("o'brien_{x}!#$%&*-/=?^`|~@example.be")]
    [InlineData("jan@xn--caf-dma.example.be")]
    public void An_ordinary_address_is_fine(string email) => Assert.True(EmailAddresses.IsValid(email));

    [Theory]
    [InlineData("")]
    [InlineData("jan")]
    [InlineData("jan@")]
    [InlineData("@example.be")]
    [InlineData("jan@example@be")]
    [InlineData("jan peeters@example.be")]
    [InlineData("jan@example.be\r\n")]
    [InlineData("jan\0@example.be")]
    [InlineData("jérôme@example.be")]
    [InlineData("jan@café.example.be")]
    [InlineData("jan@exa​mple.be")]
    public void Anything_else_is_not(string email) => Assert.False(EmailAddresses.IsValid(email));

    [Fact]
    public void An_address_has_at_most_256_characters()
    {
        var longest = new string('a', EmailAddresses.MaxLength - "@example.be".Length) + "@example.be";

        Assert.True(EmailAddresses.IsValid(longest));
        Assert.False(EmailAddresses.IsValid("a" + longest));
    }
}
