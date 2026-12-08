using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Localization;

namespace BarberLoyalty.Web.Services;

// One email that Brevo sends for the shop, https://developers.brevo.com/reference/sendtransacemail.
public sealed record BrevoEmail(string SenderName, string To, string Subject, string Html)
{
    public static readonly Uri Address = new("https://api.brevo.com/");

    // Brevo refuses a longer name for the sender.
    private const int MaxSenderName = 70;

    // The shop's name, or the app's while the shop has not given one.
    public static string ShopName(ShopOptions shop, IStringLocalizer<SharedResource> texts)
    {
        var name = shop.Name?.Trim() is { Length: > 0 } shopName ? shopName : texts["AppName"].Value;
        return name.Length > MaxSenderName ? name[..MaxSenderName] : name;
    }

    // The parts of the HTML. Text is always written as text, never as markup.
    public static string Paragraph(string text) => $"<p>{WebUtility.HtmlEncode(text)}</p>";

    public static string Large(string text) =>
        $"<p style=\"font-size:28px;font-weight:bold;letter-spacing:4px\">{WebUtility.HtmlEncode(text)}</p>";

    // False when Brevo did not take the email. The reason goes to the log, without the address
    // and the secret in case Brevo's answer repeats them. Never throws.
    public static async Task<bool> SendAsync(
        HttpClient http, BrevoOptions brevo, ILogger logger, BrevoEmail email, string what, string? secret = null)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "v3/smtp/email")
            {
                Content = JsonContent.Create(new
                {
                    sender = new { name = email.SenderName, email = brevo.SenderEmail.Trim() },
                    to = new[] { new { email = email.To } },
                    subject = email.Subject,
                    htmlContent = email.Html,
                }),
            };
            request.Headers.Add("api-key", brevo.ApiKey.Trim());

            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            var reason = (await response.Content.ReadAsStringAsync())
                .Replace(email.To, "(address)", StringComparison.OrdinalIgnoreCase);
            if (secret is { Length: > 0 })
            {
                reason = reason.Replace(secret, "(code)", StringComparison.Ordinal);
            }

            logger.LogError(
                "Brevo did not accept {What}: HTTP {Status} {Reason}",
                what,
                (int)response.StatusCode,
                reason.Length > 300 ? reason[..300] : reason);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Brevo could not be reached to send {What}.", what);
        }

        return false;
    }
}
