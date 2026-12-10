namespace BarberLoyalty.Web.Services;

// The "Platform" section of the settings: who runs the platform, for the privacy policy. All of
// it is optional. Without a name and an address the policy sends people to their barber. What a
// shop is called and how to reach it is not here: each barber sets that in the app.
// Keep them out of the code: they are settings (user secrets locally, app settings in Azure).
public sealed class PlatformOptions
{
    // The person or company that runs the platform.
    public string? Name { get; set; }

    // Where people can send questions about their account.
    public string? ContactEmail { get; set; }

    // The language of the emails that the app sends to whoever runs the platform: nl, fr or en.
    public string Language { get; set; } = "nl";
}
