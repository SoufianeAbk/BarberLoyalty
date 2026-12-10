using System.Net;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Accounts;

// A customer deleting their own account in the app: what they are asked, what goes, and
// what cannot go wrong.
public class AccountDeletionTests(RunningApp app) : IClassFixture<RunningApp>
{
    // ---- The way to it

    [Fact]
    public async Task The_card_page_shows_which_account_is_signed_in_and_offers_to_delete_it()
    {
        using var customer = app.NewBrowser();
        var email = NewEmail();
        await customer.RegisterAsync("Mijn Account", email);

        var empty = await customer.PageAsync("/Cards");
        await app.JoinAsync(email);
        var card = await customer.PageAsync("/Shops/1");

        // With a card or without one yet.
        Assert.All([empty, card], page =>
        {
            Assert.Contains("Your account", page);
            Assert.Contains($"Signed in as {email}", page);
            Assert.Contains("href=\"/Account/Delete\"", page);
            Assert.Contains("Delete my account", page);
        });
    }

    [Fact]
    public async Task The_confirmation_page_says_what_goes_and_is_never_cached()
    {
        using var customer = app.NewBrowser();
        var email = NewEmail();
        await customer.RegisterAsync("Bevestig Eerst", email);

        var response = await customer.GetAsync("/Account/Delete");
        var page = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("Delete your account?", page);
        Assert.Contains(email, page);
        Assert.Contains("This removes your name, your email address, all your visits, points and appointments for good. It cannot be undone.", page);
        // The button posts to this page, and the way out goes back to the card.
        Assert.Contains("action=\"/Account/Delete\"", page);
        Assert.Contains("Delete my account for good", page);
        Assert.Contains("Cancel", page);
        // Looking at the page deletes nothing.
        Assert.NotNull(await FindAsync(email));
    }

    // ---- Deleting

