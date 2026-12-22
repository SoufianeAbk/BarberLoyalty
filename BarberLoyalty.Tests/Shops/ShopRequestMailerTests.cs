using System.Globalization;
using System.Net;
using System.Text.Json;
using BarberLoyalty.Web;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Tests.Shops;

// The emails about barbershops that ask to join, with a stand-in for Brevo: no email leaves this
// computer.
public class ShopRequestMailerTests
{
    private const string Recipient = "baas@example.test";
    private const string AppAddress = "https://kaart.example.test";

    private readonly BrevoStandIn brevo = new();
    private readonly RecordingLog log = new();

    [Theory]
    [InlineData("en", "A barbershop wants to join", "go to Shops")]
    [InlineData("nl", "Een kapperszaak wil meedoen", "ga naar Zaken")]
    [InlineData("fr", "Un salon de coiffure souhaite s’inscrire", "allez dans Salons")]
    public async Task Whoever_runs_the_platform_hears_that_a_request_waits(string language, string subject, string where)
    {
        Assert.True(await Mailer().ReceivedAsync(Recipient, language));

        Assert.Equal(subject, Subject());
        Assert.Contains(where, Text());
        // No link: nothing in it comes from whoever sent the request.
        Assert.DoesNotContain("href", Text());
        Assert.DoesNotContain("http", Text());
    }

    [Theory]
    [InlineData("en", "Knip & Co is approved", "Good news: Knip & Co is now on Loyalty Card", "Then sign in with this email address.", "your prices and loyalty card under Settings")]
    [InlineData("nl", "Knip & Co is goedgekeurd", "Goed nieuws: Knip & Co staat nu op Loyalty Card", "Meld je daarna aan met dit e-mailadres.", "je prijzen en klantenkaart bij Instellingen")]
    [InlineData("fr", "Knip & Co est accepté", "Knip & Co est maintenant sur Loyalty Card", "Connectez-vous ensuite avec cette adresse e-mail.", "vos tarifs et votre carte de fidélité dans Réglages")]
    public async Task The_approval_says_how_to_get_in_in_the_language_of_the_request(
        string language, string subject, string intro, string signIn, string setup)
    {
        // The platform admin, who approves it, may use another language.
        using var spoken = new SpokenLanguage("nl");

        Assert.True(await Mailer().ApprovedAsync(Recipient, "Knip & Co", AppAddress, language));

        Assert.Equal("nl", CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        Assert.Equal(subject, Subject());
        Assert.Contains(intro, Text());
        Assert.Contains(AppAddress, Text());
        Assert.Contains(signIn, Text());
        Assert.Contains(setup, Text());
    }

    [Theory]
    [InlineData("en", "Your request for Knip & Co", "We have not added Knip & Co to Loyalty Card.", "Write to vragen@example.test.")]
    [InlineData("nl", "Je aanvraag voor Knip & Co", "We hebben Knip & Co niet toegevoegd aan Loyalty Card.", "Schrijf naar vragen@example.test.")]
    [InlineData("fr", "Votre demande pour Knip & Co", "Nous n’avons pas ajouté Knip & Co à Loyalty Card.", "Écrivez à vragen@example.test.")]
    public async Task The_refusal_says_where_to_ask_about_it(string language, string subject, string intro, string contact)
    {
        Assert.True(await Mailer().TurnedDownAsync(Recipient, "Knip & Co", "vragen@example.test", language));

        Assert.Equal(subject, Subject());
        Assert.Contains(intro, Text());
        Assert.Contains(contact, Text());
    }

    [Fact]
    public async Task The_refusal_gives_no_address_when_the_platform_has_none_and_writes_the_name_as_text()
    {
        await Mailer().TurnedDownAsync(Recipient, "<b>Knip</b>", null, "en");

        using var body = JsonDocument.Parse(brevo.Body);
        var html = body.RootElement.GetProperty("htmlContent").GetString()!;
        Assert.Contains("&lt;b&gt;Knip&lt;/b&gt;", html);
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("Write to", html);
        Assert.Equal(Recipient, body.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
    }

    // The same rule as for sign-in codes: the console only on a developer's computer.
    [Theory]
    [InlineData("Development", false, typeof(ConsoleShopRequestMailer))]
    [InlineData("Development", true, typeof(ConsoleShopRequestMailer))]
    [InlineData("Production", false, typeof(MissingShopRequestMailer))]
    [InlineData("Production", true, typeof(BrevoShopRequestMailer))]
    public async Task A_server_with_Brevo_settings_sends_email_and_a_developer_does_not(
        string environment, bool configured, Type expected)
    {
        var settings = configured
            ? new Dictionary<string, string?> { ["Brevo:ApiKey"] = "test-key", ["Brevo:SenderEmail"] = "shop@example.test" }
            : [];
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(log))
            .AddLocalization(localization => localization.ResourcesPath = "Resources")
            .AddShopRequestMailer(
                new Environment(environment), new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider();

        var mailer = services.GetRequiredService<IShopRequestMailer>();

        Assert.IsType(expected, mailer);
        if (expected == typeof(MissingShopRequestMailer))
        {
            Assert.False(await mailer.ReceivedAsync(Recipient, "en"));
            Assert.DoesNotContain(Recipient, Assert.Single(log.Messages));
        }
    }

    private string Subject()
    {
        using var body = JsonDocument.Parse(brevo.Body);
        return body.RootElement.GetProperty("subject").GetString()!;
    }

    // The text of the last email, as a person reads it.
    private string Text()
    {
        using var body = JsonDocument.Parse(brevo.Body);
        return WebUtility.HtmlDecode(body.RootElement.GetProperty("htmlContent").GetString()!);
    }

    private BrevoShopRequestMailer Mailer()
    {
        var texts = new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

        return new BrevoShopRequestMailer(
            new HttpClient(brevo) { BaseAddress = BrevoEmail.Address },
            Options.Create(new BrevoOptions { ApiKey = "xkeysib-test", SenderEmail = "shop@example.test" }),
            texts,
            new Logger<BrevoShopRequestMailer>(new LoggerFactory([log])));
    }

    private sealed class BrevoStandIn : HttpMessageHandler
    {
        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Created);
        }
    }

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "BarberLoyalty.Web";

        public string ContentRootPath { get; set; } = TestPaths.WebProject;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
