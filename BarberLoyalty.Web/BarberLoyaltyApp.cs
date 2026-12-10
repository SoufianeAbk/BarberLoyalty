using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Hubs;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BarberLoyalty.Web;

// The whole web app. Program starts it; the tests start the same app on their own database.
public static class BarberLoyaltyApp
{
    public static WebApplication Create(
        WebApplicationOptions options, Action<IServiceCollection>? replaceServices = null)
    {
        var builder = WebApplication.CreateBuilder(options);

        // The answers do not say which web server this is.
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
        builder.Services.AddBarberLoyalty(connectionString);
        builder.Services.AddSignInCodeSender(builder.Environment, builder.Configuration);
        builder.Services.AddAppointmentMailer(builder.Environment, builder.Configuration);
        builder.Services.AddInvitationMailer(builder.Environment, builder.Configuration);
        builder.Services.AddShopRequestMailer(builder.Environment, builder.Configuration);
        builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection("Admin"));
        builder.Services.Configure<PlatformOptions>(builder.Configuration.GetSection("Platform"));
        // Gives shop 1 its barber, from Admin:Email, before the app takes requests.
        builder.Services.AddHostedService<FirstShopSetup>();
        builder.Services.Configure<CodeRequestLimits>(builder.Configuration.GetSection("SignIn:CodeRequests"));
        builder.Services.AddDatabaseDeveloperPageExceptionFilter();
        // Every form post needs an antiforgery token.
        builder.Services.AddControllersWithViews(mvc =>
            mvc.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
        // On a server, where every request is HTTPS, the cookie of that token is marked Secure.
        builder.Services.AddAntiforgery(antiforgery =>
            antiforgery.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
        // UI texts live in Resources/SharedResource.resx.
        builder.Services.AddLocalization(localization => localization.ResourcesPath = "Resources");

        replaceServices?.Invoke(builder.Services);

        var app = builder.Build();

        // A server brings its own database up to date when it starts (see docs/deployment.md).
        // On a developer's computer that is done by hand: dotnet ef database update.
        if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            using var scope = app.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.Migrate();
        }

        if (app.Environment.IsDevelopment())
        {
            // A dev tunnel (to test on a phone or tablet) forwards HTTPS to this computer over
            // HTTP. Its headers say which address the browser used, for redirects to sign-in.
            app.UseForwardedHeaders(new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
            });
            app.UseMigrationsEndPoint();
        }
        else
        {
            app.UseExceptionHandler("/Home/Error");
            // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
            app.UseHsts();
        }

        // Before everything that answers, so that files and error pages get them too.
        app.UseSecurityHeaders();

        // An address that does not work shows a page of the app, not an empty screen. Only when
        // a browser opens a page: scans, the live connection and the files of a page keep their
        // plain answer. This runs before the localization and the routing below, because the
        // page is made by running the app again for /Home/Status.
        app.UseWhen(IsPageRequest, branch => branch.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}"));

        app.UseHttpsRedirection();
        // English, Dutch or French, whatever language the server itself uses.
        app.UseRequestLocalization(Languages.RequestOptions());
        app.UseRouting();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapStaticAssets();

        app.MapHub<AdminHub>(AdminHub.Path);

        // The pages of the platform admin start at their list of shops.
        app.MapAreaControllerRoute(
            name: "platform",
            areaName: "Platform",
            pattern: "Platform/{controller=Shops}/{action=Index}/{id?}")
            .WithStaticAssets();

        app.MapControllerRoute(
            name: "areas",
            pattern: "{area:exists}/{controller=Visits}/{action=Index}/{id?}")
            .WithStaticAssets();

        app.MapControllerRoute(
            name: "default",
            pattern: "{controller=Home}/{action=Index}/{id?}")
            .WithStaticAssets();

        if (app.Services.GetRequiredService<PlatformAdminAccount>().Email is null)
        {
            app.Logger.LogWarning("Admin:Email is not set, so there is no platform admin.");
        }

        return app;
    }

    // A browser opening a page: a GET that asks for HTML. A fetch from a script does not.
    private static bool IsPageRequest(HttpContext context) =>
        HttpMethods.IsGet(context.Request.Method)
        && context.Request.GetTypedHeaders().Accept
            .Any(type => type.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase));
}
