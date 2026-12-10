using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// Tells someone by email that they can run a shop.
public interface IInvitationMailer
{
    // False when the email could not be sent. A mailer writes the reason to the log and does not
    // throw: the invitation stands. appAddress is where the app is. The email is written in the
    // language of the request that sends it.
    Task<bool> SendAsync(string email, string shopName, string appAddress);
}

// For development only: the email appears as a line in the console.
public sealed class ConsoleInvitationMailer(ILogger<ConsoleInvitationMailer> logger) : IInvitationMailer
{
    public Task<bool> SendAsync(string email, string shopName, string appAddress)
    {
        logger.LogInformation(
            "Invitation email for {Email} to run {Shop}: sign in at {Address}", email, shopName, appAddress);
        return Task.FromResult(true);
    }
}

// Everywhere else, while no email service is set up.
public sealed class MissingInvitationMailer(ILogger<MissingInvitationMailer> logger) : IInvitationMailer
{
    public Task<bool> SendAsync(string email, string shopName, string appAddress)
    {
        logger.LogError("An invitation email could not be sent: set Brevo:ApiKey and Brevo:SenderEmail.");
        return Task.FromResult(false);
    }
}

// Sends the email through Brevo. The address of the app is in it as text: a barber has to find
// the app before they can install it.
public sealed class BrevoInvitationMailer(
    HttpClient http,
    IOptions<BrevoOptions> brevo,
    IStringLocalizer<SharedResource> L,
    ILogger<BrevoInvitationMailer> logger) : IInvitationMailer
{
    public Task<bool> SendAsync(string email, string shopName, string appAddress)
    {
        var app = L["AppName"].Value;
        var shop = ShopNames.Shown(shopName, L);

        return BrevoEmail.SendAsync(
            http,
            brevo.Value,
            logger,
            new BrevoEmail(
                app,
                email,
                L["InviteEmailSubject", shop],
                BrevoEmail.Paragraph(L["InviteEmailIntro", shop, app]) +
                BrevoEmail.Paragraph(L["InviteEmailSignIn", appAddress]) +
                BrevoEmail.Paragraph(L["InviteEmailIgnore"])),
            what: "an invitation email");
    }
}
