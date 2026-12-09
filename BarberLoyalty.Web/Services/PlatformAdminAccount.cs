using Microsoft.Extensions.Options;

namespace BarberLoyalty.Web.Services;

// The "Admin" section of the settings.
public sealed class AdminOptions
{
    // The address of whoever runs the platform. Locally this is a user secret.
    public string? Email { get; set; }
}

// The platform admin: whoever signs in with the address in the Admin:Email setting. They manage
// shops, not customers. Who runs a shop is in the database (ShopAdmin).
public sealed class PlatformAdminAccount(IOptionsMonitor<AdminOptions> options)
{
    public string? Email =>
        string.IsNullOrWhiteSpace(options.CurrentValue.Email) ? null : options.CurrentValue.Email.Trim();

    public bool Matches(string? email) =>
        Email is { } admin && string.Equals(admin, email?.Trim(), StringComparison.OrdinalIgnoreCase);
}
