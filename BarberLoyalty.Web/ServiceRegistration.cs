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
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddDefaultIdentity<ApplicationUser>(options => options.SignIn.RequireConfirmedAccount = true)
            .AddEntityFrameworkStores<ApplicationDbContext>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<BackupCodeAttemptLimiter>();
        services.AddScoped<CardService>();
        services.AddScoped<VisitService>();

        return services;
    }
}
