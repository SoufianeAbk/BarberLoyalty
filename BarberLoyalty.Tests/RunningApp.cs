using System.Collections.Concurrent;
using BarberLoyalty.Web;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests;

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

    // Settings are given as the app reads them from its arguments, for example "--Shop:Name=Knip".
    internal RunningApp(string environment, params string[] settings)
    {
        this.environment = environment;
        this.settings = settings;
    }

    // Services to swap after the ones of the app and the sign-in codes that are caught,
    // for a test that needs something to go wrong.
    internal Action<IServiceCollection>? ReplaceServices { get; init; }

    public IServiceScope CreateScope() => app!.Services.CreateScope();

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

    // The emails about appointments, which are caught like the sign-in codes.
    internal RecordingMailer Mail { get; } = new();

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
