using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.LoyaltyCards;

// What a customer sees and does in the app: the card and the scanner, over HTTP.
public class CustomerPagesTests(RunningApp app) : IClassFixture<RunningApp>
{
    // ---- The start page and the card

    [Fact]
    public async Task A_visitor_sees_the_welcome_page_with_the_two_ways_in()
    {
        using var visitor = app.NewBrowser();

        var response = await visitor.GetAsync("/");
        var page = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("Your loyalty card", page);
        Assert.Contains("href=\"/Account/Register\"", page);
        Assert.Contains("href=\"/Account/Login\"", page);
        Assert.DoesNotContain("Hi,", page);
    }

    [Fact]
    public async Task A_customer_sees_their_card_with_the_points_from_the_stored_records()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Nina Peeters");

        var empty = await customer.PageAsync("/Shops/1");
        Assert.Contains("Hi, Nina Peeters", empty);
        Assert.Contains("0/7", empty);
        Assert.Contains("7 more visits, then your next haircut is free.", empty);
        Assert.Contains("No visits or changes yet.", empty);
        Assert.Contains("href=\"/Scan\"", empty);

        await SetPointsAsync(id, 3);
        var started = await customer.PageAsync("/Shops/1");
        Assert.Contains("3/7", started);
        Assert.Contains("4 more visits", started);
        Assert.Equal(3, Regex.Matches(started, "class=\"stamp is-filled\"").Count);
        Assert.Contains("Paper card: set to 3", started);

        await SetPointsAsync(id, 6);
        Assert.Contains("1 more visit, then your next haircut is free.", await customer.PageAsync("/Shops/1"));

