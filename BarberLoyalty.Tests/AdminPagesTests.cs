using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests;

// The app over HTTP, as a browser uses it.
public class AdminPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    [Theory]
    [InlineData("/Admin/Visits")]
    [InlineData("/Admin/Visits/Show/1")]
    [InlineData("/Admin/Visits/Status/1")]
    [InlineData("/Admin/Customers")]
    public async Task A_visitor_is_sent_to_sign_in(string page)
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync(page);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task A_visitor_cannot_open_the_live_connection()
    {
        using var visitor = app.NewBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await NegotiateAsync(visitor)).StatusCode);
    }

    [Fact]
    public async Task A_customer_stays_signed_in_but_cannot_open_the_admin_pages()
    {
        var (_, email) = await AddCustomerAsync("Klant");
        using var customer = app.NewBrowser();

        var signIn = await customer.SignInAsync(email);

        var cookie = signIn.Headers.GetValues("Set-Cookie")
            .Single(header => header.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
        Assert.Contains("expires=", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("httponly", cookie);
        var admin = await customer.GetAsync("/Admin/Customers");
        Assert.Equal("/Account/AccessDenied", admin.Headers.Location!.AbsolutePath);
        Assert.Equal(HttpStatusCode.Forbidden, (await NegotiateAsync(customer)).StatusCode);
    }

    [Fact]
    public async Task An_unknown_address_gets_the_same_page_but_no_code()
    {
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        var response = await visitor.PostAsync("/Account/Login", login, ("Email", "nobody@example.test"));
        var codePage = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Enter your code", codePage);
        Assert.Null(app.CodeSentTo("nobody@example.test"));

        var answer = await visitor.PostAsync(
            "/Account/Code", codePage, ("Email", "nobody@example.test"), ("Code", "123456"));
        Assert.Contains("not right or no longer works", await answer.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_post_without_the_antiforgery_token_is_refused()
    {
        var admin = await app.AdminAsync();

        var visit = await admin.PostWithoutTokenAsync("/Admin/Visits/New");
        var login = await admin.PostWithoutTokenAsync("/Account/Login", ("Email", RunningApp.AdminEmail));
        var logout = await admin.PostWithoutTokenAsync("/Account/Logout");
        var register = await admin.PostWithoutTokenAsync("/Account/Register", ("Name", "X"), ("Email", "x@example.test"));

        Assert.Equal(HttpStatusCode.BadRequest, visit.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, register.StatusCode);
    }

    [Fact]
    public async Task The_admin_makes_a_code_and_sees_the_visit_arrive_live()
    {
        using var customer = app.NewBrowser();
        await customer.RegisterAsync("Lieve Test", $"{Guid.NewGuid():N}@example.test");
        var admin = await app.AdminAsync();

        var start = await admin.PageAsync("/Admin/Visits");
        var created = await admin.PostAsync("/Admin/Visits/New", start);
        var screenPath = created.Headers.Location!.ToString();
        var tokenId = screenPath.Split('/')[^1];

        var response = await admin.GetAsync(screenPath);
        var screen = await response.Content.ReadAsStringAsync();
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("<svg", screen);
        Assert.Matches("class=\"backup-code\">[A-Z2-9]{3} [A-Z2-9]{3}<", screen);

        var live = await LiveConnection.OpenAsync(admin);

        // The customer's phone sends in the text of the QR code.
        var scan = await customer.PostAsync(
            "/Scan/Redeem", await customer.PageAsync("/Scan"), ("code", await CodeOfAsync(tokenId)));
        Assert.Contains("\"status\":\"Accepted\"", await scan.Content.ReadAsStringAsync());

        var message = await live.ReceiveAsync("visitRecorded");
        Assert.Contains($"\"tokenId\":{tokenId}", message);
        Assert.Contains("\"customerName\":\"Lieve Test\"", message);
        Assert.Contains("\"points\":1", message);
        Assert.Contains("\"isFreeVisit\":false", message);

        var status = await admin.PageAsync($"/Admin/Visits/Status/{tokenId}");
        Assert.Contains("\"secondsLeft\":0", status);
        Assert.Contains("\"customerName\":\"Lieve Test\"", status);

        // After reloading the page the result is still there.
        Assert.Contains("Lieve Test</p>", await admin.PageAsync(screenPath));
    }

    [Fact]
    public async Task The_admin_changes_points_and_deletes_a_customer()
    {
        var (id, _) = await AddCustomerAsync("Weg Te Halen");
        await VisitAsync(id);
        var admin = await app.AdminAsync();
        var details = await admin.PageAsync($"/Admin/Customers/Details/{id}");

        await admin.PostAsync($"/Admin/Customers/Correct/{id}", details, ("change", "1"));
        Assert.Equal(2, await PointsAsync(id));

        await admin.PostAsync($"/Admin/Customers/PaperCard/{id}", details, ("points", "7"));
        Assert.Equal(7, await PointsAsync(id));

        // A full card cannot take one more point.
        await admin.PostAsync($"/Admin/Customers/Correct/{id}", details, ("change", "1"));
        var full = await admin.PageAsync($"/Admin/Customers/Details/{id}");
        Assert.Contains("Nothing changed: a card holds 0 to 7 points.", full);
        Assert.Contains("The next visit is free", full);
        Assert.Contains("Paper card: set to 7", full);

        var tooMuch = await admin.PostAsync($"/Admin/Customers/Correct/{id}", details, ("change", "5"));
        var tooHigh = await admin.PostAsync($"/Admin/Customers/PaperCard/{id}", details, ("points", "8"));
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooHigh.StatusCode);
        Assert.Equal(7, await PointsAsync(id));

        var confirm = await admin.PageAsync($"/Admin/Customers/Delete/{id}");
        Assert.Contains("It cannot be undone.", confirm);
        var deleted = await admin.PostAsync($"/Admin/Customers/Delete/{id}", confirm);
        Assert.Equal("/Admin/Customers", deleted.Headers.Location!.ToString());

        // The account is gone, with everything that was stored about it.
        using var scope = app.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Users.AnyAsync(user => user.Id == id));
        Assert.False(await db.Visits.AnyAsync(visit => visit.CustomerId == id));
        Assert.False(await db.PointAdjustments.AnyAsync(adjustment => adjustment.CustomerId == id));
    }

    [Fact]
    public async Task The_customer_list_can_be_searched_and_the_admin_is_not_a_customer()
    {
        var (_, email) = await AddCustomerAsync("Zoek Mij");
        var admin = await app.AdminAsync();
        string adminId;
        using (var scope = app.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            adminId = (await users.FindByEmailAsync(RunningApp.AdminEmail))!.Id;
        }

        Assert.DoesNotContain(RunningApp.AdminEmail, await admin.PageAsync("/Admin/Customers"));
        Assert.Contains(email, await admin.PageAsync("/Admin/Customers?search=ZOEK"));
        Assert.Contains("No customer matches this search.", await admin.PageAsync("/Admin/Customers?search=bestaatniet"));

        // The admin's own account has no customer page and cannot be deleted there.
        var list = await admin.PageAsync("/Admin/Customers");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/Admin/Customers/Details/{adminId}")).StatusCode);
        var delete = await admin.PostAsync($"/Admin/Customers/Delete/{adminId}", list);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [Fact]
    public async Task In_development_test_customers_can_be_added_once()
    {
        var admin = await app.AdminAsync();
        var list = await admin.PageAsync("/Admin/Customers");

        var added = await admin.PostAsync("/Admin/DevTools/AddTestCustomers", list, ("returnUrl", "/Admin/Customers"));
        await admin.PostAsync("/Admin/DevTools/AddTestCustomers", list);

        Assert.Equal("/Admin/Customers", added.Headers.Location!.ToString());
        var found = await admin.PageAsync("/Admin/Customers?search=chloe%40example.test");
        Assert.Single(Regex.Matches(found, "href=\"/Admin/Customers/Details/"));
        Assert.Contains("7/7", found);
    }

    [Fact]
    public async Task The_test_tools_do_not_exist_outside_development()
    {
        var production = new RunningApp("Production");
        await production.InitializeAsync();
        try
        {
            var admin = await production.AdminAsync();
            var list = await admin.PageAsync("/Admin/Customers");
            Assert.DoesNotContain("Add test customers", list);

            var added = await admin.PostAsync("/Admin/DevTools/AddTestCustomers", list);

            Assert.Equal(HttpStatusCode.NotFound, added.StatusCode);
        }
        finally
        {
            await production.DisposeAsync();
        }
    }

    private static Task<HttpResponseMessage> NegotiateAsync(Browser browser) =>
        browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/hubs/admin/negotiate?negotiateVersion=1"));

    private async Task<(string Id, string Email)> AddCustomerAsync(string name)
    {
        using var scope = app.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"{Guid.NewGuid():N}@example.test";
        var customer = new ApplicationUser { Name = name, UserName = email, Email = email, EmailConfirmed = true };

        Assert.True((await users.CreateAsync(customer)).Succeeded);
        return (customer.Id, email);
    }

    // The text in the QR code of a code on the admin screen, which the screen only shows as a picture.
    private async Task<string> CodeOfAsync(string tokenId)
    {
        using var scope = app.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.VisitTokens.Where(token => token.Id == int.Parse(tokenId)).Select(token => token.Code).SingleAsync();
    }

    private async Task VisitAsync(string customer)
    {
        using var scope = app.CreateScope();
        var visits = scope.ServiceProvider.GetRequiredService<VisitService>();
        var token = await visits.CreateTokenAsync();

        Assert.Equal(VisitStatus.Accepted, (await visits.RedeemQrCodeAsync(customer, token.Code)).Status);
    }

    private async Task<int> PointsAsync(string customer)
    {
        using var scope = app.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CardService>().GetPointsAsync(customer);
    }

    // The admin screen's live connection, spoken over plain requests (SignalR long polling).
    private sealed class LiveConnection(Browser browser, string path)
    {
        // Each message of the protocol ends with this character.
        private const string End = "\u001e";

        public static async Task<LiveConnection> OpenAsync(Browser browser)
        {
            var negotiate = await NegotiateAsync(browser);
            using var answer = JsonDocument.Parse(await negotiate.Content.ReadAsStringAsync());
            var token = answer.RootElement.GetProperty("connectionToken").GetString()!;
            var connection = new LiveConnection(browser, "/hubs/admin?id=" + Uri.EscapeDataString(token));

            // The first request only starts the connection. Then the handshake.
            await browser.PageAsync(connection.Path);
            await browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, connection.Path)
            {
                Content = new StringContent("{\"protocol\":\"json\",\"version\":1}" + End),
            });
            await connection.ReceiveAsync("{}" + End);
            return connection;
        }

        private string Path => path;

        // Reads until a message containing the text has arrived.
        public async Task<string> ReceiveAsync(string text)
        {
            var received = new StringBuilder();
            for (var request = 0; request < 5 && !received.ToString().Contains(text); request++)
            {
                received.Append(await browser.PageAsync(path));
            }

            Assert.Contains(text, received.ToString());
            return received.ToString();
        }
    }
}
