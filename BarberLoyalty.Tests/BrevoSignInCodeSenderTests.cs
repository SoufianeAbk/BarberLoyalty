using System.Net;
using System.Text.Json;
using BarberLoyalty.Web;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BarberLoyalty.Tests;

// What the app sends to Brevo, with a stand-in for Brevo: no email leaves this computer.
public class BrevoSignInCodeSenderTests
{
    private const string Key = "xkeysib-test";
    private const string Recipient = "klant@example.test";
    private const string Code = "493817";

    private readonly BrevoStandIn brevo = new();
    private readonly RecordingLog log = new();

    [Theory]
    [InlineData("nl", "493817 is je aanmeldcode", "Je aanmeldcode voor Knip &amp; Co:", "vervalt na 10 minuten")]
    [InlineData("fr", "493817 est votre code de connexion", "Votre code de connexion pour Knip &amp; Co", "expire après 10 minutes")]
    public async Task The_email_is_written_in_the_language_of_the_request(
        string language, string subject, string intro, string lifetime)
    {
        using var spoken = new SpokenLanguage(language);

        await Sender(shopName: "Knip & Co").SendAsync(Recipient, Code);

        using var body = JsonDocument.Parse(brevo.Body);
        Assert.Equal(subject, body.RootElement.GetProperty("subject").GetString());
        // As Brevo gets it, with accents and no-break spaces written as HTML entities.
        var html = WebUtility.HtmlDecode(body.RootElement.GetProperty("htmlContent").GetString()!);
        Assert.Contains(WebUtility.HtmlDecode(intro), html);
        Assert.Contains(lifetime, html);
        Assert.Contains(">493817</p>", html);
    }

    [Fact]
    public async Task The_code_goes_to_Brevo_with_the_key_and_the_sender_of_the_shop()
    {
        using var english = new SpokenLanguage("en");

        var sent = await Sender(shopName: "Knip & Co").SendAsync(Recipient, Code);

        Assert.True(sent);
        Assert.Equal(HttpMethod.Post, brevo.Method);
        Assert.Equal("https://api.brevo.com/v3/smtp/email", brevo.Address);
        Assert.Equal(Key, brevo.ApiKey);

        using var body = JsonDocument.Parse(brevo.Body);
        var message = body.RootElement;
        Assert.Equal("shop@example.test", message.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("Knip & Co", message.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal(Recipient, message.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("493817 is your sign-in code", message.GetProperty("subject").GetString());
        var html = message.GetProperty("htmlContent").GetString()!;
        Assert.Contains("Your sign-in code for Knip &amp; Co:", html);
        Assert.Contains(">493817</p>", html);
        Assert.Contains("for 10 minutes", html);
        // Nothing about a code that was sent belongs in the log.
        Assert.Empty(log.Messages);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Without_a_shop_name_the_app_is_the_sender(string? shopName)
    {
        await Sender(shopName).SendAsync(Recipient, Code);

        using var body = JsonDocument.Parse(brevo.Body);
        Assert.Equal("BarberLoyalty", body.RootElement.GetProperty("sender").GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"code":"unauthorized","message":"Key not found"}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":"invalid_parameter","message":"klant@example.test 493817"}""")]
    public async Task A_refusal_is_logged_without_the_code_or_the_address(HttpStatusCode status, string answer)
    {
        brevo.Status = status;
        brevo.Answer = answer;

        var sent = await Sender().SendAsync(Recipient, Code);

        Assert.False(sent);
        var written = Assert.Single(log.Messages);
        Assert.Contains($"HTTP {(int)status}", written);
        Assert.DoesNotContain(Code, written);
        Assert.DoesNotContain(Recipient, written);
    }

    [Fact]
    public async Task When_Brevo_cannot_be_reached_the_sender_says_so_instead_of_failing()
    {
        brevo.Failure = new HttpRequestException("No network.");

        var sent = await Sender().SendAsync(Recipient, Code);

        Assert.False(sent);
        var written = Assert.Single(log.Messages);
        Assert.DoesNotContain(Code, written);
        Assert.DoesNotContain(Recipient, written);
    }

    private BrevoSignInCodeSender Sender(string? shopName = null)
    {
        var texts = new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

        return new BrevoSignInCodeSender(
            new HttpClient(brevo) { BaseAddress = BrevoSignInCodeSender.Address },
            // Copying a key often brings a space or a new line along.
            Options.Create(new BrevoOptions { ApiKey = $" {Key}\n", SenderEmail = "shop@example.test" }),
            Options.Create(new ShopOptions { Name = shopName }),
            texts,
            new Logger<BrevoSignInCodeSender>(new LoggerFactory([log])));
    }

    // Answers like Brevo and keeps what it was sent.
    private sealed class BrevoStandIn : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.Created;

        public string Answer { get; set; } = """{"messageId":"<1@example.test>"}""";

        public Exception? Failure { get; set; }

        public HttpMethod? Method { get; private set; }

        public string? Address { get; private set; }

        public string? ApiKey { get; private set; }

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Address = request.RequestUri!.ToString();
            ApiKey = request.Headers.GetValues("api-key").Single();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);

            return Failure is null
                ? new HttpResponseMessage(Status) { Content = new StringContent(Answer) }
                : throw Failure;
        }
    }
}
