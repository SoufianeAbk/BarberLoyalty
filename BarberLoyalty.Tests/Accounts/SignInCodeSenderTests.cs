using BarberLoyalty.Web;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BarberLoyalty.Tests.Accounts;

// Which sender the app uses where.
public class SignInCodeSenderTests
{
    // AGENTS.md: the code goes to the console in development, and never in production.
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Staging", false)]
    [InlineData("Production", false)]
    public async Task The_code_is_only_logged_in_development(string environment, bool expected)
    {
        var log = new RecordingLog();
        await using var services = Services(environment, log);

        var sent = await services.GetRequiredService<ISignInCodeSender>().SendAsync("someone@example.test", "493817");

        // Without an email service nothing is sent outside development, and the app says so.
        Assert.Equal(expected, sent);
        Assert.NotEmpty(log.Messages);
        Assert.Equal(expected, log.Messages.Any(message => message.Contains("493817")));
    }

    [Theory]
    [InlineData("Development", typeof(ConsoleSignInCodeSender))]
    [InlineData("Staging", typeof(BrevoSignInCodeSender))]
    [InlineData("Production", typeof(BrevoSignInCodeSender))]
    public async Task A_server_with_Brevo_settings_sends_email_and_a_developer_does_not(
        string environment, Type expected)
    {
        await using var services = Services(
            environment, new RecordingLog(), ("Brevo:ApiKey", "test-key"), ("Brevo:SenderEmail", "shop@example.test"));

        Assert.IsType(expected, services.GetRequiredService<ISignInCodeSender>());
    }

    [Theory]
    [InlineData("", "shop@example.test")]
    [InlineData("test-key", "")]
    [InlineData("  ", "  ")]
    public async Task Half_of_the_Brevo_settings_is_not_enough(string apiKey, string sender)
    {
        await using var services = Services(
            "Production", new RecordingLog(), ("Brevo:ApiKey", apiKey), ("Brevo:SenderEmail", sender));

        Assert.IsType<MissingSignInCodeSender>(services.GetRequiredService<ISignInCodeSender>());
    }

    private static ServiceProvider Services(
        string environment, RecordingLog log, params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(setting => setting.Key, setting => (string?)setting.Value))
            .Build();

        return new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(log))
            .AddLocalization(localization => localization.ResourcesPath = "Resources")
            .AddSignInCodeSender(new Environment(environment), configuration)
            .BuildServiceProvider();
    }

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "BarberLoyalty.Web";

        public string ContentRootPath { get; set; } = TestPaths.WebProject;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
