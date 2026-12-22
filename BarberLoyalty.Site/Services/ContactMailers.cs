using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Site.Services;

// A message from the contact form, as it was checked.
public sealed record ContactMessage(string Name, string? Shop, string Email, string Text);

public interface IContactMailer
{
    // False when it could not be sent. The reason goes to the log. Never throws.
    Task<bool> SendAsync(ContactMessage message);
}

// Where the messages of the contact form go. This address is never shown.
public sealed class ContactOptions
{
    public string Email { get; set; } = "";
}

// The account at Brevo that sends them. The key is a secret: it only goes in the settings of the
// server, never in a file of the project.
public sealed class BrevoOptions
{
    public string ApiKey { get; set; } = "";
    public string SenderEmail { get; set; } = "";
}

// For development only: the message appears in the console.
public sealed class ConsoleContactMailer(ILogger<ConsoleContactMailer> logger) : IContactMailer
{
    public Task<bool> SendAsync(ContactMessage message)
    {
        logger.LogInformation(
            "Contact form: {Name} ({Shop}, {Email}) wrote: {Text}", message.Name, message.Shop, message.Email, message.Text);
        return Task.FromResult(true);
    }
}

// Everywhere else, while the settings are missing. It does not write the message anywhere.
public sealed class MissingContactMailer(ILogger<MissingContactMailer> logger) : IContactMailer
{
    public Task<bool> SendAsync(ContactMessage message)
    {
        logger.LogError("A message from the contact form could not be sent: the settings are missing.");
        return Task.FromResult(false);
    }
}

// Through Brevo, https://developers.brevo.com/reference/sendtransacemail. "Reply" in the mailbox
// goes to the person who filled in the form.
public sealed class BrevoContactMailer(
    HttpClient http,
    IOptions<BrevoOptions> brevo,
    IOptions<ContactOptions> contact,
    IStringLocalizer<SiteTexts> L,
    ILogger<BrevoContactMailer> logger) : IContactMailer
{
    public static readonly Uri Address = new("https://api.brevo.com/");

    public async Task<bool> SendAsync(ContactMessage message)
    {
        // A name goes into the subject, and a subject is one line.
        var name = string.Join(' ', message.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var lines = new[]
        {
            $"<p><strong>{Html(L["NameLabel"])}</strong>: {Html(name)}</p>",
            message.Shop is null ? "" : $"<p><strong>{Html(L["ShopLabel"])}</strong>: {Html(message.Shop)}</p>",
            $"<p><strong>{Html(L["EmailLabel"])}</strong>: {Html(message.Email)}</p>",
            $"<p>{Html(message.Text).ReplaceLineEndings("<br>")}</p>",
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "v3/smtp/email")
            {
                Content = JsonContent.Create(new
                {
                    sender = new { name = L["SiteName"].Value, email = brevo.Value.SenderEmail.Trim() },
                    to = new[] { new { email = contact.Value.Email.Trim() } },
                    replyTo = new { email = message.Email },
                    subject = L["ContactEmailSubject", name].Value,
                    htmlContent = string.Concat(lines),
                }),
            };
            request.Headers.Add("api-key", brevo.Value.ApiKey.Trim());

            using var response = await http.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            // Only the number: the answer can repeat what someone wrote.
            logger.LogError("Brevo did not accept a message from the contact form: HTTP {Status}.", (int)response.StatusCode);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Brevo could not be reached to send a message from the contact form.");
        }

        return false;
    }

    private static string Html(string text) => WebUtility.HtmlEncode(text);
}

public static class ContactMailerRegistration
{
    public static void AddContactMailer(
        this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        if (IsComplete(configuration))
        {
            services.AddHttpClient<IContactMailer, BrevoContactMailer>(http =>
            {
                http.BaseAddress = BrevoContactMailer.Address;
                http.Timeout = TimeSpan.FromSeconds(15);
            });
        }
        else if (environment.IsDevelopment())
        {
            services.AddSingleton<IContactMailer, ConsoleContactMailer>();
        }
        else
        {
            services.AddSingleton<IContactMailer, MissingContactMailer>();
        }
    }

    public static bool IsContactFormReady(this IServiceProvider services) =>
        services.GetRequiredService<IContactMailer>() is not MissingContactMailer;

    private static bool IsComplete(IConfiguration configuration) =>
        new[] { "Contact:Email", "Brevo:ApiKey", "Brevo:SenderEmail" }
            .All(key => !string.IsNullOrWhiteSpace(configuration[key]));
}
