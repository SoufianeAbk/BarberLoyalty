using System.Net;
using System.Net.Http.Json;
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

// The account at Brevo that sends the sign-in emails. The key is a secret: it only goes in the
// settings of the server, never in a file of the project.
public sealed class BrevoOptions
{
    public string ApiKey { get; set; } = "";

    // An address that Brevo has verified as a sender.
    public string SenderEmail { get; set; } = "";
}

// Sends the code by email through Brevo, https://developers.brevo.com/reference/sendtransacemail.
public sealed class BrevoSignInCodeSender(
    HttpClient http,
    IOptions<BrevoOptions> brevo,
    IOptions<ShopOptions> shop,
    IStringLocalizer<SharedResource> L,
    ILogger<BrevoSignInCodeSender> logger) : ISignInCodeSender
{
    public static readonly Uri Address = new("https://api.brevo.com/");

    // Brevo refuses a longer name for the sender.
    private const int MaxSenderName = 70;

    public async Task<bool> SendAsync(string email, string code)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "v3/smtp/email")
            {
                Content = JsonContent.Create(Message(email, code)),
            };
            request.Headers.Add("api-key", brevo.Value.ApiKey.Trim());

            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            logger.LogError(
                "Brevo did not accept a sign-in email: HTTP {Status} {Reason}",
                (int)response.StatusCode,
                Hide(await response.Content.ReadAsStringAsync(), email, code));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Brevo could not be reached to send a sign-in email.");
        }

        return false;
    }

    private object Message(string email, string code)
    {
        var name = shop.Value.Name?.Trim() is { Length: > 0 } shopName ? shopName : L["AppName"].Value;
        if (name.Length > MaxSenderName)
        {
            name = name[..MaxSenderName];
        }

        var minutes = (int)SignInCodeStore.CodeLifetime.TotalMinutes;

        return new
        {
            sender = new { name, email = brevo.Value.SenderEmail.Trim() },
            to = new[] { new { email } },
            subject = L["CodeEmailSubject", code].Value,
            htmlContent =
                $"<p>{Encode(L["CodeEmailIntro", name])}</p>" +
                $"<p style=\"font-size:28px;font-weight:bold;letter-spacing:4px\">{Encode(code)}</p>" +
                $"<p>{Encode(L["CodeEmailValid", minutes])}</p>" +
                $"<p>{Encode(L["CodeEmailIgnore"])}</p>",
        };
    }

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    // Brevo's answer for the log, without the address or the code in case it repeats them.
    private static string Hide(string reason, string email, string code)
    {
        reason = reason
            .Replace(email, "(address)", StringComparison.OrdinalIgnoreCase)
            .Replace(code, "(code)", StringComparison.Ordinal);
        return reason.Length > 300 ? reason[..300] : reason;
    }
}
