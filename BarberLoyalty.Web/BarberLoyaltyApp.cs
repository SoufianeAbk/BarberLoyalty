using BarberLoyalty.Web.Hubs;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Web;

// The whole web app. Program starts it; the tests start the same app on their own database.
public static class BarberLoyaltyApp
{
    public static WebApplication Create(
        WebApplicationOptions options, Action<IServiceCollection>? replaceServices = null)
    {
        var builder = WebApplication.CreateBuilder(options);

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
        builder.Services.AddBarberLoyalty(connectionString);
        builder.Services.AddSignInCodeSender(builder.Environment);
        builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection("Admin"));
        builder.Services.AddDatabaseDeveloperPageExceptionFilter();
        // Every form post needs an antiforgery token.
        builder.Services.AddControllersWithViews(mvc =>
            mvc.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
        // UI texts live in Resources/SharedResource.resx.
        builder.Services.AddLocalization(localization => localization.ResourcesPath = "Resources");

        replaceServices?.Invoke(builder.Services);

        var app = builder.Build();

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

        app.UseHttpsRedirection();
        // English only for now, whatever language the server or the browser uses.
        app.UseRequestLocalization("en");
        app.UseRouting();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapStaticAssets();

        app.MapHub<AdminHub>(AdminHub.Path);

        app.MapControllerRoute(
            name: "areas",
            pattern: "{area:exists}/{controller=Visits}/{action=Index}/{id?}")
            .WithStaticAssets();

        app.MapControllerRoute(
            name: "default",
            pattern: "{controller=Home}/{action=Index}/{id?}")
            .WithStaticAssets();

        if (app.Services.GetRequiredService<AdminAccount>().Email is null)
        {
            app.Logger.LogWarning("Admin:Email is not set, so nobody can open the admin pages.");
        }

        return app;
    }
}
