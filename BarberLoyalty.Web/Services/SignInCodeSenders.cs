namespace BarberLoyalty.Web.Services;

// Delivers a sign-in code to its address. Phase 6 adds the email service.
public interface ISignInCodeSender
{
    Task SendAsync(string email, string code);
}

// For development only: the code appears in the console.
public sealed class ConsoleSignInCodeSender(ILogger<ConsoleSignInCodeSender> logger) : ISignInCodeSender
{
    public Task SendAsync(string email, string code)
    {
        logger.LogInformation("Sign-in code for {Email}: {Code}", email, code);
        return Task.CompletedTask;
    }
}

// Everywhere else, as long as there is no email service. It never writes the code anywhere.
public sealed class MissingSignInCodeSender(ILogger<MissingSignInCodeSender> logger) : ISignInCodeSender
{
    public Task SendAsync(string email, string code)
    {
        logger.LogError("A sign-in code could not be sent: no email service is set up.");
        return Task.CompletedTask;
    }
}