    [Fact]
    public async Task Deleting_the_account_removes_the_person_their_visits_and_their_manual_changes()
    {
        using var customer = app.NewBrowser();
        var email = NewEmail();
        await customer.RegisterAsync("Alles Weg", email);
        var id = (await FindAsync(email))!.Id;
        await app.JoinAsync(email);
        await VisitAsync(id);
        await CorrectAsync(id, 2);
        await SetPointsAsync(id, 5);
        await AddAppointmentAsync(id);
        var confirm = await customer.PageAsync("/Account/Delete");

        var answer = await customer.PostAsync("/Account/Delete", confirm);

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("/Account/Deleted", answer.Headers.Location!.ToString());
        using var scope = app.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Users.AnyAsync(user => user.Id == id));
        Assert.False(await db.Users.AnyAsync(user => user.Email == email));
        Assert.False(await db.Visits.AnyAsync(visit => visit.CustomerId == id));
        Assert.False(await db.PointAdjustments.AnyAsync(adjustment => adjustment.CustomerId == id));
        Assert.False(await db.Appointments.AnyAsync(appointment => appointment.CustomerId == id));
        Assert.False(await db.ShopCustomers.AnyAsync(member => member.CustomerId == id));
    }

    [Fact]
    public async Task After_deleting_the_customer_is_signed_out_and_sees_a_page_that_says_so()
    {
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Tot Ziens", NewEmail());
        var confirm = await customer.PageAsync("/Account/Delete");

        await customer.PostAsync("/Account/Delete", confirm);

        var deleted = await customer.GetAsync("/Account/Deleted");
        var page = await deleted.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.True(deleted.Headers.CacheControl!.NoStore);
        Assert.Contains("Your account was deleted", page);
        Assert.Contains("Your name, email address, visits, points and appointments were removed.", page);
        // The sign-in cookie is gone: the start page is the welcome page again.
        var start = await customer.PageAsync("/");
        Assert.Contains("Your loyalty card", start);
        Assert.DoesNotContain("Hi, Tot Ziens", start);
        Assert.Equal(HttpStatusCode.Redirect, (await customer.GetAsync("/Account/Delete")).StatusCode);
    }

    [Fact]
    public async Task The_same_address_can_register_again_and_starts_with_an_empty_card()
    {
        using var customer = app.NewBrowser();
        var email = NewEmail();
        await customer.RegisterAsync("Eerste Keer", email);
        await app.JoinAsync(email);
        var firstId = (await FindAsync(email))!.Id;
        await SetPointsAsync(firstId, 6);
        await customer.PostAsync("/Account/Delete", await customer.PageAsync("/Account/Delete"));

        await customer.RegisterAsync("Tweede Keer", email);

        var card = await customer.PageAsync("/Cards");
        Assert.NotEqual(firstId, (await FindAsync(email))!.Id);
        Assert.Contains("Hi, Tweede Keer", card);
        // A new account has no card anywhere yet, and nothing of the old one.
        Assert.Contains("No card yet", card);
        Assert.DoesNotContain("6/7", card);
    }

    [Fact]
    public async Task Other_customers_are_not_touched()
    {
        using var leaving = app.NewBrowser();
        using var staying = app.NewBrowser();
        await leaving.RegisterAsync("Vertrekt", NewEmail());
        var stayingEmail = NewEmail();
        await staying.RegisterAsync("Blijft", stayingEmail);
        await app.JoinAsync(stayingEmail);
        var stayingId = (await FindAsync(stayingEmail))!.Id;
        await SetPointsAsync(stayingId, 4);

        // The request names another account. It is ignored: only the signed-in one is deleted.
        var confirm = await leaving.PageAsync("/Account/Delete");
        await leaving.PostAsync("/Account/Delete", confirm, ("id", stayingId), ("customerId", stayingId));

        Assert.NotNull(await FindAsync(stayingEmail));
        Assert.Contains("4/7", await staying.PageAsync("/Shops/1"));
    }

    [Fact]
    public async Task A_sign_in_code_that_was_waiting_for_the_address_goes_with_the_account()
    {
        using var leaving = app.NewBrowser();
        using var staying = app.NewBrowser();
        using var otherPhone = app.NewBrowser();
        var leavingEmail = NewEmail();
        var stayingEmail = NewEmail();
        await leaving.RegisterAsync("Vertrekt Met Code", leavingEmail);
        await staying.RegisterAsync("Blijft Met Code", stayingEmail);
        // On another phone, someone asks for a sign-in code for each address.
        var login = await otherPhone.PageAsync("/Account/Login");
        await otherPhone.PostAsync("/Account/Login", login, ("Email", leavingEmail));
        await otherPhone.PostAsync("/Account/Login", login, ("Email", stayingEmail));
        var leavingCode = app.CodeSentTo(leavingEmail)!;
        var stayingCode = app.CodeSentTo(stayingEmail)!;

        await leaving.PostAsync("/Account/Delete", await leaving.PageAsync("/Account/Delete"));

        using var scope = app.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var store = scope.ServiceProvider.GetRequiredService<SignInCodeStore>();
        Assert.Equal(SignInCodeResult.Wrong, store.Verify(users.NormalizeEmail(leavingEmail), leavingCode));
        // The code of the customer who stays is still good, so the store did accept right codes.
        Assert.Equal(SignInCodeResult.Accepted, store.Verify(users.NormalizeEmail(stayingEmail), stayingCode));
    }

    // ---- What cannot go wrong

    [Fact]
    public async Task Nothing_is_deleted_without_the_antiforgery_token()
    {
        using var customer = app.NewBrowser();
        var email = NewEmail();
        await customer.RegisterAsync("Met Token", email);

        var response = await customer.PostWithoutTokenAsync("/Account/Delete");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(await FindAsync(email));
        Assert.Contains("Hi, Met Token", await customer.PageAsync("/Cards"));
    }

    [Fact]
    public async Task A_visitor_is_sent_to_sign_in_and_nothing_is_deleted()
    {
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        var page = await visitor.GetAsync("/Account/Delete");
        var post = await visitor.PostAsync("/Account/Delete", login);

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/Account/Login", page.Headers.Location!.AbsolutePath);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/Account/Login", post.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task The_deleted_page_is_open_to_everyone_but_a_signed_in_customer_is_sent_to_their_card()
    {
        using var visitor = app.NewBrowser();
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Nog Hier", NewEmail());

        var forVisitor = await visitor.GetAsync("/Account/Deleted");
        var forCustomer = await customer.GetAsync("/Account/Deleted");

        Assert.Equal(HttpStatusCode.OK, forVisitor.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, forCustomer.StatusCode);
        Assert.Equal("/", forCustomer.Headers.Location!.ToString());
    }

    [Fact]
    public async Task The_owner_cannot_delete_their_account_this_way()
    {
        var admin = await app.AdminAsync();
        var screen = await admin.PageAsync("/Admin/Customers");

        var page = await admin.GetAsync("/Account/Delete");
        var post = await admin.PostAsync("/Account/Delete", screen);

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/", page.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/", post.Headers.Location!.ToString());
        // The owner is still there and still signed in.
        Assert.NotNull(await FindAsync(RunningApp.AdminEmail));
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/Admin/Customers")).StatusCode);
    }

    [Fact]
    public async Task An_account_that_is_already_gone_ends_up_signed_out_without_an_error()
    {
        using var customer = app.NewBrowser();
        var email = NewEmail();
        await customer.RegisterAsync("Al Weg", email);
        var confirm = await customer.PageAsync("/Account/Delete");
        // Deleted on another phone, while this one still shows the confirmation.
        await DeleteAsync((await FindAsync(email))!.Id);

        // The page of someone whose account is gone sends them to the start page, which signs them out.
        var page = await customer.GetAsync("/Account/Delete");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/", page.Headers.Location!.ToString());

        // And a confirmation that was already open gives the same answer as a normal deletion.
        var post = await customer.PostAsync("/Account/Delete", confirm);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/Account/Deleted", post.Headers.Location!.ToString());
        Assert.Contains("Your loyalty card", await customer.PageAsync("/"));
    }

    // ---- Helpers

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    private async Task<ApplicationUser?> FindAsync(string email)
    {
        using var scope = app.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email);
    }

    private async Task VisitAsync(string customer)
    {
        using var scope = app.CreateScope();
        var visits = scope.ServiceProvider.GetRequiredService<VisitService>();
        var token = await visits.CreateTokenAsync();

        Assert.Equal(VisitStatus.Accepted, (await visits.RedeemQrCodeAsync(customer, token.Code)).Status);
    }

    private async Task CorrectAsync(string customer, int change)
    {
        using var scope = app.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<CardService>().TryCorrectAsync(customer, change));
    }

    private async Task SetPointsAsync(string customer, int points)
    {
        using var scope = app.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CardService>().SetFromPaperCardAsync(customer, points);
    }

    private async Task AddAppointmentAsync(string customer)
    {
        using var scope = app.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Appointments.Add(new Appointment
        {
            ShopId = Shop.FirstId,
            CustomerId = customer,
            Day = ShopCalendar.DayOf(DateTimeOffset.UtcNow).AddDays(3),
            StartsAt = new TimeOnly(9, 0),
            EndsAt = new TimeOnly(9, 30),
            // A private visit: the address must go with the account too.
            HomeAddress = "Kerkstraat 1, 9000 Gent",
        });
        await db.SaveChangesAsync();
    }

    private async Task DeleteAsync(string customer)
    {
        using var scope = app.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<CustomerService>().DeleteAsync(customer));
    }
}
