namespace BarberLoyalty.Web.Models;

public sealed class LoginViewModel
{
    public string? Email { get; set; }

    public string? ReturnUrl { get; set; }
}

public sealed class RegisterViewModel
{
    public string? Name { get; set; }

    public string? Email { get; set; }

    public string? ReturnUrl { get; set; }
}

public sealed class CodeViewModel
{
    public string? Email { get; set; }

    public string? Code { get; set; }

    public string? ReturnUrl { get; set; }

    // Only filled when the person is registering. "Send a new code" then registers again.
    public string? Name { get; set; }
}
