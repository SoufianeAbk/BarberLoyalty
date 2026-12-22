using System.Globalization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// The emails about barbershops that ask to join the platform. Each is written in the language
// that is passed along. A mailer does not throw: false means that the email could not be sent,
// and the reason is in the log. The request, and the answer to it, stand either way.
public interface IShopRequestMailer
{
    // Tells whoever runs the platform that a request waits for them. Nothing that the barbershop
    // wrote is in it, so that nobody can send them a text or a link through the app.
    Task<bool> ReceivedAsync(string adminEmail, string language);

    // Tells whoever asked that their shop is on the platform. appAddress is where the app is.
    Task<bool> ApprovedAsync(string email, string shopName, string appAddress, string language);

    // Tells whoever asked that their shop is not added. contactEmail is where they can ask about
    // it, or null.
    Task<bool> TurnedDownAsync(string email, string shopName, string? contactEmail, string language);
}

// For development only: the emails appear as lines in the console.
public sealed class ConsoleShopRequestMailer(ILogger<ConsoleShopRequestMailer> logger) : IShopRequestMailer
{
    public Task<bool> ReceivedAsync(string adminEmail, string language)
    {
        logger.LogInformation("Email for {Email}: a barbershop asked to join ({Language})", adminEmail, language);
        return Task.FromResult(true);
    }

    public Task<bool> ApprovedAsync(string email, string shopName, string appAddress, string language)
    {
        logger.LogInformation(
            "Email for {Email}: {Shop} is approved, sign in at {Address} ({Language})",
            email, shopName, appAddress, language);
        return Task.FromResult(true);
    }

    public Task<bool> TurnedDownAsync(string email, string shopName, string? contactEmail, string language)
    {
        logger.LogInformation("Email for {Email}: {Shop} is not added ({Language})", email, shopName, language);
        return Task.FromResult(true);
    }
}

// Everywhere else, while no email service is set up.
public sealed class MissingShopRequestMailer(ILogger<MissingShopRequestMailer> logger) : IShopRequestMailer
{
    public Task<bool> ReceivedAsync(string adminEmail, string language) => NotSent();

    public Task<bool> ApprovedAsync(string email, string shopName, string appAddress, string language) => NotSent();

    public Task<bool> TurnedDownAsync(string email, string shopName, string? contactEmail, string language) =>
        NotSent();

    private Task<bool> NotSent()
    {
        logger.LogError(
            "An email about a barbershop that asked to join could not be sent: set Brevo:ApiKey and Brevo:SenderEmail.");
        return Task.FromResult(false);
    }
}

// Sends the emails through Brevo.
public sealed class BrevoShopRequestMailer(
    HttpClient http,
    IOptions<BrevoOptions> brevo,
    IStringLocalizer<SharedResource> L,
    ILogger<BrevoShopRequestMailer> logger) : IShopRequestMailer
{
    public Task<bool> ReceivedAsync(string adminEmail, string language) =>
        SendAsync(language, () => new BrevoEmail(
            L["AppName"],
            adminEmail,
            L["ShopRequestEmailSubject"],
            BrevoEmail.Paragraph(L["ShopRequestEmailText"])));

    public Task<bool> ApprovedAsync(string email, string shopName, string appAddress, string language) =>
        SendAsync(language, () => new BrevoEmail(
            L["AppName"],
            email,
            L["ShopApprovedEmailSubject", shopName],
            BrevoEmail.Paragraph(L["ShopApprovedEmailIntro", shopName, L["AppName"].Value]) +
            // How a barber gets in is the same as for one who was invited.
            BrevoEmail.Paragraph(L["InviteEmailSignIn", appAddress]) +
            BrevoEmail.Paragraph(L["ShopApprovedEmailSetup"])));

    public Task<bool> TurnedDownAsync(string email, string shopName, string? contactEmail, string language) =>
        SendAsync(language, () => new BrevoEmail(
            L["AppName"],
            email,
            L["ShopTurnedDownEmailSubject", shopName],
            BrevoEmail.Paragraph(L["ShopTurnedDownEmailIntro", shopName, L["AppName"].Value]) +
            (contactEmail is null ? "" : BrevoEmail.Paragraph(L["ShopTurnedDownEmailContact", contactEmail]))));

    // Writes the email in that language, whoever caused it, and sends it.
    private Task<bool> SendAsync(string language, Func<BrevoEmail> write)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var culture = CultureInfo.GetCultureInfo(Languages.IsSupported(language) ? language : Languages.Default);
        (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, culture);
        BrevoEmail email;
        try
        {
            email = write();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }

        return BrevoEmail.SendAsync(
            http, brevo.Value, logger, email, what: "an email about a barbershop that asked to join");
    }
}
