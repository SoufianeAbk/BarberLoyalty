using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Hubs;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Authorization;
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

        // Which shop a request is about. The database only shows the data of that shop.
        services.AddScoped<ICurrentShop, CurrentShop>();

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
            .AddEntityFrameworkStores<ApplicationDbContext>();

        // Who may do what: the platform admin, the admin of a shop, and everyone else.
        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.PlatformAdmin, policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new PlatformAdminRequirement()))
            .AddPolicy(Policies.ShopAdmin, policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new ShopAdminRequirement()));
        services.AddScoped<IAuthorizationHandler, PlatformAdminHandler>();
        services.AddScoped<IAuthorizationHandler, ShopAdminHandler>();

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
        services.AddSingleton<PlatformAdminAccount>();
        services.AddScoped<ShopAccess>();
        services.AddSingleton<SignInCodeStore>();
        services.AddScoped<SignInService>();
        services.AddSingleton<CodeRequestLimiter>();
        services.AddSingleton<BackupCodeAttemptLimiter>();
        services.AddSingleton<IBackupCodeGenerator, RandomBackupCodeGenerator>();
        services.AddScoped<CardService>();
        services.AddScoped<VisitService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<WalletService>();
        services.AddScoped<BookingService>();
        services.AddScoped<BarberService>();
        services.AddScoped<PriceListService>();
        services.AddScoped<ShopSettingsService>();
        services.AddScoped<PlatformShopService>();
        services.AddScoped<ShopRequestService>();

        // The live result on the admin screen.
        services.AddSignalR();
        services.AddSingleton<IVisitNotifier, SignalRVisitNotifier>();
        services.AddSingleton<AdminScreens>();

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

        if (!HasBrevo(configuration))
        {
            return services.AddSingleton<ISignInCodeSender, MissingSignInCodeSender>();
        }

        services.Configure<BrevoOptions>(configuration.GetSection("Brevo"));
        services.AddHttpClient<ISignInCodeSender, BrevoSignInCodeSender>(UseBrevo);
        return services;
    }

    // The emails about appointments go the same way as the sign-in codes.
    public static IServiceCollection AddAppointmentMailer(
        this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        if (environment.IsDevelopment())
        {
            return services.AddSingleton<IAppointmentMailer, ConsoleAppointmentMailer>();
        }

        if (!HasBrevo(configuration))
        {
            return services.AddSingleton<IAppointmentMailer, MissingAppointmentMailer>();
        }

        services.Configure<BrevoOptions>(configuration.GetSection("Brevo"));
        services.AddHttpClient<IAppointmentMailer, BrevoAppointmentMailer>(UseBrevo);
        return services;
    }

    // And so do the invitations for the barbers.
    public static IServiceCollection AddInvitationMailer(
        this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        if (environment.IsDevelopment())
        {
            return services.AddSingleton<IInvitationMailer, ConsoleInvitationMailer>();
        }

        if (!HasBrevo(configuration))
        {
            return services.AddSingleton<IInvitationMailer, MissingInvitationMailer>();
        }

        services.Configure<BrevoOptions>(configuration.GetSection("Brevo"));
        services.AddHttpClient<IInvitationMailer, BrevoInvitationMailer>(UseBrevo);
        return services;
    }

    // And the emails about barbershops that ask to join.
    public static IServiceCollection AddShopRequestMailer(
        this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        if (environment.IsDevelopment())
        {
            return services.AddSingleton<IShopRequestMailer, ConsoleShopRequestMailer>();
        }

        if (!HasBrevo(configuration))
        {
            return services.AddSingleton<IShopRequestMailer, MissingShopRequestMailer>();
        }

        services.Configure<BrevoOptions>(configuration.GetSection("Brevo"));
        services.AddHttpClient<IShopRequestMailer, BrevoShopRequestMailer>(UseBrevo);
        return services;
    }

    private static bool HasBrevo(IConfiguration configuration)
    {
        var brevo = configuration.GetSection("Brevo");
        return !string.IsNullOrWhiteSpace(brevo["ApiKey"]) && !string.IsNullOrWhiteSpace(brevo["SenderEmail"]);
    }

    private static void UseBrevo(HttpClient http)
    {
        http.BaseAddress = BrevoEmail.Address;
        http.Timeout = TimeSpan.FromSeconds(15);
    }
}
