using System.Globalization;
using System.Net;
using System.Text.Json;
using BarberLoyalty.Site;
using BarberLoyalty.Site.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Builder;

namespace BarberLoyalty.Site.Tests;

public sealed class ContactMailerTests
{
    private readonly Brevo brevo = new();
    private readonly Notes notes = new();

    [Fact]
    public async Task The_message_goes_to_our_mailbox_and_an_answer_goes_to_the_sender()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("nl");

        Assert.True(await NewMailer().SendAsync(
            new ContactMessage("Bo\r\nPeeters", "Knip & Co", "bo@example.test", "Hallo <b>daar</b>\nHoe begin ik?")));

        Assert.Equal("https://api.brevo.com/v3/smtp/email", brevo.Address);
        Assert.Equal("secret-key", brevo.Key);
        var mail = JsonDocument.Parse(brevo.Body!).RootElement;
        Assert.Equal("inbox@example.test", mail.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("sender@example.test", mail.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("bo@example.test", mail.GetProperty("replyTo").GetProperty("email").GetString());
        // One line, whatever was typed as a name.
        Assert.Equal("Vraag van Bo Peeters via de website", mail.GetProperty("subject").GetString());

        var text = mail.GetProperty("htmlContent").GetString();
        Assert.Contains("Knip &amp; Co", text);
        Assert.Contains("Hallo &lt;b&gt;daar&lt;/b&gt;<br>Hoe begin ik?", text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failure_is_reported_without_what_someone_wrote(bool unreachable)
    {
        brevo.Fails = !unreachable;
        brevo.Unreachable = unreachable;

        Assert.False(await NewMailer().SendAsync(new ContactMessage("Bo", null, "bo@example.test", "Private question")));

        var note = Assert.Single(notes.Written);
        Assert.DoesNotContain("bo@example.test", note);
        Assert.DoesNotContain("Private question", note);
        Assert.DoesNotContain("secret-key", note);
    }

    [Theory]
    [InlineData("Production", false, typeof(MissingContactMailer))]
    [InlineData("Development", false, typeof(ConsoleContactMailer))]
    [InlineData("Production", true, typeof(BrevoContactMailer))]
    public void Messages_only_appear_in_the_console_during_development(string environment, bool filledIn, Type expected)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(filledIn
            ? new Dictionary<string, string?>
            {
                ["Contact:Email"] = "inbox@example.test",
                ["Brevo:ApiKey"] = "secret-key",
                ["Brevo:SenderEmail"] = "sender@example.test",
            }
            : new Dictionary<string, string?> { ["Brevo:ApiKey"] = "secret-key" });
        builder.Services.AddLocalization();
        builder.Services.AddContactMailer(builder.Environment, builder.Configuration);

        using var services = builder.Services.BuildServiceProvider();

        Assert.IsType(expected, services.GetRequiredService<IContactMailer>());
        Assert.Equal(expected != typeof(MissingContactMailer), services.IsContactFormReady());
    }

    [Fact]
    public void The_limit_is_for_each_address_and_for_everyone_together()
    {
        var clock = new Clock();
        var limiter = new ContactLimiter(clock);
        var one = IPAddress.Parse("192.0.2.1");

        Assert.All(Enumerable.Range(0, ContactLimiter.MaxPerAddress), _ => Assert.True(limiter.TryUse(one)));
        Assert.False(limiter.TryUse(one));

        var left = ContactLimiter.MaxTogether - ContactLimiter.MaxPerAddress;
        Assert.All(Enumerable.Range(0, left), other => Assert.True(limiter.TryUse(new IPAddress([198, 51, 100, (byte)other]))));
        Assert.False(limiter.TryUse(IPAddress.Parse("203.0.113.1")));

        clock.Now += ContactLimiter.Period;
        Assert.True(limiter.TryUse(one));
    }

    private BrevoContactMailer NewMailer()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization(options => options.ResourcesPath = "Resources")
            .BuildServiceProvider();
        return new BrevoContactMailer(
            new HttpClient(brevo) { BaseAddress = BrevoContactMailer.Address },
            Options.Create(new BrevoOptions { ApiKey = " secret-key ", SenderEmail = "sender@example.test" }),
            Options.Create(new ContactOptions { Email = "inbox@example.test " }),
            services.GetRequiredService<IStringLocalizer<SiteTexts>>(),
            notes);
    }

    private sealed class Brevo : HttpMessageHandler
    {
        public string? Address { get; private set; }
        public string? Key { get; private set; }
        public string? Body { get; private set; }
        public bool Fails { get; set; }
        public bool Unreachable { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Address = request.RequestUri?.ToString();
            Key = Assert.Single(request.Headers.GetValues("api-key"));
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (Unreachable)
            {
                throw new HttpRequestException("No connection.");
            }

            return new HttpResponseMessage(Fails ? HttpStatusCode.BadRequest : HttpStatusCode.Created)
            {
                Content = new StringContent(Body),
            };
        }
    }

    private sealed class Notes : ILogger<BrevoContactMailer>
    {
        public List<string> Written { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Written.Add(formatter(state, exception));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
