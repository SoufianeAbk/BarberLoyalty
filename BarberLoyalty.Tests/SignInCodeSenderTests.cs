using System.Collections.Concurrent;
using BarberLoyalty.Web;
using BarberLoyalty.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BarberLoyalty.Tests;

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
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(log))
            .AddSignInCodeSender(new Environment(environment))
            .BuildServiceProvider();

        await services.GetRequiredService<ISignInCodeSender>().SendAsync("someone@example.test", "493817");

        Assert.NotEmpty(log.Messages);
        Assert.Equal(expected, log.Messages.Any(message => message.Contains("493817")));
    }

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "BarberLoyalty.Web";

        public string ContentRootPath { get; set; } = TestPaths.WebProject;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class RecordingLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
