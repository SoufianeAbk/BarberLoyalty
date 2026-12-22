using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Localization;

namespace BarberLoyalty.Site;

// The languages of the website. The address of a page says which one it is in, so that a link
// always opens in the language in which it was shared, and search engines find all three.
public static class SiteLanguages
{
    // For someone whose browser asks for none of the three. Its texts are in SiteTexts.resx.
    public const string Default = "en";

    // The code in the address, the short name on the switch, and the name in the language itself.
    public static readonly IReadOnlyList<(string Code, string Short, string Name)> All =
        [("nl", "NL", "Nederlands"), ("fr", "FR", "Français"), ("en", "EN", "English")];

    public static string Current => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    public static RequestLocalizationOptions RequestOptions()
    {
        var codes = All.Select(language => language.Code).ToArray();
        var options = new RequestLocalizationOptions()
            .SetDefaultCulture(Default)
            .AddSupportedCultures(codes)
            .AddSupportedUICultures(codes);
        options.RequestCultureProviders =
        [
            new CustomRequestCultureProvider(context => Task.FromResult(InAddress(Asked(context)))),
            new AcceptLanguageHeaderRequestCultureProvider(),
        ];
        return options;
    }

    // The error page is in the language of the page that was asked for.
    private static PathString Asked(HttpContext context) =>
        context.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath
        ?? context.Features.Get<IExceptionHandlerPathFeature>()?.Path
        ?? context.Request.Path;

    // "/nl" and "/nl/contact" are Dutch.
    private static ProviderCultureResult? InAddress(PathString path)
    {
        var first = path.Value?.Split('/', 3, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return All.Any(language => language.Code == first) ? new ProviderCultureResult(first) : null;
    }
}
