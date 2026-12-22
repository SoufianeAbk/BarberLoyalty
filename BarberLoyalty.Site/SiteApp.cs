using BarberLoyalty.Site.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Site;

// The website Barber Loyalty, which presents the app Loyalty Card to barbershops. It stands on its
// own: no database, no accounts, and nothing it shares with the app.
public static class SiteApp
{
    // The tests start the website the same way, with a mailer that keeps what it gets.
    public static WebApplication Create(WebApplicationOptions options, Action<IServiceCollection>? replaceServices = null)
    {
        var builder = WebApplication.CreateBuilder(options);

        builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection("Site"));
        builder.Services.Configure<ContactOptions>(builder.Configuration.GetSection("Contact"));
        builder.Services.Configure<BrevoOptions>(builder.Configuration.GetSection("Brevo"));
        builder.Services.AddContactMailer(builder.Environment, builder.Configuration);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ContactLimiter>();
        builder.Services
            .AddControllersWithViews(mvc =>
            {
                mvc.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
                mvc.Filters.Add(new KeepThemeFilter());
            })
            .AddDataAnnotationsLocalization(annotations =>
                annotations.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SiteTexts)));
        builder.Services.AddAntiforgery(antiforgery =>
            antiforgery.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
        // The texts live in Resources/SiteTexts.resx, one file for each language.
        builder.Services.AddLocalization(localization => localization.ResourcesPath = "Resources");

        replaceServices?.Invoke(builder.Services);

        var app = builder.Build();

        if (app.Environment.IsDevelopment())
        {
            // A dev tunnel, to look at the website on a phone.
            app.UseForwardedHeaders(new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
            });
        }
        else
        {
            app.UseExceptionHandler("/error");
            app.UseHsts();
        }

        app.UseSecurityHeaders();
        app.UseStatusCodePagesWithReExecute("/error/{0}");
        app.UseHttpsRedirection();
        app.UseRequestLocalization(SiteLanguages.RequestOptions());
        app.UseRouting();
        app.UseAuthorization();
        app.MapStaticAssets();

        // Every page has an address in every language, such as /nl/functies and /fr/fonctionnalites.
        foreach (var page in SitePages.All)
        {
            foreach (var (language, _, _) in SiteLanguages.All)
            {
                app.MapControllerRoute(
                    name: $"{page.Action}-{language}",
                    pattern: SitePages.Path(page, language),
                    defaults: new { controller = page.Controller, action = page.Action })
                    .WithStaticAssets();
            }
        }

        app.MapControllers().WithStaticAssets();

        if (!app.Environment.IsDevelopment() && !app.Services.IsContactFormReady())
        {
            app.Logger.LogWarning(
                "The contact form cannot send anything: set Contact:Email, Brevo:ApiKey and Brevo:SenderEmail.");
        }

        return app;
    }
}
