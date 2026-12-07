using Microsoft.AspNetCore.Localization;

namespace BarberLoyalty.Web.Services;

// The languages of the app. English is the neutral resource file, and what someone sees whose
// phone asks for none of these. The other languages are Resources/SharedResource.nl.resx and
// SharedResource.fr.resx.
public static class Languages
{
    public const string Default = "en";

    // The code of each language, and its name in that language for the switch in the footer.
    public static readonly IReadOnlyList<(string Code, string Name)> All =
        [("nl", "Nederlands"), ("fr", "Français"), ("en", "English")];

    public static bool IsSupported(string? code) => All.Any(language => language.Code == code);

    // The language of a request: the one chosen with the switch, or else the one the phone or
    // browser asks for ("nl-BE" counts as Dutch).
    public static RequestLocalizationOptions RequestOptions()
    {
        var codes = All.Select(language => language.Code).ToArray();
        var options = new RequestLocalizationOptions()
            .SetDefaultCulture(Default)
            .AddSupportedCultures(codes)
            .AddSupportedUICultures(codes);
        options.RequestCultureProviders =
            [new CookieRequestCultureProvider(), new AcceptLanguageHeaderRequestCultureProvider()];
        return options;
    }
}
