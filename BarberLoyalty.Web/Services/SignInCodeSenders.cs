using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// Delivers a sign-in code to its address.
public interface ISignInCodeSender
{
    // False when the code could not be sent. A sender writes the reason to the log and does not
    // throw: signing in does not wait for it.
    Task<bool> SendAsync(string email, string code);
}

// For development only: the code appears in the console.
public sealed class ConsoleSignInCodeSender(ILogger<ConsoleSignInCodeSender> logger) : ISignInCodeSender
{
    public Task<bool> SendAsync(string email, string code)
    {
        logger.LogInformation("Sign-in code for {Email}: {Code}", email, code);
        return Task.FromResult(true);
    }
}

// Everywhere else, while no email service is set up. It never writes the code anywhere.
public sealed class MissingSignInCodeSender(ILogger<MissingSignInCodeSender> logger) : ISignInCodeSender
{
    public Task<bool> SendAsync(string email, string code)
    {
        logger.LogError("A sign-in code could not be sent: set Brevo:ApiKey and Brevo:SenderEmail.");
        return Task.FromResult(false);
    }
}

// The account at Brevo that sends the app's emails. The key is a secret: it only goes in the
// settings of the server, never in a file of the project.
public sealed class BrevoOptions
{
    public string ApiKey { get; set; } = "";

    // An address that Brevo has verified as a sender.
    public string SenderEmail { get; set; } = "";
}

// Sends the code by email through Brevo. It comes from the platform and not from a shop,
// because the account belongs to the platform.
public sealed class BrevoSignInCodeSender(
    HttpClient http,
    IOptions<BrevoOptions> brevo,
    IStringLocalizer<SharedResource> L,
    ILogger<BrevoSignInCodeSender> logger) : ISignInCodeSender
{
    public static readonly Uri Address = BrevoEmail.Address;

    public Task<bool> SendAsync(string email, string code)
    {
        var name = L["AppName"].Value;
        var minutes = (int)SignInCodeStore.CodeLifetime.TotalMinutes;

        return BrevoEmail.SendAsync(
            http, brevo.Value, logger,
            new BrevoEmail(
                name,
                email,
                L["CodeEmailSubject", code],
                BrevoEmail.Paragraph(L["CodeEmailIntro", name]) +
                BrevoEmail.Large(code) +
                BrevoEmail.Paragraph(L["CodeEmailValid", minutes]) +
                BrevoEmail.Paragraph(L["CodeEmailIgnore"])),
            what: "a sign-in email",
            secret: code);
    }
}
