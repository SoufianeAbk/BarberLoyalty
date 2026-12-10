using System.Globalization;

namespace BarberLoyalty.Tests.Helpers;

// Runs part of a test in a language, and puts the old one back afterwards. The result then does
// not depend on the language of the computer that runs the tests.
internal sealed class SpokenLanguage : IDisposable
{
    private readonly CultureInfo culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo uiCulture = CultureInfo.CurrentUICulture;

    public SpokenLanguage(string code) =>
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(code);

    public void Dispose()
    {
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = uiCulture;
    }
}
