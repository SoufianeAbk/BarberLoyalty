using System.Net;
using BarberLoyalty.Web;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberLoyalty.Tests.Accounts;

// What matters once the app is on a server: codes go out by email, many people use it, and the
// database is brought up to date on its own.
public class ServerSignInTests
{
    [Fact]
    public async Task Someone_who_registers_is_told_when_the_email_cannot_be_sent()
    {
        await using var server = await StartAsync(new StubSender(Task.FromResult(false)));
        using var visitor = server.App.NewBrowser();
        var form = await visitor.PageAsync("/Account/Register");

        var response = await visitor.PostAsync(
            "/Account/Register", form, ("Name", "Nina"), ("Email", "nina@example.test"));
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("We could not send the email.", page);
        Assert.DoesNotContain("We sent a code to", page);
    }

    [Fact]
    public async Task Signing_in_does_not_wait_for_the_email()
    {
        // An email service that never answers: the next page must come all the same. Waiting
        // would also tell who has an account, because only they get an email.
        var sender = new StubSender(new TaskCompletionSource<bool>().Task);
        await using var server = await StartAsync(sender);
        using var visitor = server.App.NewBrowser();
        var login = await visitor.PageAsync("/Account/Login");

        var response = await visitor.PostAsync("/Account/Login", login, ("Email", RunningApp.AdminEmail));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Enter your code", await response.Content.ReadAsStringAsync());
        Assert.Equal(1, sender.Asked);
    }

    [Fact]
    public async Task One_internet_connection_cannot_ask_for_codes_without_end()
    {
        var app = new RunningApp("Development", "--SignIn:CodeRequests:Per10Minutes=2");
        await app.InitializeAsync();
        try
        {
            using var visitor = app.NewBrowser();
            var form = await visitor.PageAsync("/Account/Register");

            foreach (var email in new[] { "een@example.test", "twee@example.test" })
            {
                var sent = await visitor.PostAsync("/Account/Register", form, ("Name", "Nina"), ("Email", email));
                Assert.Contains("We sent a code to", await sent.Content.ReadAsStringAsync());
            }

            var refused = await visitor.PostAsync(
                "/Account/Register", form, ("Name", "Nina"), ("Email", "drie@example.test"));
            Assert.Contains(
                "Too many codes were asked for from this internet connection.",
                await refused.Content.ReadAsStringAsync());
            Assert.Null(app.CodeSentTo("drie@example.test"));

            // Signing in counts too.
            var login = await visitor.PageAsync("/Account/Login");
            var alsoRefused = await visitor.PostAsync("/Account/Login", login, ("Email", RunningApp.AdminEmail));
            var page = await alsoRefused.Content.ReadAsStringAsync();
            Assert.Contains("Too many codes were asked for from this internet connection.", page);
            Assert.DoesNotContain("Enter your code", page);
            Assert.Null(app.CodeSentTo(RunningApp.AdminEmail));
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Fact]
    public async Task Behind_the_proxy_of_the_server_cookies_are_secure_and_each_customer_has_their_own_limit()
    {
        // ForwardedHeaders_Enabled is what deploy/azure-setup.ps1 sets, as
        // ASPNETCORE_FORWARDEDHEADERS_ENABLED. Without it every customer would look the same.
        var app = new RunningApp(
            "Production", "--ForwardedHeaders_Enabled=true", "--SignIn:CodeRequests:Per10Minutes=1");
        await app.InitializeAsync();
        try
        {
            using var first = app.NewBrowser();
            first.ComesThroughProxy("203.0.113.5:50000");
            var page = await first.GetAsync("/Account/Register");
            Assert.All(
                page.Headers.GetValues("Set-Cookie"),
                cookie => Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase));
            var form = await page.Content.ReadAsStringAsync();

            var sent = await first.PostAsync(
                "/Account/Register", form, ("Name", "Nina"), ("Email", "een@example.test"));
            Assert.Contains("We sent a code to", await sent.Content.ReadAsStringAsync());
            var refused = await first.PostAsync(
                "/Account/Register", form, ("Name", "Nina"), ("Email", "twee@example.test"));
            Assert.Contains("Too many codes were asked for", await refused.Content.ReadAsStringAsync());

            using var second = app.NewBrowser();
            second.ComesThroughProxy("203.0.113.6:50000");
            var otherForm = await second.PageAsync("/Account/Register");
            var other = await second.PostAsync(
                "/Account/Register", otherForm, ("Name", "Omar"), ("Email", "drie@example.test"));
            Assert.Contains("We sent a code to", await other.Content.ReadAsStringAsync());
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_database_is_only_brought_up_to_date_when_the_server_is_told_to(bool told)
    {
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database=BarberLoyaltyTests-{Guid.NewGuid():N};" +
            "Trusted_Connection=True;Connect Timeout=60";

        await using var app = BarberLoyaltyApp.Create(new WebApplicationOptions
        {
            ApplicationName = typeof(BarberLoyaltyApp).Assembly.GetName().Name,
            ContentRootPath = TestPaths.WebProject,
            EnvironmentName = "Production",
            Args =
            [
                $"--ConnectionStrings:DefaultConnection={connectionString}",
                $"--Database:MigrateOnStartup={told}",
                "--Logging:LogLevel:Default=Warning",
            ],
        });
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        try
        {
            Assert.Equal(told, await db.Database.CanConnectAsync());
            if (told)
            {
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            }
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<Server> StartAsync(ISignInCodeSender sender)
    {
        var app = new RunningApp("Production")
        {
            ReplaceServices = services => services.AddSingleton(sender),
        };
        await app.InitializeAsync();
        return new Server(app);
    }

    private sealed class Server(RunningApp app) : IAsyncDisposable
    {
        public RunningApp App => app;

        public async ValueTask DisposeAsync() => await app.DisposeAsync();
    }

    // Answers what it is told to, and counts how often it was asked.
    private sealed class StubSender(Task<bool> answer) : ISignInCodeSender
    {
        private int asked;

        public int Asked => asked;

        public Task<bool> SendAsync(string email, string code)
        {
            Interlocked.Increment(ref asked);
            return answer;
        }
    }
}
