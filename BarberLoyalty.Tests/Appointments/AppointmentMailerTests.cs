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

namespace BarberLoyalty.Tests.Appointments;

// The emails about appointments, with a stand-in for Brevo: no email leaves this computer.
public class AppointmentMailerTests
{
    private const string Recipient = "klant@example.test";
    private const string Shop = "Knip & Co";
    private static readonly DateOnly Day = new(2026, 6, 16);
    private static readonly TimeOnly Start = new(10, 0);

    private readonly BrevoStandIn brevo = new();
    private readonly RecordingLog log = new();

    [Theory]
    [InlineData(AppointmentMail.Booked, "en", "Your appointment on Tuesday 16 June at 10:00", "Your appointment at Knip & Co is booked:", "Tuesday 16 June at 10:00")]
    [InlineData(AppointmentMail.Booked, "nl", "Je afspraak op dinsdag 16 juni om 10:00", "Je afspraak bij Knip & Co is geboekt:", "dinsdag 16 juni om 10:00")]
    [InlineData(AppointmentMail.Booked, "fr", "Votre rendez-vous du mardi 16 juin à 10:00", "Votre rendez-vous chez Knip & Co est réservé", "mardi 16 juin à 10:00")]
    [InlineData(AppointmentMail.CancelledByCustomer, "nl", "Geannuleerd: je afspraak op dinsdag 16 juni om 10:00", "Je hebt je afspraak bij Knip & Co geannuleerd:", "dinsdag 16 juni om 10:00")]
    [InlineData(AppointmentMail.CancelledByShop, "en", "Cancelled: your appointment on Tuesday 16 June at 10:00", "Knip & Co had to cancel your appointment:", "Tuesday 16 June at 10:00")]
    [InlineData(AppointmentMail.CancelledShopDisabled, "nl", "Geannuleerd: je afspraak op dinsdag 16 juni om 10:00", "Knip & Co heeft je afspraak moeten annuleren:", "dinsdag 16 juni om 10:00")]
    public async Task The_email_says_what_happened_when_in_the_language_of_the_booking(
        AppointmentMail mail, string language, string subject, string intro, string when)
    {
        // Whoever causes the email may use another language: the barber cancels in Dutch.
        using var spoken = new SpokenLanguage("nl");

        var sent = await Mailer().SendAsync(Recipient, Shop, mail, Day, Start, language);

        Assert.True(sent);
        Assert.Equal("nl", CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var body = JsonDocument.Parse(brevo.Body);
        Assert.Equal(Shop, body.RootElement.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal(Recipient, body.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal(subject, body.RootElement.GetProperty("subject").GetString());
        var html = WebUtility.HtmlDecode(body.RootElement.GetProperty("htmlContent").GetString()!);
        Assert.Contains(intro, html);
        Assert.Contains(when, html);
        // A link would open in the browser instead of the installed app.
        Assert.DoesNotContain("href", html);
        Assert.Empty(log.Messages);
    }

    [Fact]
    public async Task The_email_about_a_shop_that_is_switched_off_does_not_ask_to_book_again()
    {
        await Mailer().SendAsync(Recipient, Shop, AppointmentMail.CancelledShopDisabled, Day, Start, "en");

        using var body = JsonDocument.Parse(brevo.Body);
        var html = WebUtility.HtmlDecode(body.RootElement.GetProperty("htmlContent").GetString()!);
        Assert.Contains("You cannot book another time there in the app for now.", html);
        Assert.DoesNotContain("Choose another time", html);
    }

    [Theory]
    [InlineData("en", "Private visit: the barber comes to Kerkstraat 1, 9000 Gent.")]
    [InlineData("nl", "Privébezoek: de kapper komt naar Kerkstraat 1, 9000 Gent.")]
    [InlineData("fr", "Visite privée : le coiffeur se rend à Kerkstraat 1, 9000 Gent.")]
    public async Task The_confirmation_of_a_private_visit_says_where_the_barber_comes_in_the_language_of_the_booking(
        string language, string line)
    {
        var sent = await Mailer().SendAsync(Recipient, Shop, AppointmentMail.Booked, Day, Start, language, "Kerkstraat 1, 9000 Gent");

        Assert.True(sent);
        Assert.Contains(line, HtmlOfTheEmail());
    }

    [Fact]
    public async Task The_address_is_written_as_text_and_only_the_confirmation_has_it()
    {
        const string Address = "Kerkstraat 1 <b>x</b>, 9000 Gent";

        await Mailer().SendAsync(Recipient, Shop, AppointmentMail.Booked, Day, Start, "en", Address);
        var booked = brevo.Body;
        await Mailer().SendAsync(Recipient, Shop, AppointmentMail.CancelledByShop, Day, Start, "en", Address);
        var cancelled = brevo.Body;

        using var body = JsonDocument.Parse(booked);
        var html = body.RootElement.GetProperty("htmlContent").GetString()!;
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("Kerkstraat 1 &lt;b&gt;x&lt;/b&gt;, 9000 Gent", html);
        Assert.DoesNotContain("Kerkstraat", cancelled);
    }

    [Theory]
    [InlineData("en", "With Bo")]
    [InlineData("nl", "Bij Bo")]
    [InlineData("fr", "Avec Bo")]
    public async Task The_email_says_which_barber_it_is_with(string language, string line)
    {
        await Mailer().SendAsync(Recipient, Shop, AppointmentMail.Booked, Day, Start, language, barber: "Bo");
        Assert.Contains(line, HtmlOfTheEmail());

        // A shop that lists no barbers has nothing to say about it.
        await Mailer().SendAsync(Recipient, Shop, AppointmentMail.Booked, Day, Start, language);
        Assert.DoesNotContain(line, HtmlOfTheEmail());
    }

    [Fact]
    public async Task A_visit_in_the_shop_has_no_line_about_an_address()
    {
        await Mailer().SendAsync(Recipient, Shop, AppointmentMail.Booked, Day, Start, "en");

        Assert.DoesNotContain("Private visit", HtmlOfTheEmail());
        Assert.DoesNotContain("the barber comes to", HtmlOfTheEmail());
    }

    [Fact]
    public async Task A_refusal_is_logged_without_the_address()
    {
        brevo.Status = HttpStatusCode.BadRequest;
        brevo.Answer = $$"""{"message":"{{Recipient}} is not allowed"}""";

        var sent = await Mailer().SendAsync(Recipient, Shop, AppointmentMail.Booked, Day, Start, "en");

        Assert.False(sent);
        var written = Assert.Single(log.Messages);
        Assert.Contains("HTTP 400", written);
        Assert.DoesNotContain(Recipient, written);
    }

    // The same rule as for sign-in codes: the console only on a developer's computer.
    [Theory]
    [InlineData("Development", false, typeof(ConsoleAppointmentMailer))]
    [InlineData("Development", true, typeof(ConsoleAppointmentMailer))]
    [InlineData("Production", false, typeof(MissingAppointmentMailer))]
    [InlineData("Production", true, typeof(BrevoAppointmentMailer))]
    public async Task A_server_with_Brevo_settings_sends_email_and_a_developer_does_not(
        string environment, bool configured, Type expected)
    {
        var settings = configured
            ? new Dictionary<string, string?> { ["Brevo:ApiKey"] = "test-key", ["Brevo:SenderEmail"] = "shop@example.test" }
            : [];
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(log))
            .AddLocalization(localization => localization.ResourcesPath = "Resources")
            .AddAppointmentMailer(
                new Environment(environment), new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider();

        var mailer = services.GetRequiredService<IAppointmentMailer>();

        Assert.IsType(expected, mailer);
        if (expected == typeof(MissingAppointmentMailer))
        {
            Assert.False(await mailer.SendAsync(Recipient, Shop, AppointmentMail.Booked, Day, Start, "en"));
            Assert.DoesNotContain(Recipient, Assert.Single(log.Messages));
        }
    }

    // Each shop signs its own emails. Shop 1 before it has a name goes by the app's, and a long
    // name is cut to what Brevo takes for a sender.
    [Fact]
    public async Task The_email_comes_from_the_shop_of_the_appointment()
    {
        await Mailer().SendAsync(Recipient, "Barbier Bo", AppointmentMail.Booked, Day, Start, "en");
        Assert.Equal("Barbier Bo", SenderName());
        Assert.Contains("Your appointment at Barbier Bo is booked:", HtmlOfTheEmail());

        await Mailer().SendAsync(Recipient, BarberLoyalty.Web.Data.Shop.PlaceholderName, AppointmentMail.Booked, Day, Start, "en");
        Assert.Equal("BarberLoyalty", SenderName());

        await Mailer().SendAsync(Recipient, new string('a', 100), AppointmentMail.Booked, Day, Start, "en");
        Assert.Equal(new string('a', 70), SenderName());
    }

    private string SenderName()
    {
        using var body = JsonDocument.Parse(brevo.Body);
        return body.RootElement.GetProperty("sender").GetProperty("name").GetString()!;
    }

    // The text of the last email, as a person reads it.
    private string HtmlOfTheEmail()
    {
        using var body = JsonDocument.Parse(brevo.Body);
        return WebUtility.HtmlDecode(body.RootElement.GetProperty("htmlContent").GetString()!);
    }

    private BrevoAppointmentMailer Mailer()
    {
        var texts = new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

        return new BrevoAppointmentMailer(
            new HttpClient(brevo) { BaseAddress = BrevoEmail.Address },
            Options.Create(new BrevoOptions { ApiKey = "xkeysib-test", SenderEmail = "shop@example.test" }),
            texts,
            new Logger<BrevoAppointmentMailer>(new LoggerFactory([log])));
    }

    private sealed class BrevoStandIn : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.Created;

        public string Answer { get; set; } = """{"messageId":"<1@example.test>"}""";

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(Status) { Content = new StringContent(Answer) };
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
