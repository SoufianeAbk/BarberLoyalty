namespace BarberLoyalty.Web.Models;

public sealed class LoginViewModel
{
    public string? Email { get; set; }

    public string? ReturnUrl { get; set; }
}

public sealed class CodeViewModel
{
    public string? Email { get; set; }

    public string? Code { get; set; }

    public string? ReturnUrl { get; set; }
}
