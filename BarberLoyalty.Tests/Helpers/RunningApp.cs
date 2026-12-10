using System.Collections.Concurrent;
using System.Text.Json;
using BarberLoyalty.Web;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Helpers;

// The whole app as Program starts it, on a free port and with its own LocalDB database.
// The sign-in codes are caught instead of sent.
public sealed class RunningApp : IAsyncLifetime
{
    public const string AdminEmail = "admin@example.test";

    private readonly string environment;
    private readonly string[] settings;
    private readonly CapturedCodes codes = new();
    private WebApplication? app;
    private Browser? admin;

    // xUnit uses this one.
    public RunningApp()
        : this("Development")
    {
    }

    // Settings are given as the app reads them from its arguments, for example "--Platform:Name=Knip".
    internal RunningApp(string environment, params string[] settings)
    {
        this.environment = environment;
        this.settings = settings;
    }

    // Services to swap after the ones of the app and the sign-in codes that are caught,
    // for a test that needs something to go wrong.
    internal Action<IServiceCollection>? ReplaceServices { get; init; }

    // Services as a request about this shop gets them. With null, as for a request that is not
    // about a shop.
    public IServiceScope CreateScope(int? shopId = Shop.FirstId)
    {
        var scope = app!.Services.CreateScope();
        if (shopId is { } id)
        {
            scope.ServiceProvider.GetRequiredService<ICurrentShop>().Use(id);
        }

        return scope;
    }

    // Gives the account with this address a card at a shop, as its first scan there would.
    internal async Task JoinAsync(string email, int shopId = Shop.FirstId)
    {
        using var scope = CreateScope(shopId);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = await users.FindByEmailAsync(email)
            ?? throw new InvalidOperationException($"There is no account for {email}.");

        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.ShopCustomers.Add(
            new ShopCustomer { ShopId = shopId, CustomerId = account.Id, JoinedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
    }

    // One more shop, run by whoever signs in with this address.
    internal async Task<int> AddShopAsync(string barberEmail, int pointsNeeded = Shop.DefaultPointsNeeded)
    {
        using var scope = CreateScope(shopId: null);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var shop = new Shop { Name = "Another shop", PointsNeeded = pointsNeeded, CreatedAt = DateTimeOffset.UtcNow };
        db.Shops.Add(shop);
        await db.SaveChangesAsync();
        db.ShopAdmins.Add(new ShopAdmin { ShopId = shop.Id, NormalizedEmail = users.NormalizeEmail(barberEmail) });
        await db.SaveChangesAsync();
        return shop.Id;
    }

    // One more shop, with its barber signed in.
    internal async Task<ShopWithBarber> OpenShopAsync(int pointsNeeded = Shop.DefaultPointsNeeded)
    {
        var email = NewEmail();
        var id = await AddShopAsync(email, pointsNeeded);
        var barber = NewBrowser();
        await barber.SignInAsync(email);
        return new ShopWithBarber(id, email, barber);
    }

    // A new customer with their phone, who has been to this shop once.
    internal async Task<CustomerWithPhone> NewCustomerAsync(int shopId, string name)
    {
        var email = NewEmail();
        var phone = NewBrowser();
        await phone.RegisterAsync(name, email);
        await ScanAsync(shopId, phone);
        return new CustomerWithPhone(await IdOfAsync(email), email, phone);
    }

    // The barber of this shop makes a code and the customer scans it with their phone, saying
    // yes when the app asks whether they want to join. Returns what the scanner was told.
    internal async Task<JsonElement> ScanAsync(int shopId, Browser phone)
    {
        string code;
        using (var scope = CreateScope(shopId))
        {
            code = (await scope.ServiceProvider.GetRequiredService<VisitService>().CreateTokenAsync()).Code;
        }

        var scanner = await phone.PageAsync("/Scan");
        var answer = await RedeemAsync(("code", code));
        if (answer.GetProperty("status").GetString() == "JoinNeeded")
        {
            answer = await RedeemAsync(("code", code), ("join", "true"));
        }

        Assert.Equal("Accepted", answer.GetProperty("status").GetString());
        return answer;

        async Task<JsonElement> RedeemAsync(params (string, string)[] fields)
        {
            var response = await phone.PostAsync("/Scan/Redeem", scanner, fields);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return document.RootElement.Clone();
        }
    }

    internal async Task<string> IdOfAsync(string email)
    {
        using var scope = CreateScope(shopId: null);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return (await users.FindByEmailAsync(email))!.Id;
    }

    // An address nobody has used yet.
    internal static string NewEmail() => $"{Guid.NewGuid():N}@example.test";

    // A new visitor with no cookies.
    internal Browser NewBrowser() => new(app!.Urls.First(), codes);

    // The browser of the signed-in admin, shared by the tests: an address gets only a few codes.
    internal async Task<Browser> AdminAsync()
    {
        if (admin is null)
        {
            admin = NewBrowser();
            await admin.SignInAsync(AdminEmail);
        }

        return admin;
    }

    internal string? CodeSentTo(string email) => codes.For(email);

    // The emails about appointments, the invitations for barbers and the emails about barbershops
    // that ask to join, which are caught like the sign-in codes.
    internal RecordingMailer Mail { get; } = new();

    internal RecordingInvitations Invitations { get; } = new();

    internal RecordingShopMails ShopMails { get; } = new();

    // Where the app listens.
    internal string Address => app!.Urls.First();

    public async Task InitializeAsync()
    {
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database=BarberLoyaltyTests-{Guid.NewGuid():N};" +
            "Trusted_Connection=True;Connect Timeout=60";

        // The settings given here win over the files and secrets of the developer.
        app = BarberLoyaltyApp.Create(
            new WebApplicationOptions
            {
                ApplicationName = typeof(BarberLoyaltyApp).Assembly.GetName().Name,
                ContentRootPath = TestPaths.WebProject,
                EnvironmentName = environment,
                Args =
                [
                    $"--ConnectionStrings:DefaultConnection={connectionString}",
                    $"--Admin:Email={AdminEmail}",
                    "--urls=http://127.0.0.1:0",
                    "--Logging:LogLevel:Default=Warning",
                    // Many tests ask for codes from this one computer.
                    "--SignIn:CodeRequests:Per10Minutes=1000",
                    "--SignIn:CodeRequests:PerDay=1000",
                    .. settings,
                ],
            },
            services =>
            {
                services.AddSingleton<ISignInCodeSender>(codes);
                services.AddSingleton<IAppointmentMailer>(Mail);
                services.AddSingleton<IInvitationMailer>(Invitations);
                services.AddSingleton<IShopRequestMailer>(ShopMails);
                ReplaceServices?.Invoke(services);
            });

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
        }

        await app.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (app is null)
        {
            return;
        }

        admin?.Dispose();
        await app.StopAsync();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureDeletedAsync();
        }

        await app.DisposeAsync();
    }
}

// A shop with its barber signed in.
internal sealed record ShopWithBarber(int Id, string Email, Browser Barber) : IDisposable
{
    public void Dispose() => Barber.Dispose();
}

// A customer with their phone.
internal sealed record CustomerWithPhone(string Id, string Email, Browser Phone) : IDisposable
{
    public void Dispose() => Phone.Dispose();
}

// Keeps the last code for each address, like a mailbox.
internal sealed class CapturedCodes : ISignInCodeSender
{
    private readonly ConcurrentDictionary<string, string> codes = new(StringComparer.OrdinalIgnoreCase);

    public Task<bool> SendAsync(string email, string code)
    {
        codes[email] = code;
        return Task.FromResult(true);
    }

    public string? For(string email) => codes.GetValueOrDefault(email);
}
