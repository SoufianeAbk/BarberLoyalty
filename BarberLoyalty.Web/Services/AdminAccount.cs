using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// The "Admin" section of the settings.
public sealed class AdminOptions
{
    // The address of the shop owner. Locally this is a user secret.
    public string? Email { get; set; }
}

// The one admin of the shop: whoever signs in with the address in the Admin:Email setting.
public sealed class AdminAccount(IOptionsMonitor<AdminOptions> options)
{
    public const string Role = "Admin";

    public string? Email =>
        string.IsNullOrWhiteSpace(options.CurrentValue.Email) ? null : options.CurrentValue.Email.Trim();

    public bool Matches(string? email) =>
        Email is { } admin && string.Equals(admin, email?.Trim(), StringComparison.OrdinalIgnoreCase);
}