        await SetPointsAsync(id, 7);
        var full = await customer.PageAsync("/Shops/1");
        // HTML writes the plus sign as &#x2B;, so compare the text as a person reads it.
        Assert.Contains("The next visit is free: haircut + gift.", WebUtility.HtmlDecode(full));
        Assert.Contains("class=\"stamp stamp-free is-filled\"", full);
    }

    [Fact]
    public async Task The_card_lists_visits_and_manual_changes_newest_first()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Lijst Test");
        await VisitAsync(id);
        await CorrectAsync(id, 1);

        var page = WebUtility.HtmlDecode(await customer.PageAsync("/Shops/1"));

        Assert.Matches(@"Manual change: \+1[\s\S]+?2/7[\s\S]+?Visit[\s\S]+?1/7", page);
    }

    [Fact]
    public async Task The_owner_goes_from_the_start_page_to_the_counter_screen()
    {
        var admin = await app.AdminAsync();

        var response = await admin.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        // "/Admin" is the counter screen: Visits is the default controller of the admin area.
        Assert.Equal("/Admin", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task A_customer_whose_account_was_deleted_is_signed_out_on_the_start_page()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Wordt Verwijderd");
        await DeleteAsync(id);

        var response = await customer.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("Your loyalty card", await customer.PageAsync("/"));
    }

    // ---- The scanner page

    [Fact]
    public async Task The_scanner_page_is_for_signed_in_customers_and_comes_from_this_app()
    {
        using var visitor = app.NewBrowser();
        var toSignIn = await visitor.GetAsync("/Scan");
        Assert.Equal(HttpStatusCode.Redirect, toSignIn.StatusCode);
        Assert.Equal("/Account/Login", toSignIn.Headers.Location!.AbsolutePath);
        Assert.Contains("ReturnUrl=%2FScan", toSignIn.Headers.Location.Query);

        // A barber can open it too, to scan at someone else's shop.
        var admin = await app.AdminAsync();
        Assert.Contains("href=\"/Admin\">My shop</a>", await admin.PageAsync("/Scan"));

        using var customer = app.NewBrowser();
        await RegisterAsync(customer, "Scanner");
        var response = await customer.GetAsync("/Scan");
        var page = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("id=\"scan-button\"", page);
        // The camera is not needed: the backup code is always there.
        Assert.Contains("id=\"backup-form\"", page);
        // The scanner and its WebAssembly file come from this app, not from a CDN.
        Assert.Contains("data-wasm-url=\"/lib/zxing-wasm/zxing_reader.wasm\"", page);
        Assert.Contains("/lib/barcode-detector/ponyfill.js", page);
        Assert.DoesNotMatch("(src|href)=\"https?://", page);
    }

    // ---- Sending in a code

    [Fact]
    public async Task A_scan_records_the_visit_for_the_signed_in_customer_and_is_never_cached()
    {
        using var customer = app.NewBrowser();
        using var other = app.NewBrowser();
        var id = await RegisterAsync(customer, "Scan Test");
        var otherId = await RegisterAsync(other, "Een Ander");
        var token = await NewTokenAsync();
        var page = await customer.PageAsync("/Scan");

        // The request names no customer: one that is made up anyway is ignored.
        var response = await customer.PostAsync("/Scan/Redeem", page, ("code", token.Code), ("customerId", otherId));
        var answer = await JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal("Accepted", Status(answer));
        Assert.Equal("Visit recorded", Message(answer));
        Assert.Equal(1, answer.GetProperty("points").GetInt32());
        Assert.Equal(7, answer.GetProperty("maxPoints").GetInt32());
        Assert.False(answer.GetProperty("isFreeVisit").GetBoolean());
        Assert.Equal(1, await PointsAsync(id));
        Assert.Equal(0, await PointsAsync(otherId));
        Assert.Contains("1/7", await customer.PageAsync("/Shops/1"));
    }

    [Fact]
    public async Task A_code_works_once_and_a_customer_visits_once_a_day()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Eén Per Dag");
        var page = await customer.PageAsync("/Scan");
        var first = await NewTokenAsync();
        var second = await NewTokenAsync();

        Assert.Equal("Accepted", Status(await ScanAsync(customer, page, first.Code)));
        Assert.Equal("AlreadyUsed", Status(await ScanAsync(customer, page, first.Code)));

        var sameDay = await ScanAsync(customer, page, second.Code);
        Assert.Equal("AlreadyVisitedToday", Status(sameDay));
        Assert.Equal("You already have a visit today. Come back another day.", Message(sameDay));
        Assert.Equal(1, await PointsAsync(id));

        // The refused scan did not use the code up: someone else can still have it.
        using var other = app.NewBrowser();
        await RegisterAsync(other, "Iemand Anders");
        Assert.Equal("Accepted", Status(await ScanAsync(other, await other.PageAsync("/Scan"), second.Code)));
    }

    [Fact]
    public async Task Two_customers_scanning_the_same_code_at_the_same_time_leave_one_winner()
    {
        var token = await NewTokenAsync();
        using var first = app.NewBrowser();
        using var second = app.NewBrowser();
        await RegisterAsync(first, "Eerste");
        await RegisterAsync(second, "Tweede");
        var firstPage = await first.PageAsync("/Scan");
        var secondPage = await second.PageAsync("/Scan");

        var answers = await Task.WhenAll(
            ScanAsync(first, firstPage, token.Code), ScanAsync(second, secondPage, token.Code));

        Assert.Equal(["Accepted", "AlreadyUsed"], answers.Select(Status).Order().ToArray());
    }

    [Fact]
    public async Task An_expired_unknown_or_empty_code_is_refused_with_a_message()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Foute Code");
        var page = await customer.PageAsync("/Scan");
        var old = await NewTokenAsync();
        await ExpireAsync(old.Id);

        var expired = await ScanAsync(customer, page, old.Code);
        Assert.Equal("Expired", Status(expired));
        Assert.Equal("This code has expired. Ask the barber for a new one.", Message(expired));

        var unknown = await ScanAsync(customer, page, "NOTACODE");
        Assert.Equal("UnknownCode", Status(unknown));
        Assert.Equal("This code is not valid. Check it, or ask for a new one.", Message(unknown));

        Assert.Equal("UnknownCode", Status(await ScanAsync(customer, page, "   ")));
        Assert.Equal("UnknownCode", Status(await ScanAsync(customer, page, new string('A', 5000))));
        Assert.Equal(0, await PointsAsync(id));
    }

    [Fact]
    public async Task The_backup_code_works_typed_in_lowercase_with_a_space()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Reservecode");
        var token = await NewTokenAsync();
        var typed = $"{token.BackupCode[..3]} {token.BackupCode[3..]}".ToLowerInvariant();

        var answer = await ScanAsync(customer, await customer.PageAsync("/Scan"), typed, "/Scan/RedeemBackup");

        Assert.Equal("Accepted", Status(answer));
        Assert.Equal(1, await PointsAsync(id));
    }

    [Fact]
    public async Task The_backup_code_can_be_tried_5_times_and_then_nothing_works_for_a_while()
    {
        using var customer = app.NewBrowser();
        await RegisterAsync(customer, "Gokker");
        var page = await customer.PageAsync("/Scan");
        var token = await NewTokenAsync();

        for (var attempt = 1; attempt <= BackupCodeAttemptLimiter.MaxAttempts; attempt++)
        {
            var wrong = await ScanAsync(customer, page, "AAAAAA", "/Scan/RedeemBackup");
            Assert.Equal("UnknownCode", Status(wrong));
        }

        // Even the right code is refused now.
        var response = await customer.PostAsync("/Scan/RedeemBackup", page, ("code", token.BackupCode));
        var answer = await JsonAsync(response);

        Assert.Equal((HttpStatusCode)429, response.StatusCode);
        Assert.Equal("TooManyAttempts", Status(answer));
        Assert.Contains("Too many attempts", Message(answer));
    }

    [Fact]
    public async Task The_visit_after_a_full_card_is_free_and_the_card_starts_again()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Gratis Knipbeurt");
        await SetPointsAsync(id, 7);
        var token = await NewTokenAsync();

        var answer = await ScanAsync(customer, await customer.PageAsync("/Scan"), token.Code);

        Assert.Equal("Accepted", Status(answer));
        Assert.True(answer.GetProperty("isFreeVisit").GetBoolean());
        Assert.Equal(0, answer.GetProperty("points").GetInt32());
        var card = await customer.PageAsync("/Shops/1");
        Assert.Contains("0/7", card);
        Assert.Contains("Free visit", card);
    }

    [Fact]
    public async Task Only_a_signed_in_customer_can_send_in_a_code()
    {
        var token = await NewTokenAsync();

        // A visitor gets a plain 401 that the scanner can read, not a redirect to a page.
        using var visitor = app.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");
        var qr = await visitor.PostAsync("/Scan/Redeem", login, ("code", token.Code));
        var backup = await visitor.PostAsync("/Scan/RedeemBackup", login, ("code", token.BackupCode));
        Assert.Equal(HttpStatusCode.Unauthorized, qr.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, backup.StatusCode);

        // The owner has no card at their own shop.
        var admin = await app.AdminAsync();
        var screen = await admin.PageAsync("/Admin/Visits");
        var own = await admin.PostAsync("/Scan/Redeem", screen, ("code", token.Code), ("join", "true"));
        Assert.Equal("OwnShop", Status(await JsonAsync(own)));

        // Nothing is accepted without the antiforgery token either.
        using var customer = app.NewBrowser();
        await RegisterAsync(customer, "Met Token");
        var withoutToken = await customer.PostWithoutTokenAsync("/Scan/Redeem", ("code", token.Code));
        Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);

        // None of these used the code up.
        Assert.Equal("Accepted", Status(await ScanAsync(customer, await customer.PageAsync("/Scan"), token.Code)));
    }

    [Fact]
    public async Task A_customer_whose_account_was_deleted_cannot_send_in_a_code()
    {
        using var customer = app.NewBrowser();
        var id = await RegisterAsync(customer, "Straks Weg");
        var page = await customer.PageAsync("/Scan");
        var token = await NewTokenAsync();
        await DeleteAsync(id);

        var response = await customer.PostAsync("/Scan/Redeem", page, ("code", token.Code));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        // The code is still unused.
        using var other = app.NewBrowser();
        await RegisterAsync(other, "Nieuwe Klant");
        Assert.Equal("Accepted", Status(await ScanAsync(other, await other.PageAsync("/Scan"), token.Code)));
    }

    // ---- Helpers

    private static string Status(JsonElement answer) => answer.GetProperty("status").GetString()!;

    private static string Message(JsonElement answer) => answer.GetProperty("message").GetString()!;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    // What the scanner does: posts the text of a code and reads the answer.
    private static async Task<JsonElement> ScanAsync(
        Browser customer, string page, string code, string path = "/Scan/Redeem") =>
        await JsonAsync(await customer.PostAsync(path, page, ("code", code)));

    // Registers with an address of their own, gives the new account a card at the shop and
    // returns its id.
    private async Task<string> RegisterAsync(Browser browser, string name)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        await browser.RegisterAsync(name, email);
        await app.JoinAsync(email);

        using var scope = app.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return (await users.FindByEmailAsync(email))!.Id;
    }

    private async Task<VisitToken> NewTokenAsync()
    {
        using var scope = app.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<VisitService>().CreateTokenAsync();
    }

    private async Task ExpireAsync(int tokenId)
    {
        using var scope = app.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.VisitTokens.Where(token => token.Id == tokenId)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
    }

    private async Task VisitAsync(string customer)
    {
        var token = await NewTokenAsync();
        using var scope = app.CreateScope();
        var visits = scope.ServiceProvider.GetRequiredService<VisitService>();
        Assert.Equal(VisitStatus.Accepted, (await visits.RedeemQrCodeAsync(customer, token.Code)).Status);
    }

    private async Task SetPointsAsync(string customer, int points)
    {
        using var scope = app.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CardService>().SetFromPaperCardAsync(customer, points);
    }

    private async Task CorrectAsync(string customer, int change)
    {
        using var scope = app.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<CardService>().TryCorrectAsync(customer, change));
    }

    private async Task<int> PointsAsync(string customer)
    {
        using var scope = app.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CardService>().GetPointsAsync(customer);
    }

    private async Task DeleteAsync(string customer)
    {
        using var scope = app.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<CustomerService>().DeleteAsync(customer));
    }
}
