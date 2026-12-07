using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web;

// Database, accounts and card rules. The tests register them the same way as the app,
// so that they run against the same database model.
public static class ServiceRegistration
{
    public static IServiceCollection AddBarberLoyalty(this IServiceCollection services, string connectionString)
    {
        // Azure SQL can be asleep or busy for a moment: try again instead of failing.
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));

        // Accounts without passwords: people sign in with a code sent by email.
        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                // Part of the database model: the existing migrations were made with this length.
                options.Stores.MaxLengthForKeys = 128;
                options.User.RequireUniqueEmail = true;
                // The user name is the email address, which may hold characters outside the default list.
                options.User.AllowedUserNameCharacters = "";
            })
            .AddSignInManager()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddClaimsPrincipalFactory<AdminClaimsPrincipalFactory>();

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/AccessDenied";
            // Stay signed in: the cookie lasts half a year and is renewed while the app is used.
            options.ExpireTimeSpan = TimeSpan.FromDays(180);
            options.SlidingExpiration = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AdminAccount>();
        services.AddSingleton<SignInCodeStore>();
        services.AddScoped<SignInService>();
        services.AddSingleton<CodeRequestLimiter>();
        services.AddSingleton<BackupCodeAttemptLimiter>();
        services.AddScoped<CardService>();
        services.AddScoped<VisitService>();
        services.AddScoped<CustomerService>();

        // The live result on the admin screen.
        services.AddSignalR();
        services.AddSingleton<IVisitNotifier, SignalRVisitNotifier>();

        return services;
    }

    // The code appears in the console on a developer's computer, and nowhere else. A server
    // sends it by email with Brevo, once its settings are there.
    public static IServiceCollection AddSignInCodeSender(
        this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        if (environment.IsDevelopment())
        {
            return services.AddSingleton<ISignInCodeSender, ConsoleSignInCodeSender>();
        }

        var brevo = configuration.GetSection("Brevo");
        if (string.IsNullOrWhiteSpace(brevo["ApiKey"]) || string.IsNullOrWhiteSpace(brevo["SenderEmail"]))
        {
            return services.AddSingleton<ISignInCodeSender, MissingSignInCodeSender>();
        }

        services.Configure<BrevoOptions>(brevo);
        services.AddHttpClient<ISignInCodeSender, BrevoSignInCodeSender>(http =>
        {
            http.BaseAddress = BrevoSignInCodeSender.Address;
            http.Timeout = TimeSpan.FromSeconds(15);
        });
        return services;
    }
}
